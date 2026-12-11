using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.CatalogImport;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task DeleteRemovesOnlyOwnDataAndRevokesEveryLinkedIdentity()
    {
        var client = Client("auth0|delete-owner");
        var ownerId = (await Me(client)).GetProperty("id").GetString()!;
        var other = Client("auth0|delete-other");
        var otherId = (await Me(other)).GetProperty("id").GetString()!;
        using (var scope = app.Services.CreateScope())
            await AccountDeletionFixture.SeedAsync(scope.ServiceProvider.GetRequiredService<PrestigeContext>(), ownerId, otherId);

        // Supplied IDs cannot select another account: deletion is always for the trusted caller.
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/catalog/account?userId={otherId}");
        request.Headers.Add("X-Prestige-Confirmation", "delete-my-account");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        foreach (var endpoint in new[] { "/users/me", "/api/catalog/export", "/api/catalog/search?query=Fixture", "/api/rating/categories" })
        {
            var denied = await client.GetAsync(endpoint);
            Assert.Equal(HttpStatusCode.Gone, denied.StatusCode);
            Assert.Contains("account_deleted", await denied.Content.ReadAsStringAsync());
        }
        Assert.Equal(HttpStatusCode.Gone, (await client.DeleteAsync("/api/catalog/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Client("spotify|linked-deletion").GetAsync("/users/me")).StatusCode);
        Assert.Equal(otherId, (await Me(other)).GetProperty("id").GetString());
        using (var scope = app.Services.CreateScope())
            await AccountDeletionFixture.VerifyAsync(scope.ServiceProvider.GetRequiredService<PrestigeContext>(), ownerId, otherId);

        // Issuer and full subject remain significant; suffix matching must not revoke another login.
        Assert.NotNull((await Me(Client("spotify|delete-owner"))).GetProperty("id").GetString());
        Assert.NotNull((await Me(Client("auth0|delete-owner", "https://other.example.com/"))).GetProperty("id").GetString());
    }

    [Fact]
    public async Task DeleteRequiresAuthenticationAndExplicitConfirmation()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().DeleteAsync("/api/catalog/account")).StatusCode);
        var client = Client("auth0|keep-owner");
        var id = (await Me(client)).GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync("/api/catalog/account")).StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/catalog/account");
        request.Headers.Add("X-Prestige-Confirmation", "wrong");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        Assert.Equal(id, (await Me(client)).GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("Legacy", "false")]
    [InlineData("Catalog", "true")]
    public async Task DeleteRejectsLegacyAndLocalDemo(string mode, string demo)
    {
        app.Configuration["Prestige:Mode"] = mode;
        app.Configuration["LocalDemo:Enabled"] = demo;
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/catalog/account");
        request.Headers.Add("X-Prestige-Confirmation", "delete-my-account");
        Assert.Equal(HttpStatusCode.Conflict, (await Client("auth0|unsupported-delete").SendAsync(request)).StatusCode);
    }
}

internal static class AccountDeletionFixture
{
    internal static async Task SeedAsync(PrestigeContext db, string ownerId, string otherId)
    {
        await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
        var track = await db.Tracks.Include(t => t.Album).Include(t => t.Artists).FirstAsync();
        var artist = track.Artists.First();
        var category = await db.RatingCategories.FirstAsync();
        foreach (var id in new[] { ownerId, otherId })
        {
            var user = (await db.Users.FindAsync(id))!;
            if (!await db.UserConsents.AnyAsync(c => c.UserId == id)) db.UserConsents.Add(new UserConsent(id, "v1"));
            user.UpdateTokens("secret-access", "secret-refresh", DateTime.UtcNow.AddDays(1));
            db.CollectionEntries.Add(new CollectionEntry(id, "track", track.Id));
            db.Ratings.Add(new Rating(user, track.Id, "track", category, 1, 8m, track.Album.Id));
            db.RatingComparisons.Add(new RatingComparison(user, track.Id, "other-track", "track", track.Id));
            db.UserTracks.Add(new UserTrack(user, 100, track));
            db.UserAlbums.Add(new UserAlbum(user, 100, track.Album));
            db.UserArtists.Add(new UserArtist(user, 100, artist));
            db.ImportHistories.Add(new ImportHistory(id, "hash", "private-history.json", "batch"));
        }
        var owner = (await db.Users.FindAsync(ownerId))!;
        db.UserIdentities.Add(new UserIdentity("https://accounts.example.com/", "spotify|linked-deletion", owner));
        db.Friendships.AddRange(
            new Friendship { UserId = ownerId, FriendId = otherId, Status = FriendRequestStatus.Accepted, RequestDate = DateTime.UtcNow },
            new Friendship { UserId = otherId, FriendId = ownerId, Status = FriendRequestStatus.Accepted, RequestDate = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    internal static async Task VerifyAsync(PrestigeContext db, string ownerId, string otherId)
    {
        db.ChangeTracker.Clear();
        Assert.False(await db.Users.AnyAsync(u => u.Id == ownerId));
        Assert.Equal(otherId, (await db.Users.SingleAsync()).Id);
        Assert.Empty(await db.Friendships.ToListAsync());
        Assert.Equal(otherId, (await db.CollectionEntries.SingleAsync()).UserId);
        Assert.Equal(otherId, (await db.UserConsents.SingleAsync()).UserId);
        Assert.Equal(4, await db.ConsentEvents.CountAsync());
        Assert.All(await db.ConsentEvents.ToListAsync(), e => Assert.Equal(otherId, e.UserId));
        Assert.Equal(otherId, (await db.ImportHistories.SingleAsync()).UserId);
        Assert.Equal(otherId, await db.Ratings.Select(r => EF.Property<string>(r, "UserId")).SingleAsync());
        Assert.Equal(otherId, await db.RatingComparisons.Select(r => EF.Property<string>(r, "UserId")).SingleAsync());
        Assert.Equal(otherId, await db.UserTracks.Select(r => EF.Property<string>(r, "UserId")).SingleAsync());
        Assert.Equal(otherId, await db.UserAlbums.Select(r => EF.Property<string>(r, "UserId")).SingleAsync());
        Assert.Equal(otherId, await db.UserArtists.Select(r => EF.Property<string>(r, "UserId")).SingleAsync());
        Assert.Equal(2, await db.UserIdentities.CountAsync(i => i.UserId == null));
        Assert.NotEmpty(await db.Tracks.ToListAsync());
        Assert.NotEmpty(await db.Albums.ToListAsync());
        Assert.NotEmpty(await db.Artists.ToListAsync());
        Assert.NotEmpty(await db.CatalogSources.ToListAsync());
        Assert.Equal(3, await db.RatingCategories.CountAsync());
    }
}
