using Microsoft.EntityFrameworkCore;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.Spotify.RequestResponse;

namespace Prestige.Api.CatalogImport;

public sealed record CatalogImportResult(string Mode, string ReleaseId, string ReleaseName, string? AlbumId,
    bool AlreadyImported, int NewArtists, int NewAlbums, int NewTracks);

/// <summary>Operator-only import service. It is not registered as a public HTTP endpoint or background job.</summary>
public sealed class CatalogReleaseImporter(PrestigeContext db)
{
    public async Task<CatalogImportResult> ImportAsync(Stream input, bool apply = false, CancellationToken cancellationToken = default)
    {
        var release = await MusicBrainzReleaseParser.ReadAsync(input, cancellationToken);
        if (!db.Database.IsNpgsql() && !db.Database.IsSqlite())
            throw new InvalidOperationException("Catalog imports require PostgreSQL (SQLite is supported only for tests).");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // One global catalog-import lock; normal user reads/rating writes do not take it.
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(175134, 1)", cancellationToken);
        var hash = release.ContentHash;
        var existing = await db.CatalogSources.AsNoTracking().SingleOrDefaultAsync(s => s.Provider == "musicbrainz"
            && s.ItemType == "album" && s.ExternalId == release.Id, cancellationToken);
        if (existing != null)
        {
            if (existing.ContentHash != hash)
                throw new InvalidDataException("This release was already imported with different metadata. No changes applied; review it before attempting an update.");
            return new(apply ? "apply" : "preview", release.Id, release.Name, existing.ItemId, true, 0, 0, 0);
        }
        var artistIds = release.Artists.Select(a => a.Id).ToList();
        var known = await db.CatalogSources.AsNoTracking().Where(s => s.Provider == "musicbrainz" && s.ItemType == "artist"
            && artistIds.Contains(s.ExternalId)).ToDictionaryAsync(s => s.ExternalId, cancellationToken);
        var newArtists = release.Artists.Count - known.Count;
        if (!apply) return new("preview", release.Id, release.Name, null, false, newArtists, 1, release.Tracks.Count);

        var internalIds = known.Values.Select(s => s.ItemId).ToList();
        var storedArtists = await db.Artists.Where(a => internalIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, cancellationToken);
        var artists = new Dictionary<string, Artist>(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        foreach (var artist in release.Artists)
        {
            if (known.TryGetValue(artist.Id, out var identity)) artists[artist.Id] = storedArtists[identity.ItemId];
            else
            {
                var item = new Artist(Guid.NewGuid().ToString("N"), artist.Name, []);
                artists[artist.Id] = item;
                db.Artists.Add(item);
                db.CatalogSources.Add(new("artist", artist.Id, item.Id, $"https://musicbrainz.org/artist/{artist.Id}", hash, now));
            }
        }
        var album = new Album(Guid.NewGuid().ToString("N"), release.Name, [], release.ArtistIds.Select(id => artists[id]).ToList());
        db.Albums.Add(album);
        var sourceUrl = $"https://musicbrainz.org/release/{release.Id}";
        db.CatalogSources.Add(new("album", release.Id, album.Id, sourceUrl, hash, now));
        foreach (var track in release.Tracks)
        {
            var item = new Track(new TrackResponse { Id = Guid.NewGuid().ToString("N"), Name = track.Name, DurationMs = track.DurationMs },
                album, track.ArtistIds.Select(id => artists[id]).ToList());
            db.Tracks.Add(item);
            // Release-track identity, not recording identity: the same recording can appear on multiple albums.
            db.CatalogSources.Add(new("track", $"{release.Id}/{track.Id}", item.Id, sourceUrl, hash, now, track.DiscNumber, track.TrackNumber));
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new("apply", release.Id, release.Name, album.Id, false, newArtists, 1, release.Tracks.Count);
    }
}
