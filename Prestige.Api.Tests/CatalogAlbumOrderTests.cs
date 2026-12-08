using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Api.Endpoints.Prestige;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task AlbumBrowsingUsesStoredDiscOrderInsteadOfAlphabeticalOrPersonalRankOrder()
    {
        var release = ReleaseFixture.Create();
        var second = release["media"]![0]!.DeepClone();
        second["position"] = 2;
        second["tracks"]![0]!["id"] = "00000000-0000-4000-8000-000000000013";
        second["tracks"]![1]!["id"] = "00000000-0000-4000-8000-000000000014";
        release["media"]!.AsArray().Insert(0, second); // Input disc order is deliberately reversed.
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
        var imported = await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(release), true);
        var logger = new BrowseLogger();
        var service = new PrestigeServices(db, logger, new ClaimsPrincipal(), new ConfigurationBuilder().Build(), null!);
        var response = JsonSerializer.SerializeToElement(await service.GetAlbumTracksWithRankings("unrated-viewer", imported.AlbumId!));
        var tracks = response.GetProperty("Tracks").EnumerateArray().ToList();
        Assert.Equal(new[] { 1, 1, 2, 2 }, tracks.Select(t => t.GetProperty("DiscNumber").GetInt32()));
        Assert.Equal(new[] { 1, 2, 1, 2 }, tracks.Select(t => t.GetProperty("TrackNumber").GetInt32()));
        Assert.Equal(new[] { "Second Alphabetically", "First Alphabetically", "Second Alphabetically", "First Alphabetically" },
            tracks.Select(t => t.GetProperty("TrackName").GetString()));
        Assert.All(tracks, track => Assert.Equal(JsonValueKind.Null, track.GetProperty("albumRanking").ValueKind));
        Assert.Empty(logger.Messages);
    }
}
