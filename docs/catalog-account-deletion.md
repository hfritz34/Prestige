# Catalog account deletion

`DELETE /api/catalog/account` removes the authenticated caller's application account. It accepts no target account ID and requires the header `X-Prestige-Confirmation: delete-my-account`. A successful committed deletion returns 204 with `Cache-Control: private, no-store`. Anonymous requests return 401; missing confirmation returns 400. Legacy and local-demo modes return 409. No Auth0 management, Spotify, Azure, or background job request is made.

## Transaction and sign-in revocation

Deletion locks the caller's PostgreSQL account row using the same transaction helper as collection/rating writes, removes every incoming/outgoing friendship (including pending/declined rows), then deletes the user. Foreign keys cascade through collections, ratings, comparisons, legacy user/music listening associations, import history, consent settings, and consent events. Shared artists, albums, tracks, images, source provenance, rating categories, and other accounts survive. A failed statement rolls back the entire deletion.

Every linked `UserIdentity` remains, with its `UserId` set to null by the database. The retained issuer/full subject is a permanent sign-in revocation reference. It is personal account metadata, not anonymous data. It contains no profile, account ID, email, music, or provider credentials. This is deliberate: deleting the mapping would allow an existing bearer token to silently create a new account. The unique identity key also blocks a first-login insert racing with deletion; its failed transaction cannot leave an extra user or consent history. Bootstrap distinguishes a missing identity from a revoked one and never provisions the latter.

After deletion, requests using any linked login receive **410** with `{ "code": "account_deleted", "message": "This Prestige account has been deleted." }` before controller execution. This includes repeated DELETE requests, so a client can recognize a committed deletion even if it lost the original response. The signal comes only from a server-created claims identity. There is currently no self-service reactivation or reuse of that login. A request authenticated before deletion may finish an existing read; already downloaded files cannot be recalled. Owned writes cannot recreate the user, consent, import, collection, or rating rows after deletion.

## Migration and operational limits

Apply the PostgreSQL `CatalogAccountDeletion` migration before deploying the feature. It makes the identity user link nullable with `ON DELETE SET NULL` and adds cascading owner foreign keys to consent and import history. Existing orphan consent/import rows cause migration failure; inspect and resolve them explicitly rather than silently dropping historical data. The initial launch assumes no production data to preserve. SQL Server's legacy model/migration chain is unchanged.

Do not delete the retained revoked identities or restore an older database into service without replaying subsequent deletions/revocations. The down migration refuses to remove the schema while revoked identities exist. A backup-restore deletion replay process and backup expiration policy remain launch requirements; this endpoint does not erase existing backups or operational logs.

This deletes the Prestige application account in the active relational database. It does **not** delete the external Auth0 identity, Spotify account/data, older Azure/Cosmos/blob data, or provider logs. Identity-provider erasure/retention, deployment-specific backup retention, accurate privacy/terms/contact information, and production login/logout verification remain separate launch work. The retained login reference and inability to reuse that login must stay explicit in the product confirmation.

## Validation

SQLite HTTP coverage checks ownership, confirmation, authentication, disabled deployment modes, all linked-login revocations, full-subject/issuer separation, and preservation of other users/shared music. Real PostgreSQL coverage exercises the migration and every owned-data cascade, late consent/import insert rejection, a waiting collection write, transactional rollback after friendship removal, and a first-login insert that races with completed deletion. The wider regression suite also runs against PostgreSQL with no skipped database cases.
