using System.Security.Cryptography;
using System.Text.Json;

namespace Prestige.Api.CatalogImport;

public sealed record ImportArtist(string Id, string Name);
public sealed record ImportTrack(string Id, string Name, int DurationMs, int DiscNumber, int TrackNumber, List<string> ArtistIds);
public sealed record ImportRelease(string Id, string Name, List<string> ArtistIds, List<ImportArtist> Artists, List<ImportTrack> Tracks)
{
    // Hash only the normalized metadata we use: formatting and ignored upstream fields do not create conflicts.
    public string ContentHash => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this,
        HashOptions))).ToLowerInvariant();
    private static readonly JsonSerializerOptions HashOptions = new() { IgnoreReadOnlyProperties = true };
}

public static class MusicBrainzReleaseParser
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxTracks = 500;
    public const int MaxArtists = 500;

    public static async Task<ImportRelease> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int length;
        while ((length = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + length > MaxBytes) throw new InvalidDataException("Release file exceeds 2 MiB.");
            buffer.Write(chunk, 0, length);
        }
        try
        {
            using var json = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            RejectDuplicateProperties(json.RootElement);
            return Parse(json.RootElement);
        }
        catch (JsonException exception) { throw new InvalidDataException("Expected a complete MusicBrainz release lookup JSON document.", exception); }
    }

    private static ImportRelease Parse(JsonElement root)
    {
        var artists = new Dictionary<string, ImportArtist>(StringComparer.Ordinal);
        List<string> Credits(JsonElement item)
        {
            var result = new List<string>();
            foreach (var credit in Array(item, "artist-credit", 1, 50))
            {
                var artist = Field(credit, "artist");
                var value = new ImportArtist(Id(artist), Name(artist, "name"));
                if (artists.TryGetValue(value.Id, out var previous) && previous.Name != value.Name)
                    throw new InvalidDataException("One artist ID has conflicting names in this file.");
                artists[value.Id] = value;
                if (artists.Count > MaxArtists) throw new InvalidDataException("Release exceeds 500 artists.");
                if (!result.Contains(value.Id)) result.Add(value.Id);
            }
            return result;
        }
        var releaseId = Id(root);
        var name = Name(root, "title");
        var releaseArtists = Credits(root);
        var tracks = new List<ImportTrack>();
        var media = Array(root, "media", 1, 50).OrderBy(m => Number(m, "position", 1, 50)).ToList();
        for (var disc = 0; disc < media.Count; disc++)
        {
            var medium = media[disc];
            if (Number(medium, "position", 1, 50) != disc + 1)
                throw new InvalidDataException("Disc positions must be unique and contiguous from 1.");
            if (medium.TryGetProperty("pregap", out var pregap) && pregap.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("Pregap releases are not supported by this importer yet.");
            if (medium.TryGetProperty("data-tracks", out var dataTracks) && dataTracks.ValueKind != JsonValueKind.Null
                && (dataTracks.ValueKind != JsonValueKind.Array || dataTracks.GetArrayLength() != 0))
                throw new InvalidDataException("Releases with data tracks are not supported yet.");
            if (medium.TryGetProperty("track-offset", out _) && Number(medium, "track-offset", 0, MaxTracks) != 0)
                throw new InvalidDataException("Partial track lists cannot be imported.");
            var rows = Array(medium, "tracks", 1, MaxTracks).OrderBy(t => Number(t, "position", 1, MaxTracks)).ToList();
            if (rows.Count != Number(medium, "track-count", 1, MaxTracks))
                throw new InvalidDataException("Track count does not match the supplied complete track list.");
            for (var position = 0; position < rows.Count; position++)
            {
                var track = rows[position];
                if (Number(track, "position", 1, MaxTracks) != position + 1)
                    throw new InvalidDataException("Track positions must be unique and contiguous from 1.");
                // Unknown duration is represented by the existing DTO convention, zero; no listening time is created.
                var duration = track.TryGetProperty("length", out var value) && value.ValueKind != JsonValueKind.Null
                    ? Number(track, "length", 0, 86_400_000) : 0;
                tracks.Add(new ImportTrack(Id(track), Name(track, "title"), duration, disc + 1, position + 1, Credits(track)));
                if (tracks.Count > MaxTracks) throw new InvalidDataException("Release exceeds 500 tracks.");
            }
        }
        if (tracks.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() != tracks.Count)
            throw new InvalidDataException("Track IDs must be unique within a release.");
        return new ImportRelease(releaseId, name, releaseArtists, artists.Values.OrderBy(a => a.Id, StringComparer.Ordinal).ToList(), tracks);
    }

    private static JsonElement Field(JsonElement item, string key) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value)
        ? value : throw new InvalidDataException($"Required field '{key}' is missing.");
    private static List<JsonElement> Array(JsonElement item, string key, int min, int max)
    {
        var value = Field(item, key);
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < min || value.GetArrayLength() > max)
            throw new InvalidDataException($"Field '{key}' must contain {min}–{max} entries.");
        return value.EnumerateArray().ToList();
    }
    private static int Number(JsonElement item, string key, int min, int max)
    {
        var value = Field(item, key);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number) || number < min || number > max)
            throw new InvalidDataException($"Field '{key}' must be an integer between {min} and {max}.");
        return number;
    }
    private static string Name(JsonElement item, string key)
    {
        var value = Field(item, key);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Length > 255
            || value.GetString()!.Any(char.IsControl))
            throw new InvalidDataException($"Field '{key}' must contain 1–255 printable characters.");
        return value.GetString()!.Trim();
    }
    private static string Id(JsonElement item)
    {
        var value = Field(item, "id");
        if (value.ValueKind != JsonValueKind.String || !Guid.TryParseExact(value.GetString(), "D", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Expected a nonempty MusicBrainz UUID.");
        return id.ToString("D");
    }
    private static void RejectDuplicateProperties(JsonElement item)
    {
        if (item.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in item.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate JSON properties are not supported.");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (item.ValueKind == JsonValueKind.Array)
            foreach (var child in item.EnumerateArray()) RejectDuplicateProperties(child);
    }
}
