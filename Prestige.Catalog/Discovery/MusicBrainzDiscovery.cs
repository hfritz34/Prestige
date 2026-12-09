using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Prestige.Api.CatalogImport;

namespace Prestige.Catalog.Discovery;

public sealed record ReleaseCandidate(string ReleaseId, string Title, List<string> Artists, string? Date,
    string? Country, string? Status, string? Disambiguation, int? TrackCount, string SourceUrl);
public sealed record ReleaseSearchResult(List<ReleaseCandidate> Releases, bool MayHaveMore);
public sealed record FetchedRelease(byte[] Json, ImportRelease Release);

/// <summary>Explicit, bounded operator discovery. Never registered in the web API.</summary>
public sealed class MusicBrainzDiscovery
{
    public const int SearchLimit = 10;
    private readonly HttpClient http;
    private readonly ProviderRequestGate gate;
    private readonly string userAgent;

    public MusicBrainzDiscovery(HttpClient http, ProviderRequestGate gate, string? userAgent)
    {
        using var probe = new HttpRequestMessage();
        if (string.IsNullOrWhiteSpace(userAgent) || userAgent.Length > 255 || userAgent.Any(char.IsControl)
            || !probe.Headers.UserAgent.TryParseAdd(userAgent)
            || !probe.Headers.UserAgent.Any(p => p.Product?.Version is not null)
            || !probe.Headers.UserAgent.Any(p => p.Comment is not null &&
                (p.Comment.Contains("https://", StringComparison.Ordinal) || p.Comment.Contains('@'))))
            throw new InvalidDataException("Set PRESTIGE_MUSICBRAINZ_USER_AGENT to an app/version with a contact URL or email in parentheses.");
        this.http = http;
        this.gate = gate;
        this.userAgent = userAgent;
    }

    public async Task<ReleaseSearchResult> SearchAsync(string title, string? artist, CancellationToken cancellationToken = default)
    {
        var query = $"release:{Phrase(title)}";
        if (artist is not null) query += $" AND artist:{Phrase(artist)}";
        var bytes = await GetAsync($"release/?query={Uri.EscapeDataString(query)}&limit={SearchLimit}&fmt=json", cancellationToken);
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("releases", out var releases)
                || releases.ValueKind != JsonValueKind.Array || releases.GetArrayLength() > SearchLimit)
                throw new InvalidDataException("Provider returned an invalid or oversized release list.");
            var result = new List<ReleaseCandidate>();
            foreach (var release in releases.EnumerateArray())
            {
                var id = ReleaseId(Text(release, "id", required: true)!);
                var name = Text(release, "title", required: true)!;
                if (!release.TryGetProperty("artist-credit", out var credits) || credits.ValueKind != JsonValueKind.Array
                    || credits.GetArrayLength() is < 1 or > 50)
                    throw new InvalidDataException("Provider returned invalid artist credits.");
                var artists = credits.EnumerateArray().Select(credit =>
                {
                    if (credit.ValueKind != JsonValueKind.Object || !credit.TryGetProperty("artist", out var item))
                        throw new InvalidDataException("Provider returned invalid artist credits.");
                    return Text(item, "name", required: true)!;
                }).ToList();
                int? trackCount = null;
                if (release.TryGetProperty("track-count", out var count) && count.ValueKind != JsonValueKind.Null)
                {
                    if (count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out var number) || number < 0 || number > 100000)
                        throw new InvalidDataException("Provider returned an invalid track count.");
                    trackCount = number;
                }
                result.Add(new(id, name, artists, Text(release, "date"), Text(release, "country"), Text(release, "status"),
                    Text(release, "disambiguation"), trackCount, $"https://musicbrainz.org/release/{id}"));
            }
            if (result.Select(r => r.ReleaseId).Distinct(StringComparer.Ordinal).Count() != result.Count)
                throw new InvalidDataException("Provider returned duplicate release identities.");
            // Do not fetch another page automatically. The operator can narrow the title/artist search.
            return new(result, result.Count == SearchLimit);
        }
        catch (JsonException) { throw new InvalidDataException("Provider returned invalid release-search JSON."); }
    }

    public async Task<FetchedRelease> FetchAsync(string releaseId, CancellationToken cancellationToken = default)
    {
        var id = ReleaseId(releaseId);
        var bytes = await GetAsync($"release/{id}?inc=recordings+artist-credits&fmt=json", cancellationToken);
        using var input = new MemoryStream(bytes);
        var release = await MusicBrainzReleaseParser.ReadAsync(input, cancellationToken);
        if (release.Id != id) throw new InvalidDataException("Provider returned a different release identity; nothing was saved.");
        return new(bytes, release);
    }

    public async Task<ImportRelease> FetchToFileAsync(string releaseId, string path, CancellationToken cancellationToken = default)
    {
        path = Path.GetFullPath(path);
        if (File.Exists(path) || Directory.Exists(path)) throw new InvalidDataException("Output already exists; choose a new file.");
        if (!Directory.Exists(Path.GetDirectoryName(path))) throw new InvalidDataException("Output directory does not exist.");
        var fetched = await FetchAsync(releaseId, cancellationToken);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".prestige-release-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await output.WriteAsync(fetched.Json, cancellationToken);
                output.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return fetched.Release;
    }

    private Task<byte[]> GetAsync(string relative, CancellationToken cancellationToken) => gate.RunAsync(async token =>
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("https://musicbrainz.org/ws/2/" + relative));
        request.Headers.UserAgent.ParseAdd(userAgent);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            throw new HttpRequestException("Provider is throttled or unavailable. No retry was sent; try later.", null, response.StatusCode);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Provider request failed (HTTP {(int)response.StatusCode}). No retry was sent.", null, response.StatusCode);
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new InvalidDataException("Provider did not return JSON.");
        if (response.Content.Headers.ContentLength > MusicBrainzReleaseParser.MaxBytes)
            throw new InvalidDataException("Provider response exceeds 2 MiB.");
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int length;
        while ((length = await stream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + length > MusicBrainzReleaseParser.MaxBytes)
                throw new InvalidDataException("Provider response exceeds 2 MiB.");
            buffer.Write(chunk, 0, length);
        }
        return buffer.ToArray();
    }, cancellationToken);

    private static string Phrase(string value)
    {
        if (value.Any(char.IsControl))
            throw new InvalidDataException("Search title and artist must contain 1–120 printable characters.");
        value = value.Trim();
        if (value.Length is < 1 or > 120)
            throw new InvalidDataException("Search title and artist must contain 1–120 printable characters.");
        var escaped = new StringBuilder("\"");
        foreach (var c in value)
        {
            if ("+-!():^[]\"{}~*?|&/\\".Contains(c)) escaped.Append('\\');
            escaped.Append(c);
        }
        return escaped.Append('"').ToString();
    }

    private static string ReleaseId(string value) => Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty
        ? id.ToString("D") : throw new InvalidDataException("Expected a nonempty MusicBrainz release UUID.");

    private static string? Text(JsonElement item, string key, bool required = false)
    {
        if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Provider returned an invalid release entry.");
        if (!item.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new InvalidDataException("Provider returned an incomplete release entry.");
            return null;
        }
        if (value.ValueKind != JsonValueKind.String || value.GetString()!.Length > 255 || value.GetString()!.Any(char.IsControl)
            || (required && string.IsNullOrWhiteSpace(value.GetString())))
            throw new InvalidDataException("Provider returned invalid release text.");
        return value.GetString()!.Trim();
    }
}
