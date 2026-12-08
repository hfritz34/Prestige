# Operator catalog population

`Prestige.Catalog` imports a complete MusicBrainz release lookup JSON file into the catalog database. Imported music immediately works with stored search, collection saves, and ratings. The command is a one-off operator tool; it exposes no upload endpoint, runs no background synchronization, and makes no external HTTP requests.

## Running an import

Obtain a complete release lookup response with `inc=recordings+artist-credits&fmt=json` through an authorized source. Use a **release** ID, not a release-group or recording ID, and not a search-result fragment. Review the intended edition before importing. The operator supplies the database connection through `ConnectionStrings__Postgres`; do not place credentials in command arguments or commit them.

From the repository root, first apply the PostgreSQL migration chain (including `CatalogSources`):

```sh
dotnet ef database update --context PostgresPrestigeContext --project Prestige.Api
```

Preview the number of new artists, albums and tracks without writing rows:

```sh
dotnet run --project Prestige.Catalog -- --file /absolute/path/release.json
```

Apply the reviewed release:

```sh
dotnet run --project Prestige.Catalog -- --file /absolute/path/release.json --apply
```

The command refuses pending migrations and never applies them automatically. It does not start the API, require Auth0/Spotify/Azure configuration, or create a user, collection entry, listening total, or rating. `--help` describes the arguments. Exit codes: 0 success/no-op; 2 invalid input/configuration; 1 operational failure; 130 cancellation. Operational failures do not echo connection strings or raw provider documents. If commit status was uncertain, retry the same file.

## Identity, provenance, and retries

Each imported artist, album release, and release track gets a random internal ID. `CatalogSource` records provider, provider ID, internal item ID, source URL, core-data license, UTC import timestamp, and normalized content hash. Track sources additionally retain numeric disc/track positions. Source records have foreign keys and type/position checks. Existing SQL Server/Legacy models are unchanged; the migration belongs only to the PostgreSQL chain.

Artists are reused by MusicBrainz artist ID. Releases are distinguished by release ID, not album title. Tracks are scoped to release ID + track ID; a recording appearing on multiple releases does not collapse their rankings. This does not reconcile existing Spotify IDs or merge cross-provider duplicates.

Every apply is one transaction. PostgreSQL serializes imports with a transaction-scoped advisory lock; normal ratings and collection operations do not take that lock. Identical normalized metadata returns `alreadyImported: true` with unchanged internal IDs and zero new rows. Whitespace, JSON property order, ignored supplementary fields, and input track ordering do not change the normalized hash. A changed existing release is rejected before any writes; automatic corrections/deletions are intentionally not implemented. Existing shared artists retain their first stored name.

Only names, artist identities/credits, release/track identities, duration, and disc/track positions are imported. Raw documents, tags, community ratings, artist biographies, artwork, and unrelated fields are not stored. Current artist joins do not preserve credit join phrases or display-name variants. Unknown track duration follows the existing metadata convention of zero; it is not listening time. Artwork requires a separate source/rights decision.

## Bounds and supported releases

Each file is limited to 2 MiB, JSON depth 32, 50 discs, 500 tracks total, 500 distinct artists, and 50 credits per item. Names must be 1–255 printable characters. IDs must be nonempty UUIDs. Disc and track positions must be unique and contiguous from 1, each medium's supplied track count must match, and track offsets must be zero. Duplicate JSON properties and track IDs are rejected. Pregaps, data-track releases, and partial lists are not supported yet; unsupported metadata fails explicitly rather than producing a misleading complete album.

The tool validates shape and consistency; it does not authenticate the origin or truth of a local file. Database credentials are the administrative boundary. Use trusted, reviewed input files. Ordinary users cannot invoke an import through the web API.

## Provider access and launch scope

MusicBrainz documents its core database as CC0, separately from supplementary data. Its hosted API requires a meaningful User-Agent and has rate limits; its documentation distinguishes free non-commercial use from commercial access. An offline importer does not waive acquisition terms. Do not enable public on-demand retrieval until the intended access arrangement is settled. Sources: [data license](https://musicbrainz.org/doc/About/Data_License), [API documentation](https://musicbrainz.org/doc/MusicBrainz_API), [rate limits](https://musicbrainz.org/doc/MusicBrainz_API/Rate_Limiting).

This is a way to populate a selected starter catalog, not a complete global catalog. It does not select or load a production starter catalog, provision hosting, or change live Azure resources. On-demand discovery, artwork, edition selection UI, metadata correction/merging, provider access, and production deployment remain launch work.

## Validation

The parser was checked against a public release lookup response. A disposable PostgreSQL database was migrated, previewed, populated through the real command, and re-imported; the repeated apply returned the same album ID with zero new records. Tests cover invalid/bounded input, normalized hashes, privacy of imported fields, read-only preview, concurrent idempotency, stable source identity, same-title releases/artists, rollback after save before commit, rejection of changed metadata, and imported-music search/save/rating without provider credentials. No production database was populated by these checks.

## Album browsing

Catalog album-track reads now use the imported disc/track positions, independent of personal album rank. The web displays later-disc positions as `2.1`, `2.2`, etc. Catalog tracks with no stored source order retain a deterministic name/ID fallback and display an unknown position rather than a fabricated order. Legacy/demo browsing does not query the new provenance table.

Final local verification: 63 API tests passed with PostgreSQL 15 enabled (zero skips), and the Catalog production web build and operator CLI build passed. PostgreSQL readiness now rejects a reachable but partially migrated catalog until all migrations are applied.
