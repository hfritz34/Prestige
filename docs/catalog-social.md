# Catalog friends and shared taste

Catalog social endpoints use the server-resolved account. No caller-supplied owner ID, Spotify credential, listening row, or background job is required.

## Friendship lifecycle

All routes require authentication and a migrated Catalog deployment. Legacy/demo deployments return 409 for these routes. The old `/api/Friendships/**` routes return 409 in Catalog mode so direct-add and caller-supplied owner IDs cannot bypass consent. Native clients must migrate before using Catalog social features.

| Method | Route | Behavior |
| --- | --- | --- |
| GET | `/api/catalog/friends?skip=0&take=50` | Accepted friends, ordered by request date then IDs. |
| GET | `/api/catalog/friends/requests?direction=incoming&skip=0&take=50` | Incoming pending requests; `outgoing` is also supported. |
| POST | `/api/catalog/friends/requests/{otherId}` | Send a request; the body does not set the acting account. |
| POST | `/api/catalog/friends/requests/{otherId}/accept` | Only the recipient can accept an incoming request. |
| POST | `/api/catalog/friends/requests/{otherId}/decline` | Only the recipient can decline an incoming request. |
| DELETE | `/api/catalog/friends/requests/{otherId}` | Cancel your pending outgoing request. |
| DELETE | `/api/catalog/friends/{otherId}` | Remove both sides of an accepted friendship. |

Lists accept `skip >= 0`, `take` 1–100. Responses describe the **other person**, including acceptance/decline: `id`, `name`, `nickname`, `profilePicUrl`, `bio`, string `status`, `requestDate`, and nullable `acceptedDate`. No tokens, email, import data, or listening history are serialized. Deletes return 204.

Self-requests and invalid pagination/direction return 400. Unknown accounts or missing incoming requests return 404. Repeated sends, acceptances, declines, cancellations, and removals are safe while the relevant state is unchanged. A declined request can be sent again. Crossed pending requests return 400 with an instruction to accept/decline the existing incoming request; they never auto-accept. No profile name has special behavior.

Accepted relationships retain the existing two-row representation, committed atomically. PostgreSQL mutations lock both account rows in ordinal ID order to serialize actions from either direction and avoid opposite-order deadlocks. No migration is needed. Concurrent sends, acceptances, removals, and crossed requests are covered against PostgreSQL; consent, isolation, validation, pagination, and legacy bypass rejection are exercised through HTTP integration tests.

This is the foundation for friends-only catalog sharing. Public profile visibility, blocking/reporting, notification delivery, and request abuse limits remain separate launch decisions/work; the legacy social endpoints are not a compatibility fallback in Catalog mode.

## Friends-only music views

`GET /api/catalog/friends/{otherId}` returns the accepted friend's public profile summary. `/showcase` returns only collection entries marked favorite or pinned, with stored music metadata. `/ratings/{itemType}` returns authoritative ratings and metadata independently of collection membership, using the same shape as `/api/catalog/ratings/{itemType}`. Both music lists accept `skip` and `take` (maximum 100).

Every read checks the current viewer's accepted friendship first. Unknown people, strangers, pending/declined requests, and removed friends receive 404; anonymous callers receive 401. There is no anonymous/public sharing in this slice. Removal revokes subsequent server reads immediately; a response already displayed in another browser is not remotely erased. No provider request or listening history is involved.

Track opinions retain album context and `rankWithinAlbum`, with null personal scores. Album/artist ratings retain derived scores and category positions. Sharing does not change, copy, or create the viewer's ratings or collection. Private account `/api/catalog/ratings` and `/api/collection` ownership remain unchanged.

## Web integration

Catalog `/friends` loads accepted, incoming, and outgoing lists with pagination and shows explicit send/accept/decline/cancel/remove actions. Incoming IDs identify the sender; search omits the current account. Failed reads are not treated as empty relationships, and failed writes keep the current row available for retry. The page explains that accepting friendship shares ratings, favorites, and pins.

Catalog `/friends/:friendId` shows the accepted friend's showcase and track/album/artist ratings. Track cards include their album and album rank, never a fabricated song score or listening total. Profile and music reads have loading, empty, retry, and unavailable states. No playback polling, Spotify lookup, legacy friends request, or rating/collection write occurs while viewing a friend. Removed friendships clear the local friend's cached music. The existing Legacy/demo pages remain selected outside Catalog mode.

Validation on November 4, 2026: all 44 API tests passed with PostgreSQL 15 enabled, zero skips; Catalog production web build passed. Chrome checks with fixture responses covered the social action lifecycle, failed reads/writes and recovery, disabled sends when relationship status is unknown, all music types, 101-rating pagination, revoked access, and absence of legacy/provider requests or browser exceptions. Live Auth0, hosted API, and deployed browser verification remain launch work.

Owner-profile and shared ranking rendering now follow [the catalog profile contract](catalog-profile.md). Friend track ratings are grouped by release identity and album rank, using the same read-only rendering as the owner.

## Shared album rankings

Catalog web links use `/albums/{albumId}?compareWith={accountId}`. Copy my ranking link always identifies the signed-in listener, even while comparing with someone else. The URL carries two internal IDs. It grants no permission and contains no scores or credentials. It opens the latest saved rankings. A signed-out visitor can sign in and return to the album through the Auth0 callback and, when needed, first-time setup. A shared link does not create a friendship. The app host must serve the application entry point for direct requests to these paths.

`GET /api/catalog/albums/{albumId}/rankings` returns stored album metadata, track credits and source positions, the viewer's album score and rated track positions. Supply `compareWith` to add an accepted friend's display name, album score and track placements. The viewer's own ID opens the solo view. Missing albums and inaccessible comparisons return 404. Anonymous requests return 401. Legacy and local demo return 409. The API checks the friendship again in the ratings query. Responses are private and marked no-store. Navigating away discards the browser comparison query. A page that is already open can show previously received data until the next read.

The API uses the importer limit of 500 tracks per album and returns an error for larger releases. Stored disc and track numbers determine release order, with name and ID as the fallback. The web can sort by either listener's album rank, placing unrated tracks last. Only rated tracks count toward personal rank. Album scores use the existing ten-point scale. No track score, private collection flag, playback history, or email is included. A removed collection entry can still have a rating. Reading an album does not add it to a collection.

`GET /api/catalog/artists/{artistId}/albums?skip=0&take=20` pages stored releases credited to that artist by name and ID, including unrated albums. It includes the viewer's album score and track progress. Page size is 1–50. Artist and song pages use the existing navigation state and return to home if that state is missing. Only albums have shareable detail URLs. Artist pages link into album rankings, and track pages show the listener's placement among rated tracks.

Catalog restricts the older Prestige, profile and recent-library routes with owner IDs to the signed-in account. Legacy Spotify, progress, recent playback, playback batch ingestion and track activity creation are disabled in Catalog. This includes the anonymous ingestion and recent-likes actions. The change does not stop any independently deployed collector.

The API tests cover the ownership and provider guards, pending and removed relationships, link forwarding, separate source and personal order, privacy, pagination and viewer isolation. Fixture-backed Chrome checks cover mobile ranking and sharing, manual clipboard fallback, revoked links, detail navigation, artist pagination, failed requests, rating refresh, and a simulated sign-in callback for existing and new accounts. Hosted Auth0 and deployment routing still need live verification.
