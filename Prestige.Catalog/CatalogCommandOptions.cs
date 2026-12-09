namespace Prestige.Catalog;

public sealed record CatalogCommandOptions(string Mode, string Value, string? Artist = null, string? Output = null, bool Apply = false)
{
    public const string Usage = """
        Usage:
          Prestige.Catalog --file <release.json> [--apply]
          Prestige.Catalog --search <release title> [--artist <artist name>]
          Prestige.Catalog --fetch <release UUID> --output <new release.json>
          Prestige.Catalog --help

        --file previews by default. Set ConnectionStrings__Postgres; apply migrations separately first.
        --search and --fetch make one provider request and never access the database.
        Set PRESTIGE_MUSICBRAINZ_USER_AGENT to app/version (contact URL or email).
        Use only with authorized provider access; see docs/catalog-import.md.
        Review the fetched file, then run --file to preview and --file ... --apply to import it.
        Discovery is limited to 100 requests per UTC day for this operator on this machine.
        """;

    public static CatalogCommandOptions Parse(string[] args) => args switch
    {
        ["--help"] => new("help", ""),
        ["--file", var file] => new("file", Nonempty(file)),
        ["--file", var file, "--apply"] => new("file", Nonempty(file), Apply: true),
        ["--search", var title] => new("search", Nonempty(title)),
        ["--search", var title, "--artist", var artist] => new("search", Nonempty(title), Artist: Nonempty(artist)),
        ["--fetch", var id, "--output", var output] => new("fetch", Nonempty(id), Output: Nonempty(output)),
        _ => throw new InvalidDataException(Usage)
    };

    private static string Nonempty(string value) => !string.IsNullOrWhiteSpace(value) ? value
        : throw new InvalidDataException(Usage);
}
