using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Prestige.Api.CatalogImport;
using Prestige.Catalog;
using Prestige.Catalog.Discovery;

namespace Prestige.Api.Tests;

public sealed class CatalogDiscoveryTests : IDisposable
{
    private const string UserAgent = "PrestigeCatalogTests/1.0 (https://example.invalid/contact)";
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"prestige-discovery-test-{Guid.NewGuid():N}");
    private string StatePath => Path.Combine(directory, "requests.json");
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? Uri { get; private set; }
        public string? Agent { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Uri = request.RequestUri;
            Agent = request.Headers.UserAgent.ToString();
            return respond(request, cancellationToken);
        }
    }
    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    private static JsonObject Candidate() => new()
    {
        ["id"] = ReleaseFixture.ReleaseId, ["title"] = "Fixture Album", ["date"] = "2020-04", ["country"] = "US",
        ["status"] = "Official", ["disambiguation"] = "deluxe edition", ["track-count"] = 2,
        ["artist-credit"] = JsonNode.Parse("[{\"artist\":{\"name\":\"Fixture Artist\"}}]"),
        ["tags"] = JsonNode.Parse("[{\"name\":\"not retained\"}]")
    };
    private MusicBrainzDiscovery Discovery(HttpClient http) => new(http, new(directory), UserAgent);
    private async Task SeedBudget(int count, DateTimeOffset last)
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(StatePath, JsonSerializer.Serialize(new { LastRequest = last, RequestsToday = count }));
    }
    private async Task<int> ReadBudget()
    {
        using var state = JsonDocument.Parse(await File.ReadAllTextAsync(StatePath));
        return state.RootElement.GetProperty("RequestsToday").GetInt32();
    }

    [Fact]
    public async Task SearchEscapesLiteralTermsAndReturnsEditionChoicesWithoutSavingProviderDocuments()
    {
        using var handler = new Handler((_, _) => Task.FromResult(Json(new JsonObject { ["releases"] = new JsonArray(Candidate()) }.ToJsonString())));
        using var http = new HttpClient(handler);
        var result = await Discovery(http).SearchAsync("  a\" OR *:*  ", "A/B + C");
        var release = Assert.Single(result.Releases);
        Assert.Equal(ReleaseFixture.ReleaseId, release.ReleaseId);
        Assert.Equal("2020-04", release.Date);
        Assert.Equal("deluxe edition", release.Disambiguation);
        Assert.Equal(2, release.TrackCount);
        Assert.False(result.MayHaveMore);
        Assert.DoesNotContain("not retained", JsonSerializer.Serialize(result));
        Assert.Equal("musicbrainz.org", handler.Uri!.Host);
        var query = Uri.UnescapeDataString(handler.Uri.Query);
        Assert.Contains("query=release:\"a\\\" OR \\*\\:\\*\" AND artist:\"A\\/B \\+ C\"", query);
        Assert.Contains("limit=10", query);
        Assert.Equal(UserAgent, handler.Agent);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(1, await ReadBudget());
        Assert.Equal(2, Directory.GetFiles(directory).Length); // counter + lock only
    }

    [Fact]
    public async Task EmptySearchIsValidAndFullPageDoesNotAutomaticallyRequestMore()
    {
        using var handler = new Handler((_, _) => Task.FromResult(Json("{\"releases\":[]}")));
        using var http = new HttpClient(handler);
        Assert.Empty((await Discovery(http).SearchAsync("Missing", null)).Releases);
        Assert.Equal(1, handler.Calls);
        var candidates = new JsonArray();
        for (var i = 0; i < MusicBrainzDiscovery.SearchLimit; i++)
        {
            var candidate = Candidate(); candidate["id"] = Guid.NewGuid().ToString("D"); candidates.Add(candidate);
        }
        using var full = new Handler((_, _) => Task.FromResult(Json(new JsonObject { ["releases"] = candidates }.ToJsonString())));
        using var fullHttp = new HttpClient(full);
        Assert.True((await Discovery(fullHttp).SearchAsync("Common title", null)).MayHaveMore);
        Assert.Equal(1, full.Calls);
    }

    [Theory]
    [InlineData("bad-id")]
    [InlineData("track-string")]
    [InlineData("missing-artist")]
    [InlineData("control-text")]
    [InlineData("duplicate-id")]
    [InlineData("too-many")]
    [InlineData("malformed")]
    public async Task RejectsMalformedSearchResults(string scenario)
    {
        var candidate = Candidate();
        if (scenario == "bad-id") candidate["id"] = "not-an-id";
        if (scenario == "track-string") candidate["track-count"] = "2";
        if (scenario == "missing-artist") candidate.Remove("artist-credit");
        if (scenario == "control-text") candidate["title"] = "unsafe\u001btext";
        var list = new JsonArray(candidate);
        if (scenario == "duplicate-id") list.Add(candidate.DeepClone());
        if (scenario == "too-many") for (var i = 0; i < MusicBrainzDiscovery.SearchLimit; i++) list.Add(candidate.DeepClone());
        var json = scenario == "malformed" ? "{" : new JsonObject { ["releases"] = list }.ToJsonString();
        using var handler = new Handler((_, _) => Task.FromResult(Json(json)));
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() => Discovery(http).SearchAsync("Title", null));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(302)]
    [InlineData(404)]
    public async Task ProviderFailuresDoNotRetryAndStillConsumeBudget(int status)
    {
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)));
        using var http = new HttpClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => Discovery(http).SearchAsync("Title", null));
        Assert.Equal((HttpStatusCode)status, exception.StatusCode);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(1, await ReadBudget());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsOversizedResponsesWithAndWithoutContentLength(bool declaredLength)
    {
        using var handler = new Handler((_, _) =>
        {
            var response = Json(new string(' ', MusicBrainzReleaseParser.MaxBytes + 1));
            if (!declaredLength)
            {
                response.Content.Dispose();
                response.Content = new StreamContent(new UnseekableStream(new byte[MusicBrainzReleaseParser.MaxBytes + 1]));
                response.Content.Headers.ContentType = new("application/json");
            }
            return Task.FromResult(response);
        });
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() => Discovery(http).SearchAsync("Title", null));
        Assert.Equal(1, handler.Calls);
    }
    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task FetchWritesOnlyAValidatedCompleteMatchingReleaseAndNeverOverwrites()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "release.json");
        using var handler = new Handler((_, _) => Task.FromResult(Json(ReleaseFixture.Create().ToJsonString())));
        using var http = new HttpClient(handler);
        var fetched = await Discovery(http).FetchToFileAsync(ReleaseFixture.ReleaseId, path);
        using var saved = File.OpenRead(path);
        Assert.Equal(fetched.ContentHash, (await MusicBrainzReleaseParser.ReadAsync(saved)).ContentHash);
        Assert.Contains($"/release/{ReleaseFixture.ReleaseId}?inc=recordings+artist-credits&fmt=json", handler.Uri!.OriginalString);
        await Assert.ThrowsAsync<InvalidDataException>(() => Discovery(http).FetchToFileAsync(ReleaseFixture.ReleaseId, path));
        Assert.Equal(1, handler.Calls);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData("wrong-id")]
    [InlineData("partial")]
    [InlineData("cancel")]
    [InlineData("collision")]
    public async Task FailedFetchDoesNotPublishPartialOrReplaceExistingFiles(string scenario)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "release.json");
        using var cancellation = new CancellationTokenSource();
        using var handler = new Handler(async (_, token) =>
        {
            var release = ReleaseFixture.Create();
            if (scenario == "wrong-id") release["id"] = Guid.NewGuid().ToString("D");
            if (scenario == "partial") release["media"]![0]!["tracks"]!.AsArray().RemoveAt(0);
            if (scenario == "cancel") { cancellation.Cancel(); token.ThrowIfCancellationRequested(); }
            if (scenario == "collision") await File.WriteAllTextAsync(path, "existing review");
            return Json(release.ToJsonString());
        });
        using var http = new HttpClient(handler);
        var exception = await Record.ExceptionAsync(() => Discovery(http).FetchToFileAsync(ReleaseFixture.ReleaseId, path, cancellation.Token));
        Assert.NotNull(exception);
        if (scenario == "collision") Assert.Equal("existing review", await File.ReadAllTextAsync(path));
        else Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task InvalidInputAndMissingIdentificationNeverSendRequests()
    {
        using var handler = new Handler((_, _) => throw new Exception("Must not send"));
        using var http = new HttpClient(handler);
        foreach (var agent in new[] { null, "", "Generic", "App/1.0", "App/1.0 (https://example.invalid)\n" })
            Assert.Throws<InvalidDataException>(() => new MusicBrainzDiscovery(http, new(directory), agent));
        var discovery = Discovery(http);
        await Assert.ThrowsAsync<InvalidDataException>(() => discovery.SearchAsync(" ", null));
        await Assert.ThrowsAsync<InvalidDataException>(() => discovery.SearchAsync(new string('a', 121), null));
        await Assert.ThrowsAsync<InvalidDataException>(() => discovery.SearchAsync("Title", "bad\nname"));
        await Assert.ThrowsAsync<InvalidDataException>(() => discovery.FetchAsync("https://example.invalid/"));
        Assert.Equal(0, handler.Calls);
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task PersistentGateSerializesSeparateInstancesAndSpacesRequests()
    {
        var starts = new List<DateTimeOffset>();
        var active = 0;
        async Task<int> Request(CancellationToken token)
        {
            Assert.Equal(1, Interlocked.Increment(ref active));
            starts.Add(DateTimeOffset.UtcNow);
            await Task.Delay(150, token);
            Interlocked.Decrement(ref active);
            return 1;
        }
        await Task.WhenAll(new ProviderRequestGate(directory).RunAsync(Request, default), new ProviderRequestGate(directory).RunAsync(Request, default));
        Assert.Equal(2, starts.Count);
        Assert.True(starts[1] - starts[0] >= TimeSpan.FromSeconds(1));
        Assert.Equal(2, await ReadBudget());
    }

    [Fact]
    public async Task DailyBudgetPersistsAcrossInstancesAndResetsOnNewUtcDay()
    {
        await SeedBudget(ProviderRequestGate.DailyLimit, DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<InvalidDataException>(() => new ProviderRequestGate(directory).RunAsync(_ => Task.FromResult(1), default));
        await SeedBudget(ProviderRequestGate.DailyLimit, DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Equal(7, await new ProviderRequestGate(directory).RunAsync(_ => Task.FromResult(7), default));
        Assert.Equal(1, await ReadBudget());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("null")]
    public async Task CorruptBudgetFailsClosed(string state)
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(StatePath, state);
        await Assert.ThrowsAsync<InvalidDataException>(() => new ProviderRequestGate(directory).RunAsync(_ => Task.FromResult(1), default));
        Assert.Equal(state, await File.ReadAllTextAsync(StatePath));
    }

    [Fact]
    public void NetworkCommandsCannotApplyAndLocalImportStillDefaultsToPreview()
    {
        Assert.False(CatalogCommandOptions.Parse(["--file", "release.json"]).Apply);
        Assert.True(CatalogCommandOptions.Parse(["--file", "release.json", "--apply"]).Apply);
        Assert.Equal("search", CatalogCommandOptions.Parse(["--search", "Title", "--artist", "Artist"]).Mode);
        Assert.Equal("fetch", CatalogCommandOptions.Parse(["--fetch", ReleaseFixture.ReleaseId, "--output", "release.json"]).Mode);
        Assert.Throws<InvalidDataException>(() => CatalogCommandOptions.Parse(["--search", "Title", "--apply"]));
        Assert.Throws<InvalidDataException>(() => CatalogCommandOptions.Parse(["--fetch", ReleaseFixture.ReleaseId, "--output", "release.json", "--apply"]));
        Assert.Throws<InvalidDataException>(() => CatalogCommandOptions.Parse(["--file", "release.json", "--search", "Title"]));
    }
}
