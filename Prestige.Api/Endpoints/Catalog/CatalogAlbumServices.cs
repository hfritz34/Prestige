using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.Auth;
using Prestige.Api.CatalogImport;
using Prestige.Api.Data;
using Prestige.Api.Domain;

namespace Prestige.Api.Endpoints.Catalog;

public sealed record ArtistRelease(string Id, string Name, string? ImageUrl, AlbumScore? MyScore, int TrackCount, int RatedTracks);
public sealed record AlbumListener(string Id, string DisplayName);
public sealed record AlbumScore(string Category, decimal Score);
public sealed record TrackPlacement(string Category, int? Rank);
public sealed record RankedAlbumTrack(string Id, string Name, List<string> Artists, int? DiscNumber,
    int? TrackNumber, TrackPlacement? Mine, TrackPlacement? Theirs);
public sealed record AlbumRankings(string Id, string Name, List<string> Artists, string? ImageUrl,
    AlbumListener? Friend, AlbumScore? MyScore, AlbumScore? FriendScore, List<RankedAlbumTrack> Tracks);

public sealed class CatalogAlbumServices(PrestigeContext db, ClaimsPrincipal principal, IConfiguration configuration)
{
    public async Task<List<ArtistRelease>> ForArtistAsync(string artistId, int skip, int take, CancellationToken ct = default)
    {
        var viewer = CurrentAccount.GetUserId(principal, configuration)
            ?? throw new Exceptions.UnauthorizedException(401, "An authenticated account is required.");
        if (skip < 0 || take is < 1 or > 50)
            throw new Exceptions.ArgumentException(400, "Use skip >= 0 and take between 1 and 50.");
        var mine = db.Ratings.Where(r => r.User.Id == viewer);
        // Page the shared catalog first. Counts and scores are scoped to this page and viewer.
        return await db.Albums.Where(a => a.Artists.Any(artist => artist.Id == artistId))
            .OrderBy(a => a.Name).ThenBy(a => a.Id).Skip(skip).Take(take)
            .Select(a => new ArtistRelease(a.Id, a.Name,
                a.Images.OrderByDescending(i => i.Width).Select(i => i.Url).FirstOrDefault(),
                mine.Where(r => r.ItemType == "album" && r.ItemId == a.Id)
                    .Select(r => new AlbumScore(r.Category.Name, r.PersonalScore)).FirstOrDefault(),
                db.Tracks.Count(t => t.Album.Id == a.Id),
                db.Tracks.Count(t => t.Album.Id == a.Id && mine.Any(r => r.ItemType == "track"
                    && r.AlbumId == a.Id && r.ItemId == t.Id))))
            .ToListAsync(ct);
    }

    public async Task<AlbumRankings> ReadAsync(string albumId, string? compareWith, CancellationToken ct = default)
    {
        var viewer = CurrentAccount.GetUserId(principal, configuration)
            ?? throw new Exceptions.UnauthorizedException(401, "An authenticated account is required.");
        if (compareWith == viewer) compareWith = null;
        var unavailable = new Exceptions.NotFoundException(404, "Album or rankings unavailable.");
        var friends = db.Friendships.Where(f => f.UserId == viewer && f.Status == FriendRequestStatus.Accepted);
        AlbumListener? friend = null;
        if (compareWith != null)
        {
            friend = await friends.Where(f => f.FriendId == compareWith)
                .Select(f => new AlbumListener(f.FriendId, f.Friend.NickName == "" ? f.Friend.Name : f.Friend.NickName))
                .SingleOrDefaultAsync(ct) ?? throw unavailable;
        }
        var album = await db.Albums.Where(a => a.Id == albumId).Select(a => new {
            a.Name, Artists = a.Artists.OrderBy(x => x.Name).Select(x => x.Name).ToList(),
            Image = a.Images.OrderByDescending(x => x.Width).Select(x => x.Url).FirstOrDefault()
        }).SingleOrDefaultAsync(ct) ?? throw unavailable;

        var tracks = await db.Tracks.Where(t => t.Album.Id == albumId)
            .OrderBy(t => t.Name).ThenBy(t => t.Id).Take(MusicBrainzReleaseParser.MaxTracks + 1)
            .Select(t => new { t.Id, t.Name, Artists = t.Artists.OrderBy(x => x.Name).Select(x => x.Name).ToList() })
            .ToListAsync(ct);
        if (tracks.Count > MusicBrainzReleaseParser.MaxTracks)
            throw new Exceptions.ArgumentException(400, "This release exceeds the supported track limit.");
        var ids = tracks.Select(t => t.Id).ToArray();
        var order = await db.CatalogSources.Where(s => s.Provider == "musicbrainz" && s.ItemType == "track"
                && ids.Contains(s.ItemId))
            .Select(s => new { s.ItemId, s.DiscNumber, s.TrackNumber }).ToDictionaryAsync(s => s.ItemId, ct);

        // Recheck friendship in the ratings query itself. Never read a friend's saves or listening data.
        var ratings = await db.Ratings
            .Where(r => r.User.Id == viewer || (r.User.Id == compareWith && friends.Any(f => f.FriendId == r.User.Id)))
            .Where(r => (r.ItemType == "album" && r.ItemId == albumId) ||
                (r.ItemType == "track" && r.AlbumId == albumId && ids.Contains(r.ItemId)))
            .Select(r => new { UserId = r.User.Id, r.ItemType, r.ItemId, Category = r.Category.Name,
                r.RankWithinAlbum, r.PersonalScore })
            .ToDictionaryAsync(r => (r.UserId, r.ItemType, r.ItemId), ct);
        AlbumScore? Score(string? id) => id != null && ratings.TryGetValue((id, "album", albumId), out var r)
            ? new AlbumScore(r.Category, r.PersonalScore) : null;
        TrackPlacement? Placement(string? id, string trackId) =>
            id != null && ratings.TryGetValue((id, "track", trackId), out var r)
                ? new TrackPlacement(r.Category, r.RankWithinAlbum) : null;
        var rows = tracks.Select(t => {
            var source = order.GetValueOrDefault(t.Id);
            return new RankedAlbumTrack(t.Id, t.Name, t.Artists, source?.DiscNumber, source?.TrackNumber,
                Placement(viewer, t.Id), Placement(compareWith, t.Id));
        }).OrderBy(t => t.DiscNumber ?? int.MaxValue).ThenBy(t => t.TrackNumber ?? int.MaxValue).ToList();
        return new AlbumRankings(albumId, album.Name, album.Artists, album.Image, friend,
            Score(viewer), Score(compareWith), rows);
    }
}
