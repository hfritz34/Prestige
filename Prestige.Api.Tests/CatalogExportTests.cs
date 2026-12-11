using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.Catalog;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task MusicExportIncludesPrivateSavesIndependentRatingsAndSourcesOnlyForTheOwner()
    {
        var client = Client("auth0|export-owner");
        var ownerId = (await Me(client)).GetProperty("id").GetString()!;
        var otherId = (await Me(Client("auth0|export-other"))).GetProperty("id").GetString()!;
        string trackId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
            await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
            var track = await db.Tracks.Include(t => t.Album).FirstAsync();
            trackId = track.Id;
            var owner = await db.Users.FindAsync(ownerId) ?? throw new InvalidOperationException();
            owner.UpdateTokens("never-export-access-token", "never-export-refresh-token", DateTime.UtcNow.AddDays(1));
            // More than a UI page of private saved entries, plus a rating without collection membership.
            for (var i = 0; i < 101; i++)
            {
                var artist = new Artist($"saved-{i:000}", $"Saved artist {i}", []);
                db.Artists.Add(artist);
                var entry = new CollectionEntry(ownerId, "artist", artist.Id);
                entry.Update(i == 0, i == 1);
                db.CollectionEntries.Add(entry);
            }
            var category = await db.RatingCategories.FirstAsync();
            var rating = new Rating(owner, track.Id, "track", category, 1, 9m, track.Album.Id);
            rating.UpdateRankWithinAlbum(1);
            db.Ratings.Add(rating);
            var other = await db.Users.FindAsync(otherId) ?? throw new InvalidOperationException();
            var privateArtist = new Artist("other-private-id", "Other private music", []);
            db.Artists.Add(privateArtist);
            db.CollectionEntries.Add(new CollectionEntry(otherId, "artist", privateArtist.Id));
            db.Ratings.Add(new Rating(other, privateArtist.Id, "artist", category, 1, 7m));
            await db.SaveChangesAsync();
        }
        var response = await client.GetAsync($"/api/catalog/export?userId={otherId}");
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.True(response.Headers.CacheControl.Private);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("never-export", text);
        Assert.DoesNotContain("auth0|", text);
        Assert.DoesNotContain(otherId, text);
        Assert.DoesNotContain("Other private music", text);
        var export = JsonSerializer.Deserialize<CatalogMusicExport>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("music-catalog", export.Scope);
        Assert.Equal(1, export.SchemaVersion);
        Assert.Equal(DateTimeKind.Utc, export.GeneratedAt.Kind);
        Assert.Equal(ownerId, export.Profile.Id);
        Assert.Equal(101, export.SavedMusic.Count);
        Assert.Single(export.SavedMusic.Where(e => e.IsFavorite));
        Assert.Single(export.SavedMusic.Where(e => e.IsPinned));
        var exportedRating = Assert.Single(export.Ratings);
        Assert.Equal(trackId, exportedRating.ItemId);
        Assert.Equal(1, exportedRating.RankWithinAlbum);
        Assert.Null(exportedRating.PersonalScore);
        Assert.Equal(102, export.Music.Count);
        Assert.Contains(export.Music, m => m.ItemId == trackId && m.AlbumName == "Fixture Album");
        Assert.Equal(trackId, Assert.Single(export.Sources).ItemId);
        Assert.Equal(3, export.RatingCategories.Count);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync("/api/catalog/export")).StatusCode);
    }

    [Fact]
    public async Task EmptyMusicExportSucceedsWithoutCreatingMusicOrCollectionRows()
    {
        var client = Client("auth0|empty-export");
        var export = await client.GetFromJsonAsync<CatalogMusicExport>("/api/catalog/export");
        Assert.NotNull(export);
        Assert.Empty(export.SavedMusic);
        Assert.Empty(export.Ratings);
        Assert.Empty(export.Music);
        Assert.Empty(export.Sources);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
        Assert.Empty(await db.CollectionEntries.ToListAsync());
        Assert.Empty(await db.UserTracks.ToListAsync());
        Assert.Empty(await db.Tracks.ToListAsync());
    }

    [Theory]
    [InlineData("Legacy", "false")]
    [InlineData("Catalog", "true")]
    public async Task ExportRejectsLegacyAndLocalDemo(string mode, string demo)
    {
        app.Configuration["Prestige:Mode"] = mode;
        app.Configuration["LocalDemo:Enabled"] = demo;
        var response = await Client("auth0|unsupported-export").GetAsync("/api/catalog/export");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OversizedExportReturnsAnErrorInsteadOfAnAttachment(bool byteLimit)
    {
        var client = Client("auth0|large-export");
        var id = (await Me(client)).GetProperty("id").GetString()!;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
            var owner = await db.Users.FindAsync(id) ?? throw new InvalidOperationException();
            if (byteLimit) owner.UpdateProfile(null, new string('x', CatalogExportServices.MaxBytes));
            else
            {
                // Rating identity may outlive metadata. The export must still count and retain every rating.
                var category = await db.RatingCategories.FirstAsync();
                for (var i = 0; i <= CatalogExportServices.MaxItems; i++)
                    db.Ratings.Add(new Rating(owner, $"missing-{i}", "album", category, i, 5m));
            }
            await db.SaveChangesAsync();
        }
        var response = await client.GetAsync("/api/catalog/export");
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.DoesNotContain("schemaVersion", await response.Content.ReadAsStringAsync());
        if (!byteLimit)
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
            db.Ratings.Remove(await db.Ratings.FirstAsync());
            await db.SaveChangesAsync();
            var atLimit = await client.GetFromJsonAsync<CatalogMusicExport>("/api/catalog/export");
            Assert.Equal(CatalogExportServices.MaxItems, atLimit!.Ratings.Count);
            Assert.Empty(atLimit.Music); // Missing metadata does not erase the user's ratings.
        }
    }
}
