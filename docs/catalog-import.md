# Operator catalog population

`Prestige.Catalog` imports a complete MusicBrainz release lookup JSON file into the catalog database. Imported music immediately works with stored search, collection saves, and ratings. The command is a one-off operator tool; it exposes no upload endpoint and runs no background synchronization. Local file preview/import makes no external HTTP requests. Explicit `--search` and `--fetch` commands provide bounded operator discovery without touching the database.

## Finding and reviewing a release

Use the network commands only under an authorized MusicBrainz access arrangement. They are operator tooling, not public on-demand retrieval. Set a meaningful application/version and contact identifier; this is not a provider credential:

```sh
export PRESTIGE_MUSICBRAINZ_USER_AGENT='PrestigeCatalog/0.1 (https://github.com/hfritz34/Prestige)'
dotnet run --project Prestige.Catalog -- --search 'Release title' --artist 'Artist name'
```

Search sends one request and returns up to ten release editions with IDs, titles, artists, dates, countries, status, edition notes, and track counts when available. These are candidates, not guaranteed supported imports. Title and optional artist are trimmed, bounded to 120 printable characters, escaped as literal Lucene phrases, and URL-encoded. Search never fetches more pages or picks the first match automatically. Narrow the query if `mayHaveMore` is true. Review the edition using its `sourceUrl`.

Fetch the selected **release UUID** into a new file:

```sh
dotnet run --project Prestige.Catalog -- --fetch <release-uuid> --output /absolute/path/release.json
```

Fetch makes one complete release lookup, verifies its identity and all existing import bounds, then publishes the file atomically. Existing files are never overwritten, including if another process creates the destination during the request. Invalid/partial responses leave no published release file. Standard output shows normalized metadata, ordered tracks, and a content hash for review. The local JSON file retains the provider response, including fields the importer ignores; it is not a database record. Keep it only for the review/retry period, and do not commit it. Search/fetch require no database, Auth0, Spotify, or Azure configuration. They cannot be combined with `--apply`; preview and apply the reviewed file using the commands below.

Requests use HTTPS to the fixed MusicBrainz host, an identified User-Agent, a 15-second request/body timeout, a 2 MiB streamed-response cap, no redirect following, and no automatic retries. Provider error bodies are never printed. HTTP failures report a status code; transport failures report a safe error category. A throttled/failed request still consumes budget.

A persistent counter in the operating system's local application-data directory under `Prestige/catalog-discovery` limits this operator tool to **100 requests per UTC day**. Separate CLI processes sharing that directory serialize through a file lock and space reservations by at least 1.1 seconds; the lock remains held through the response body. Waiting for a lock/request is bounded to 30 seconds. Budget replacement is atomic. Corrupt counters or a clock moving behind the last reservation fail closed and require operator review. Do not delete the counter or change the application-data location to bypass limits.

This is a local guard for one operator account on one machine. It does not coordinate other applications, other accounts/machines behind the same IP, or public API replicas, and is not a provider billing guarantee. Public retrieval will need a shared quota/cache and a settled access arrangement. There is no hosted polling, scheduler, or recurring infrastructure added here.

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

The command refuses pending migrations and never applies them automatically. It does not start the API, require Auth0/Spotify/Azure configuration, or create a user, collection entry, listening total, or rating. `--help` describes the arguments. Exit codes: 0 success/no-op; 2 invalid input/configuration or local file/budget failure; 1 database/network failure or discovery timeout; 130 operator cancellation. Operational failures do not echo connection strings or raw provider documents. If commit status was uncertain, retry the same file.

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

This is a way to populate a selected starter catalog, not a complete global catalog. It does not select or load a production starter catalog, provision hosting, or change live Azure resources. Public on-demand discovery, artwork, edition selection UI, metadata correction/merging, provider access, and production deployment remain launch work.

## Validation

The parser was checked against a public release lookup response. A disposable PostgreSQL database was migrated, previewed, populated through the real command, and re-imported; the repeated apply returned the same album ID with zero new records. Tests cover invalid/bounded input, normalized hashes, privacy of imported fields, read-only preview, concurrent idempotency, stable source identity, same-title releases/artists, rollback after save before commit, rejection of changed metadata, and imported-music search/save/rating without provider credentials. No production database was populated by these checks.

## Album browsing

Catalog album-track reads now use the imported disc/track positions, independent of personal album rank. The web displays later-disc positions as `2.1`, `2.2`, etc. Catalog tracks with no stored source order retain a deterministic name/ID fallback and display an unknown position rather than a fabricated order. Legacy/demo browsing does not query the new provenance table.

Previous local verification: 63 API tests passed with PostgreSQL 15 enabled (zero skips), and the Catalog production web build and operator CLI build passed. PostgreSQL readiness now rejects a reachable but partially migrated catalog until all migrations are applied.

## Discovery validation

The expanded suite passes 91 tests with PostgreSQL enabled (zero skips). Discovery checks use an injected HTTP handler and temporary budget directories; they cover literal queries, edition summaries, empty/bounded results, invalid provider documents, bounded streaming, HTTP failures without retries, matching release identity, cancellation, file collisions, persistent budgets, concurrent gates, UTC rollover, corrupt-state refusal, and separation of network commands from apply. A manual public search returned six editions; a selected release fetched successfully and passed the real database preview against the disposable local catalog. An earlier live request failed and was not automatically retried. These checks do not establish commercial access or validate production deployment.
