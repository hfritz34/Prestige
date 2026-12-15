using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.Catalog;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    private const string AlbumPath = "/api/catalog/albums/album-1/rankings";

    [Fact]
    public async Task AlbumLinksCompareOnlyAuthorizedRatingsAndRecheckAccessOnEveryRead()
    {
        await SeedCatalogAsync();
        var me = Client("auth0|album-viewer");
        var friend = Client("auth0|album-friend");
        var viewerId = (await Me(me)).GetProperty("id").GetString()!;
        var friendId = (await Me(friend)).GetProperty("id").GetString()!;
        var shared = $"{AlbumPath}?compareWith={friendId}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync(shared)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await me.GetAsync(shared)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await me.GetAsync("/api/catalog/albums/missing/rankings")).StatusCode);
        (await me.PostAsJsonAsync($"/api/catalog/friends/requests/{friendId}", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await me.GetAsync(shared)).StatusCode);
        (await friend.PostAsJsonAsync($"/api/catalog/friends/requests/{viewerId}/accept", new { })).EnsureSuccessStatusCode();
        (await friend.PatchAsJsonAsync($"/users/{friendId}/profile", new { nickName = "Jazz fan", bio = "private context" })).EnsureSuccessStatusCode();
        (await friend.PatchAsJsonAsync("/api/collection/track/song-1", new { isPinned = true })).EnsureSuccessStatusCode();
        foreach (var (client, song) in new[] { (me, "song-1"), (me, "song-2"), (friend, "song-1") })
            (await client.PostAsJsonAsync("/api/rating/save", new { itemType = "track", itemId = song, position = 1, categoryId = 1 })).EnsureSuccessStatusCode();
        (await friend.PostAsJsonAsync("/api/rating/save", new { itemType = "album", itemId = "album-1", position = 0, categoryId = 1 })).EnsureSuccessStatusCode();
        (await me.DeleteAsync("/api/collection/track/song-1")).EnsureSuccessStatusCode();
        var response = await me.GetAsync(shared);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);
        var json = await response.Content.ReadAsStringAsync();
        foreach (var field in new[] { "private context", "email", "isPinned", "isFavorite", "personalScore", "listeningTime", "auth0|" })
            Assert.DoesNotContain(field, json, StringComparison.OrdinalIgnoreCase);
        var album = JsonSerializer.Deserialize<AlbumRankings>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("Jazz fan", album.Friend!.DisplayName);
        Assert.Equal(friendId, album.Friend.Id);
        Assert.Null(album.MyScore);
        Assert.True(album.FriendScore!.Score > 0);
        Assert.Equal(2, album.Tracks.Count);
        Assert.Equal(2, album.Tracks[0].Mine!.Rank);
        Assert.Equal(1, album.Tracks[0].Theirs!.Rank);
        Assert.Equal(1, album.Tracks[1].Mine!.Rank);
        Assert.Null(album.Tracks[1].Theirs);
        Assert.Null(album.Tracks[0].TrackNumber);
        var own = (await friend.GetFromJsonAsync<AlbumRankings>(shared))!;
        Assert.Null(own.Friend);
        Assert.All(own.Tracks, row => Assert.Null(row.Theirs));
        Assert.Equal(album.FriendScore, own.MyScore);
        Assert.Equal(HttpStatusCode.NotFound, (await Client("auth0|third").GetAsync(shared)).StatusCode);
        (await friend.DeleteAsync($"/api/catalog/friends/{viewerId}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await me.GetAsync(shared)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await me.GetAsync(AlbumPath)).StatusCode);
    }

    [Fact]
    public async Task AlbumFilterScopesRatingPeersBeforePagingEvenForReleasesWithIdenticalNames()
    {
        await SeedCatalogAsync();
        var client = Client("auth0|peers");
        var id = (await Me(client)).GetProperty("id").GetString()!;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
        var user = await db.Users.SingleAsync(u => u.Id == id);
        var category = await db.RatingCategories.FirstAsync();
        db.Albums.Add(new Album("second", "Album", [], []));
        db.Ratings.AddRange(new Rating(user, "other", "track", category, 1, 9m, "second"),
            new Rating(user, "song-2", "track", category, 2, 8m, "album-1"));
        await db.SaveChangesAsync();
        var rows = await client.GetFromJsonAsync<List<CatalogRatingResponse>>("/api/catalog/ratings/track?albumId=album-1&take=1");
        Assert.Equal("song-2", Assert.Single(rows!).Rating.ItemId);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/catalog/ratings/artist?albumId=album-1")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<AlbumRankings>("/api/catalog/albums/second/rankings"))!.Tracks);
    }

    [Fact]
    public async Task ArtistReleasesIncludeUnratedAlbumsAndOnlyTheViewersProgress()
    {
        await SeedCatalogAsync();
        var client = Client("auth0|artist-viewer");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PrestigeContext>();
        db.Albums.Add(new Album("album-2", "Album", [], [await db.Artists.SingleAsync()]));
        db.Albums.Add(new Album("unrelated", "Another", [], [new Artist("other", "Artist", [])]));
        await db.SaveChangesAsync();
        const string path = "/api/catalog/artists/artist-1/albums";
        (await client.PostAsJsonAsync("/api/rating/save", new { itemType = "track", itemId = "song-1", position = 1, categoryId = 1 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/rating/save", new { itemType = "album", itemId = "album-1", position = 0, categoryId = 1 })).EnsureSuccessStatusCode();
        var first = Assert.Single((await client.GetFromJsonAsync<List<ArtistRelease>>(path + "?take=1"))!);
        Assert.Equal("album-1", first.Id);
        Assert.Equal(1, first.RatedTracks);
        Assert.Equal(2, first.TrackCount);
        Assert.NotNull(first.MyScore);
        var second = Assert.Single((await client.GetFromJsonAsync<List<ArtistRelease>>(path + "?skip=1"))!);
        Assert.Equal("album-2", second.Id);
        Assert.Null(second.MyScore);
        Assert.Equal(0, second.TrackCount);
        var other = await Client("auth0|another-viewer").GetFromJsonAsync<List<ArtistRelease>>(path);
        Assert.All(other!, row => { Assert.Null(row.MyScore); Assert.Equal(0, row.RatedTracks); });
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?take=51")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + "?skip=-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("Legacy", "false")]
    [InlineData("Catalog", "true")]
    public async Task AlbumComparisonsRequireCatalogMode(string mode, string demo)
    {
        app.Configuration["Prestige:Mode"] = mode;
        app.Configuration["LocalDemo:Enabled"] = demo;
        Assert.Equal(HttpStatusCode.Conflict, (await Client("auth0|other-mode").GetAsync(AlbumPath)).StatusCode);
    }
}

public sealed partial class PostgresDatabaseTests
{
    [PostgresFact]
    public async Task AlbumComparisonReadsSourceOrderAndRanksIndependentlyOnPostgres()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        var imported = await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
        var me = new User("mine", "One", "Me", "", "", "", "");
        var friend = new User("friend", "Two", "Friend", "", "", "", "");
        db.Users.AddRange(me, friend);
        db.Friendships.Add(new Friendship { UserId = me.Id, FriendId = friend.Id, Status = FriendRequestStatus.Accepted });
        var track = await db.Tracks.SingleAsync(t => t.Name == "First Alphabetically");
        var rating = new Rating(friend, track.Id, "track", await db.RatingCategories.FirstAsync(), 1, 9m, imported.AlbumId);
        rating.UpdateRankWithinAlbum(1);
        db.Ratings.Add(rating);
        await db.SaveChangesAsync();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("prestige:account_id", me.Id)], "Prestige.Account"));
        var service = new CatalogAlbumServices(db, principal, new ConfigurationBuilder().Build());
        var result = await service.ReadAsync(imported.AlbumId!, friend.Id);
        Assert.Equal("Fixture Album", result.Name);
        var artistId = await db.Albums.SelectMany(a => a.Artists).Select(a => a.Id).FirstAsync();
        var release = Assert.Single(await service.ForArtistAsync(artistId, 0, 20));
        Assert.Equal(2, release.TrackCount);
        Assert.Equal(0, release.RatedTracks);
        Assert.Null(release.MyScore);
        Assert.Equal(new int?[] { 1, 2 }, result.Tracks.Select(t => t.TrackNumber));
        Assert.Equal(track.Id, result.Tracks[1].Id);
        Assert.Equal(1, result.Tracks[1].Theirs!.Rank);
        Assert.All(result.Tracks, t => Assert.Null(t.Mine));
        Assert.Empty(await db.CollectionEntries.ToListAsync());
        Assert.Empty(await db.UserTracks.ToListAsync());
    }
}
