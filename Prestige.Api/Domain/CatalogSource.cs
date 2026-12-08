namespace Prestige.Api.Domain;

/// <summary>Provider identity and provenance are separate from the IDs used by ratings and collections.</summary>
public sealed class CatalogSource
{
    public string Provider { get; private set; } = "musicbrainz";
    public string ItemType { get; private set; } = "";
    public string ExternalId { get; private set; } = "";
    public string ItemId { get; private set; } = "";
    public string? TrackId { get; private set; }
    public string? AlbumId { get; private set; }
    public string? ArtistId { get; private set; }
    public string SourceUrl { get; private set; } = "";
    public string License { get; private set; } = "CC0-1.0";
    public string ContentHash { get; private set; } = "";
    public DateTime ImportedAt { get; private set; }
    public int? DiscNumber { get; private set; }
    public int? TrackNumber { get; private set; }

    private CatalogSource() { }
    public CatalogSource(string itemType, string externalId, string itemId, string sourceUrl, string contentHash,
        DateTime importedAt, int? discNumber = null, int? trackNumber = null)
    {
        ItemType = itemType; ExternalId = externalId; ItemId = itemId; SourceUrl = sourceUrl;
        ContentHash = contentHash; ImportedAt = importedAt; DiscNumber = discNumber; TrackNumber = trackNumber;
        switch (itemType)
        {
            case "track": TrackId = itemId; break;
            case "album": AlbumId = itemId; break;
            case "artist": ArtistId = itemId; break;
            default: throw new ArgumentException("Unknown catalog source item type.");
        }
    }
}
