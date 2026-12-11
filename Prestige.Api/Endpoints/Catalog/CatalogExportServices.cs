using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.Auth;
using Prestige.Api.Data;

namespace Prestige.Api.Endpoints.Catalog;

public sealed record ExportProfile(string Id, string Name, string NickName, string? Bio);
public sealed record ExportSaved(string ItemType, string ItemId, bool IsFavorite, bool IsPinned, DateTime SavedAt, DateTime UpdatedAt);
public sealed record ExportRating(string ItemType, string ItemId, string? AlbumId, int CategoryId, int Position,
    int? RankWithinAlbum, decimal? PersonalScore, DateTime CreatedAt, DateTime UpdatedAt);
public sealed record ExportCategory(int Id, string Name, int DisplayOrder, decimal MinScore, decimal MaxScore);
public sealed record ExportCredit(string Id, string Name);
public sealed record ExportMusic(string ItemType, string ItemId, string Name, string? AlbumId, string? AlbumName, List<ExportCredit> Artists);
public sealed record ExportSource(string ItemType, string ItemId, string Provider, string ExternalId,
    string SourceUrl, string License, int? DiscNumber, int? TrackNumber);
public sealed record CatalogMusicExport(int SchemaVersion, string Scope, DateTime GeneratedAt, ExportProfile Profile,
    List<ExportSaved> SavedMusic, List<ExportRating> Ratings, List<ExportCategory> RatingCategories,
    List<ExportMusic> Music, List<ExportSource> Sources);

public sealed class CatalogExportLimitException : System.Exception;

/// <summary>A bounded, on-demand music snapshot; not an account-wide data-access archive.</summary>
public sealed class CatalogExportServices(PrestigeContext db, ClaimsPrincipal principal, IConfiguration configuration)
{
    public const int MaxItems = 5000;
    public const int MaxBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<byte[]> DownloadAsync(CancellationToken cancellationToken = default)
    {
        var owner = CurrentAccount.GetUserId(principal, configuration)
            ?? throw new Exceptions.UnauthorizedException(401, "An authenticated account is required.");
        if (!db.Database.IsNpgsql() && !db.Database.IsSqlite())
            throw new Exceptions.InvalidOperationException(400, "Catalog export requires the catalog database.");
        await using var transaction = await db.Database.BeginTransactionAsync(db.Database.IsNpgsql()
            ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, cancellationToken);
        var generatedAt = DateTime.UtcNow;
        var profile = await db.Users.AsNoTracking().Where(u => u.Id == owner)
            .Select(u => new ExportProfile(u.Id, u.Name, u.NickName, u.Bio)).SingleAsync(cancellationToken);
        var saved = await db.CollectionEntries.AsNoTracking().Where(e => e.UserId == owner)
            .OrderBy(e => e.ItemType).ThenBy(e => e.ItemId).Take(MaxItems + 1)
            .Select(e => new ExportSaved(e.ItemType, e.ItemId, e.IsFavorite, e.IsPinned, e.SavedAt, e.UpdatedAt))
            .ToListAsync(cancellationToken);
        if (saved.Count > MaxItems) throw new CatalogExportLimitException();
        // Ratings are independent of saved membership, including music removed from the collection.
        var ratings = await db.Ratings.AsNoTracking().Where(r => r.User.Id == owner)
            .OrderBy(r => r.ItemType).ThenBy(r => r.ItemId).Take(MaxItems - saved.Count + 1)
            .Select(r => new ExportRating(r.ItemType, r.ItemId, r.AlbumId, r.Category.Id, r.Position, r.RankWithinAlbum,
                r.ItemType == "track" ? null : (decimal?)r.PersonalScore, r.CreatedAt, r.UpdatedAt))
            .ToListAsync(cancellationToken);
        if (saved.Count + ratings.Count > MaxItems) throw new CatalogExportLimitException();
        var categories = await db.RatingCategories.AsNoTracking().OrderBy(c => c.DisplayOrder).ThenBy(c => c.Id)
            .Select(c => new ExportCategory(c.Id, c.Name, c.DisplayOrder, c.MinScore, c.MaxScore)).ToListAsync(cancellationToken);
        var keys = saved.Select(e => (e.ItemType, e.ItemId)).Concat(ratings.Select(r => (r.ItemType, r.ItemId))).Distinct().ToList();
        var tracks = keys.Where(k => k.ItemType == "track").Select(k => k.ItemId).ToArray();
        var albums = keys.Where(k => k.ItemType == "album").Select(k => k.ItemId).ToArray();
        var artists = keys.Where(k => k.ItemType == "artist").Select(k => k.ItemId).ToArray();
        var music = await db.Tracks.AsNoTracking().Where(t => tracks.Contains(t.Id)).OrderBy(t => t.Id)
            .Select(t => new ExportMusic("track", t.Id, t.Name, t.Album.Id, t.Album.Name,
                t.Artists.OrderBy(a => a.Id).Select(a => new ExportCredit(a.Id, a.Name)).ToList()))
            .AsSplitQuery().ToListAsync(cancellationToken);
        music.AddRange(await db.Albums.AsNoTracking().Where(a => albums.Contains(a.Id)).OrderBy(a => a.Id)
            .Select(a => new ExportMusic("album", a.Id, a.Name, null, null,
                a.Artists.OrderBy(artist => artist.Id).Select(artist => new ExportCredit(artist.Id, artist.Name)).ToList()))
            .AsSplitQuery().ToListAsync(cancellationToken));
        music.AddRange(await db.Artists.AsNoTracking().Where(a => artists.Contains(a.Id)).OrderBy(a => a.Id)
            .Select(a => new ExportMusic("artist", a.Id, a.Name, null, null, new List<ExportCredit>()))
            .ToListAsync(cancellationToken));
        var sources = await db.CatalogSources.AsNoTracking().Where(s =>
                (s.ItemType == "track" && tracks.Contains(s.ItemId)) || (s.ItemType == "album" && albums.Contains(s.ItemId))
                || (s.ItemType == "artist" && artists.Contains(s.ItemId)))
            .OrderBy(s => s.ItemType).ThenBy(s => s.ItemId).ThenBy(s => s.Provider).ThenBy(s => s.ExternalId).Take(MaxItems + 1)
            .Select(s => new ExportSource(s.ItemType, s.ItemId, s.Provider, s.ExternalId, s.SourceUrl, s.License, s.DiscNumber, s.TrackNumber))
            .ToListAsync(cancellationToken);
        if (sources.Count > MaxItems) throw new CatalogExportLimitException();
        var document = new CatalogMusicExport(1, "music-catalog", generatedAt, profile, saved, ratings, categories, music, sources);
        // Serialize completely before sending headers: oversized/cancelled downloads never look like a successful partial export.
        using var output = new LimitedBuffer();
        await JsonSerializer.SerializeAsync(output, document, JsonOptions, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return output.ToArray();
    }

    private sealed class LimitedBuffer : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Length + count > MaxBytes) throw new CatalogExportLimitException();
            base.Write(buffer, offset, count);
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Length + buffer.Length > MaxBytes) throw new CatalogExportLimitException();
            base.Write(buffer);
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }
    }
}
