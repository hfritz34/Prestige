using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Api.Endpoints.Catalog;

namespace Prestige.Api.Tests;

internal static class ReleaseFixture
{
    public const string ReleaseId = "00000000-0000-4000-8000-000000000001";
    public const string ArtistId = "00000000-0000-4000-8000-000000000002";
    public static JsonObject Create(string releaseId = ReleaseId, string artistId = ArtistId) => JsonNode.Parse($$$"""
        {"id":"{{{releaseId}}}","title":"Fixture Album","artist-credit":[{"artist":{"id":"{{{artistId}}}","name":"Fixture Artist"}}],
         "media":[{"position":1,"track-count":2,"track-offset":0,"tracks":[
           {"id":"00000000-0000-4000-8000-000000000003","position":1,"title":"Second Alphabetically","length":180000,"artist-credit":[{"artist":{"id":"{{{artistId}}}","name":"Fixture Artist"}}]},
           {"id":"00000000-0000-4000-8000-000000000004","position":2,"title":"First Alphabetically","length":null,"artist-credit":[{"artist":{"id":"{{{artistId}}}","name":"Fixture Artist"}}]}
         ]}]}
        """)!.AsObject();
    public static MemoryStream Stream(JsonNode json) => new(Encoding.UTF8.GetBytes(json.ToJsonString()));
}

public sealed class MusicBrainzParserTests
{
    [Fact]
    public async Task NormalizesOrderingAndHashesOnlyImportedCoreMetadata()
    {
        var input = ReleaseFixture.Create();
        var parsed = await MusicBrainzReleaseParser.ReadAsync(ReleaseFixture.Stream(input));
        Assert.Equal(2, parsed.Tracks.Count);
        Assert.Equal(0, parsed.Tracks[1].DurationMs);
        Assert.Equal(64, parsed.ContentHash.Length);
        input["tags"] = JsonNode.Parse("[{\"name\":\"ignored supplementary data\"}]");
        input["private-note"] = "not retained";
        var tracks = input["media"]![0]!["tracks"]!.AsArray();
        var first = tracks[0]!; tracks.RemoveAt(0); tracks.Add(first);
        var reordered = await MusicBrainzReleaseParser.ReadAsync(ReleaseFixture.Stream(input));
        Assert.Equal(parsed.ContentHash, reordered.ContentHash);
        Assert.Equal(new[] { 1, 2 }, reordered.Tracks.Select(t => t.TrackNumber));
        input["title"] = "Changed album";
        Assert.NotEqual(parsed.ContentHash, (await MusicBrainzReleaseParser.ReadAsync(ReleaseFixture.Stream(input))).ContentHash);
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("duplicate-track")]
    [InlineData("duplicate-position")]
    [InlineData("gap")]
    [InlineData("offset")]
    [InlineData("missing-credit")]
    [InlineData("bad-id")]
    [InlineData("long-title")]
    [InlineData("negative-duration")]
    [InlineData("pregap")]
    public async Task RejectsInvalidOrIncompleteReleaseBeforeAnyPersistence(string scenario)
    {
        var input = ReleaseFixture.Create();
        var medium = input["media"]![0]!;
        var tracks = medium["tracks"]!.AsArray();
        switch (scenario)
        {
            case "partial": tracks.RemoveAt(1); break;
            case "duplicate-track": tracks[1]!["id"] = tracks[0]!["id"]!.GetValue<string>(); break;
            case "duplicate-position": tracks[1]!["position"] = 1; break;
            case "gap": medium["position"] = 2; break;
            case "offset": medium["track-offset"] = 1; break;
            case "missing-credit": tracks[0]!.AsObject().Remove("artist-credit"); break;
            case "bad-id": input["id"] = "not-a-uuid"; break;
            case "long-title": input["title"] = new string('a', 256); break;
            case "negative-duration": tracks[0]!["length"] = -1; break;
            case "pregap": medium["pregap"] = new JsonObject(); break;
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => MusicBrainzReleaseParser.ReadAsync(ReleaseFixture.Stream(input)));
    }

    [Fact]
    public async Task RejectsOversizedMalformedAndDuplicatePropertyDocuments()
    {
        foreach (var input in new[] { new string(' ', MusicBrainzReleaseParser.MaxBytes + 1), "{", "{\"id\":1,\"id\":2}" })
            await Assert.ThrowsAsync<InvalidDataException>(() => MusicBrainzReleaseParser.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(input))));
    }
}

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task ImportedReleaseCanBeSearchedSavedAndRatedWithoutProviderCredentials()
    {
        CatalogImportResult imported;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
            imported = await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
            Assert.Empty(await db.Users.ToListAsync());
            Assert.Empty(await db.UserTracks.ToListAsync());
            Assert.Empty(await db.CollectionEntries.ToListAsync());
        }
        var client = Client("auth0|new-listener");
        var search = await client.GetFromJsonAsync<CatalogSearchResponse>("/api/catalog/search?query=Fixture");
        Assert.NotNull(search);
        Assert.Equal(imported.AlbumId, Assert.Single(search.Albums).Id);
        Assert.Equal(2, search.Tracks.Count);
        var trackId = search.Tracks[0].Id;
        Assert.True(Guid.TryParseExact(trackId, "N", out _));
        (await client.PatchAsJsonAsync($"/api/collection/track/{trackId}", new { isFavorite = true })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/rating/save", new { itemType = "track", itemId = trackId, position = 1, categoryId = 1 })).EnsureSuccessStatusCode();
        var rating = Assert.Single((await client.GetFromJsonAsync<List<CatalogRatingResponse>>("/api/catalog/ratings/track"))!);
        Assert.Equal(imported.AlbumId, rating.Rating.AlbumId);
        Assert.Equal(1, rating.Rating.RankWithinAlbum);
        Assert.Null(rating.Rating.PersonalScore);
    }
}
