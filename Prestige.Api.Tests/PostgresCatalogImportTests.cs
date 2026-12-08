using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Prestige.Api.CatalogImport;
using Prestige.Api.Domain;

namespace Prestige.Api.Tests;

public sealed partial class PostgresDatabaseTests
{
    [PostgresFact]
    public async Task ImportPreviewIsReadOnlyAndConcurrentRetriesKeepStableIdsAndProvenance()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        var preview = await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()));
        Assert.Equal("preview", preview.Mode);
        Assert.Equal(1, preview.NewArtists);
        Assert.Null(preview.AlbumId);
        Assert.Empty(await db.Artists.ToListAsync());
        Assert.Empty(await db.Albums.ToListAsync());
        Assert.Empty(await db.CatalogSources.ToListAsync());
        var imports = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var requestDb = CreateContext();
            return await new CatalogReleaseImporter(requestDb).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
        }));
        Assert.Single(imports.Where(result => !result.AlreadyImported));
        Assert.Single(imports.Select(result => result.AlbumId).Distinct());
        Assert.Single(await db.Artists.ToListAsync());
        Assert.Single(await db.Albums.ToListAsync());
        Assert.Equal(2, await db.Tracks.CountAsync());
        var sources = await db.CatalogSources.ToListAsync();
        Assert.Equal(4, sources.Count);
        Assert.All(sources, source => { Assert.Equal("CC0-1.0", source.License); Assert.Equal(DateTimeKind.Utc, source.ImportedAt.Kind); });
        Assert.Equal(new[] { 1, 2 }, sources.Where(source => source.ItemType == "track").OrderBy(source => source.TrackNumber).Select(source => source.TrackNumber!.Value));
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.UserTracks.ToListAsync());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [PostgresFact]
    public async Task ReleaseIdentityPreventsTitleMergesAndSharedArtistsAreReused()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        async Task<CatalogImportResult> Import(string release, string artist)
        {
            await using var requestDb = CreateContext();
            return await new CatalogReleaseImporter(requestDb).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create(release, artist)), true);
        }
        var first = await Import(ReleaseFixture.ReleaseId, ReleaseFixture.ArtistId);
        var second = await Import("00000000-0000-4000-8000-000000000011", ReleaseFixture.ArtistId);
        var third = await Import("00000000-0000-4000-8000-000000000021", "00000000-0000-4000-8000-000000000022");
        Assert.Equal(0, second.NewArtists);
        Assert.Equal(1, third.NewArtists);
        Assert.Equal(3, new[] { first.AlbumId, second.AlbumId, third.AlbumId }.Distinct().Count());
        Assert.Equal(3, await db.Albums.CountAsync());
        Assert.Equal(2, await db.Artists.CountAsync()); // Same title/name is not identity.
        Assert.Equal(6, await db.Tracks.CountAsync()); // Track identity is scoped to its release.
    }

    [PostgresFact]
    public async Task ChangedReleaseAndFailedCommitCannotPartiallyChangeCatalogOrOpinions()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        await using (var failing = CreateContext(new FailImportedSave()))
            await Assert.ThrowsAsync<InvalidOperationException>(() => new CatalogReleaseImporter(failing)
                .ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true));
        Assert.Empty(await db.CatalogSources.ToListAsync());
        Assert.Empty(await db.Albums.ToListAsync());
        Assert.Empty(await db.Tracks.ToListAsync());
        Assert.Empty(await db.Artists.ToListAsync());
        await new CatalogReleaseImporter(db).ImportAsync(ReleaseFixture.Stream(ReleaseFixture.Create()), true);
        var track = await db.Tracks.FirstAsync();
        var user = new User("rater", "Rater", "rater", "", "", "", "");
        db.Users.Add(user);
        db.Ratings.Add(new Rating(user, track.Id, "track", (await db.RatingCategories.FindAsync(1))!, 1, 10m, track.Album.Id));
        db.CollectionEntries.Add(new CollectionEntry(user.Id, "track", track.Id));
        await db.SaveChangesAsync();
        var changed = ReleaseFixture.Create(); changed["title"] = "Renamed";
        await using (var requestDb = CreateContext())
            await Assert.ThrowsAsync<InvalidDataException>(() => new CatalogReleaseImporter(requestDb).ImportAsync(ReleaseFixture.Stream(changed), true));
        Assert.Equal("Fixture Album", (await db.Albums.AsNoTracking().SingleAsync()).Name);
        Assert.Equal(track.Id, (await db.Ratings.SingleAsync()).ItemId);
        Assert.Single(await db.CollectionEntries.ToListAsync());
    }

    private sealed class FailImportedSave : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Simulated failure before commit.");
    }
}
