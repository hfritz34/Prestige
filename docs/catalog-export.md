# Personal music export

Catalog Settings now provides **Download music**, an explicit JSON download of the signed-in user's last saved music profile, collection, favorites, pins, and ratings. Unsaved form edits are not exported. The downloaded file includes private saved music; it is not a public sharing link or an automatic backup.

## Contract and scope

Authenticated `GET /api/catalog/export` derives ownership exclusively from the server-created account identity. It accepts no target user. Legacy and Local Demo deployments return 409. Successful responses have content type `application/json`, attachment filename `prestige-music.json`, and `Cache-Control: private, no-store`.

Schema version 1 contains:

- `scope: "music-catalog"`, `schemaVersion`, and UTC `generatedAt`.
- `profile`: the owner's internal ID, name, display name, and bio.
- `savedMusic`: item type/ID, independent favorite and pin flags, saved/updated timestamps. Private unfeatured entries are included.
- `ratings`: item identity, album scope, category ID, position, album-wide track rank, personal score, and created/updated timestamps. Track personal scores are null. Ratings remain included even after collection membership is removed, or if metadata is unavailable.
- `ratingCategories`: names, display order, and score ranges needed to interpret category IDs. Track positions are scoped to album/category, and `rankWithinAlbum` spans that album's categories. Album/artist positions are scoped to category; they are not listening ranks.
- `music`: compact names, album context, and artist identities/names for saved or rated items whose metadata exists. No artwork download or full-catalog traversal occurs.
- `sources`: stored provider identity, source URL/license, and disc/track positions for those saved/rated items. These are existing provenance records, not new provider lookups.

This intentionally is **not an account-wide data-access archive**. It excludes email, login identity/provider subjects, credentials/tokens, friendships/other users' data, consent/audit history, old comparisons, listening history, and external identity-provider records. It does not re-import or restore a catalog. A complete account export and account deletion still need separate implementation.

## Consistency and bounds

The API reads all sections within a PostgreSQL repeatable-read transaction, so simultaneous profile, collection, and rating changes cannot produce a mixed snapshot. SQLite uses a serializable transaction for tests. The export service makes no writes, schedules no jobs, and uses no provider/storage API. Normal authentication may provision a new account before the controller, as it does for other catalog endpoints.

Immediate export is limited to 5,000 **combined saved entries plus rating rows**, at most 5,000 corresponding source records, and 8 MiB of serialized JSON. Saving and rating one item uses two rows of the combined allowance. Queries fetch at most one row beyond the applicable limit to detect overflow. Serialization uses a bounded buffer and finishes before an attachment is returned. An exceeded limit returns 413 without an attachment or silently truncated lists. Missing music metadata does not suppress a rating.

A linked 30-second cancellation deadline bounds server work; an export deadline returns 503 without a partial file. Client cancellation propagates to EF reads. The browser uses a 60-second request timeout, does not cache the download in React Query, and does not automatically retry even 500 responses. The button disables during preparation, provides manual retry after failure, distinguishes the oversized-export error, and releases the temporary blob URL after initiating the download. Transport interruption can still interrupt a browser transfer; this is not a resumable download protocol.

These bounds support the initial small deployment without an always-running export worker or stored export artifacts. They are not a full load-test result or a guarantee of monthly infrastructure spend. Larger archives will require a deliberate streaming/job design rather than lifting limits without measuring memory and database cost.

## Validation

All 105 API/importer/discovery tests passed with real PostgreSQL enabled and zero skips. Export coverage includes ownership, anonymous denial, mode gating, private collections beyond 100 rows, independent ratings, source identity, absence of credentials and other users' content, empty catalogs, exact 5,000-row success, row/byte-limit rejection, and missing metadata. A PostgreSQL interceptor test commits profile, collection, and rating changes during an export and verifies that the returned sections all reflect the original snapshot.

The Catalog production build passed. Fixture-backed Chrome checks verified no automatic export, one request per click, pending-button protection, no automatic 500 retries, 413 handling without a download, unexpected content-type rejection, the downloaded JSON/filename, preserved unsaved profile edits, and mobile layout. They use local-demo authentication, not deployed Auth0. Existing build warnings remain.
