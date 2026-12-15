using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task CompatibilityDetailsCannotBypassCatalogOwnerOrFriendshipChecks()
    {
        await SeedCatalogAsync();
        var owner = Client("auth0|detail-owner");
        var viewer = Client("auth0|detail-viewer");
        var id = (await Me(owner)).GetProperty("id").GetString()!;
        var viewerId = (await Me(viewer)).GetProperty("id").GetString()!;
        var tracks = $"/prestige/{id}/albums/album-1/tracks";
        (await owner.GetAsync(tracks)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync(tracks)).StatusCode);
        (await viewer.PostAsJsonAsync($"/api/catalog/friends/requests/{id}", new { })).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync($"/api/catalog/friends/requests/{viewerId}/accept", new { })).EnsureSuccessStatusCode();
        foreach (var path in new[] { tracks, $"/prestige/{id}/artists/artist-1/albums", $"/prestige/{id}/pinned",
            $"/profiles/{id}/favorites/tracks", $"/api/library/{id}/recently-updated" })
            Assert.Equal(HttpStatusCode.NotFound, (await viewer.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PostAsync($"/prestige/{id}/tracks/song-1/pin", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.PatchAsync($"/profiles/{id}/favorites/tracks/song-1", null)).StatusCode);
    }

    [Fact]
    public async Task CatalogRejectsLegacyListeningAndAnonymousIngestionBeforeProcessing()
    {
        var anonymous = app.GetTestClient();
        Assert.Equal(HttpStatusCode.Conflict, (await anonymous.PostAsync("/api/library/batch-update", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await anonymous.GetAsync("/spotify/henry/recent-likes")).StatusCode);
        var owner = Client("auth0|catalog-listener");
        var id = (await Me(owner)).GetProperty("id").GetString()!;
        foreach (var path in new[] { "/spotify/currently-playing", "/spotify/tracks/search?query=test",
            $"/profiles/{id}/recently-played", "/api/prestige-progress/tracks/song-1", "/api/debug/prestige-progress/config" })
            Assert.Equal(HttpStatusCode.Conflict, (await owner.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync($"/prestige/{id}/tracks", null)).StatusCode);
    }
}
