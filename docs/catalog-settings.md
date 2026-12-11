# Catalog settings and profile editing

In Catalog mode, `/settings` now shows a profile editor, read-only account details, a [private music download](catalog-export.md), sharing information, listening-history availability, [account deletion](catalog-account-deletion.md), and logout with confirmation. It does not render the Legacy developer upload forms, unsupported import actions, placeholder policy/contact dialogs, or the nonfunctional delete-account button. Legacy mode retains its existing settings screen; its unfinished controls are not repaired by this change.

The editor starts from the authoritative `/users/me` account context. Display name and optional bio are sent together to the existing owner-only `PATCH /users/{id}/profile` route. The account ID comes from that context. A successful response updates the shared account cache, so the owner showcase immediately reflects the new text without another bootstrap request. Save errors retain the draft and allow retry. Discard restores the last saved account values. Fields and repeat submission are disabled while saving. Logout confirmation warns when there are unsaved edits; cancelling it preserves the draft. A failed logout remains retryable.

Catalog API validation applies to both the profile route and `PATCH /users/{id}/nickname`:

- Display names are trimmed and must contain 1–20 characters after trimming, with no control characters. The limit matches the database column. The nickname-only route preserves the existing bio.
- Bios normalize CRLF/CR to LF, trim leading/trailing whitespace, and allow up to 500 characters. Line breaks are allowed; other control characters are rejected. Empty/whitespace-only or null bios clear the field.
- Bounds use .NET/JavaScript UTF-16 string length. Validation happens before changing either field or saving. Invalid input returns 400; another account cannot edit the owner. Extra account identity, email, setup, or token fields are not writable through this request.
- The existing profile contract is unchanged: omitted/null nickname preserves the current name; omitted/null bio clears it. The web always sends both fields explicitly. This route is not a general JSON Merge Patch endpoint.
- Legacy validation behavior is unchanged. No database migration or provider request is added.

Sharing text describes the implemented catalog behavior: members can find identity/profile text in authenticated people search; accepted friends can view showcases and ratings; other saved collection entries remain private. Listening-history import and prestige tracking are presented as unavailable in the Catalog web experience, without an active upload or connection action.

## Validation and remaining launch work

All 98 API/importer/discovery tests pass with PostgreSQL enabled, including seven profile-edit cases covering normalization, maximum lengths, invalid-input rollback, ownership, identity preservation, and bio clearing. The Catalog production build passes. Fixture-backed Chrome checks cover initial values, limits, failed save/retry, shared account-cache updates, discard, bio clearing, logout cancellation, mobile layout, absence of legacy settings calls, and Legacy routing compatibility. Browser checks use local-demo authentication, not production Auth0. Existing nullable/async and web bundle-size warnings remain.

This is not a complete account lifecycle or a reviewed privacy policy. The music snapshot is narrower than an account-wide archive. Account deletion now removes active application data and retains a sign-in revocation reference. A complete account export is still missing. Settle identity-provider retention/deletion behavior, publish accurate launch privacy/terms/contact information, and verify production login/logout before opening registration to users. Removing placeholder controls does not complete those requirements. Catalog detail social comparisons, public discovery, deployment, and retirement of live collectors remain separate work.
