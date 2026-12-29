# Phase 12 Review — Advertiser Onboarding

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), run on the uncommitted
Phase 12 changes · Fixes applied by the implementing session the same day.

Neither review found a critical issue. The code review found 1 high, 5 medium and 11 low findings; the security review
found 1 high, 4 medium and 9 low findings. Several overlap. Every high and medium finding is fixed, tracked in
KNOWN_ISSUES, or put to the owner as a decision.

## High

| ID | Finding | Outcome |
|---|---|---|
| CR-H1 / SR-M3 | App: signing out while a token refresh was running wrote the refreshed tokens back (memory and secure storage), so the app could silently sign the user in again on the next start, and a late refresh could overwrite the next user's tokens | **Fixed.** `AuthController` keeps a session counter, bumped on sign-in, sign-out and session end; a refresh or restore started under an older session drops its result. The advertiser state ignores answers that arrive after a sign-out. Tests: `signing out while a refresh is on its way…`, `a refresh of the previous user's session never replaces…` |
| SR-H1 / CR-M2 | Removing and re-adding a contact reset its cooldown and daily code count. With an SMS provider this would allow SMS pumping, bombing a victim's number and faster code guessing (not exploitable yet: no provider) | **Partly fixed, rest tracked.** Each advertiser now has a daily code count (`Advertiser:MaxSendsPerUserPerDay`, default 10) stored on `advertiser_profile`, so deleting a contact does not reset it. Codes go only to calling codes in `Advertiser:VerifiableCallingCodes` (default 65, 95). Tests: `Removing_and_adding_a_contact_again_does_not_reset_the_daily_limit`, `Codes_go_only_to_the_supported_countries`. Still open, and required before an SMS provider is chosen (D-09): a limit per destination number across all accounts, durable rate limits shared by all instances, and provider fraud controls (K-78) |

## Medium

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 | `publish-profile-blocks` did not republish advertiser data, so a rebuilt search database would show every advertiser as `unknown` without the badge | **Fixed.** The republisher also writes a `profile.advertiser_changed` snapshot for each advertiser. Test: `The_republisher_also_writes_the_advertiser_snapshot` |
| CR-M3 / SR-L2 | The code was sent while the profile row lock and the transaction were held: a slow provider would block the profile and hold a database connection, and a retried transaction could send twice | **Fixed.** The send is recorded and committed first, then sent outside the transaction. If the provider fails, the code is voided but the send still counts. Without a provider the request is refused before anything is recorded. Tests: `A_failed_send_voids_the_code_but_still_counts`, `Without_a_provider_nothing_is_recorded` |
| CR-M4 | Documentation not updated; K-76 and K-77 cited in code but missing | **Fixed** in this session (status, roadmap, known issues, threat model, events, API, database, RTM, changelog, handover) |
| CR-M5 | An `AuthException` (Keycloak unreachable) could escape `ApiClient`, which otherwise raises only `ApiException` | **Fixed.** Keycloak unreachable reads as `offline`, an ended session as `unauthorized`. Test added |
| SR-M1 | The "contact verified" badge comes from a Keycloak-verified e-mail. The realm requires e-mail verification, so in practice every advertiser gets the badge, and tenants never see that e-mail | **Owner decision.** This is the behaviour the owner chose for Phase 12 ("until SMS, only a Keycloak-verified e-mail earns the badge"). The review advises showing the badge only for a verified contact that tenants can see. Tracked as K-79. **Changed 2026-12-29** as the review advised |
| SR-M2 / CR-L4 | An agent can switch to "owner" after publishing; live listings then show "owner" without a CEA number | **Tracked (K-80)** for the publishing phase: store type and CEA number on the listing at submit, and re-review on change. No publish endpoint exists yet |
| SR-M4 | The code-request rate limit is in memory, per instance, in a fixed window | **Tracked** with K-78 |

## Low (fixed)

- **CR-L1:** a doc comment and `@immutable` belonged to `ListingDetail` but ended up on `ListingAdvertiser`. Moved back.
- **CR-L3:** the search indexer could create an advertiser row for a deleted account. It now skips the placeholder row when the user has a deletion tombstone.
- **CR-L5:** a CEA number sent for a non-agent was silently dropped. It is now refused with `profile.cea_number_not_applicable`.
- **CR-L9:** the runtime roles could TRUNCATE the new tables, because they inherited default privileges. Fixed with migrations `AdvertiserSendLimits` (profile) and `SearchTruncatePrivileges` (search); the second also covers the Phase 11 tables.
- **SR-L3:** the bearer token is attached only when the resolved URL has the API's scheme, host, port and path. Test added.
- **SR-L5:** the app no longer requests the `profile` scope.
- **SR-L6:** accepting the same declaration version again adds no row and keeps the first acceptance time. Test added.

## Low (tracked or accepted)

- **SR-L1:** the code hash has no secret key (pepper). Tracked in K-78, to fix before a provider is chosen.
- **SR-L4 / K-81:** the app does not revoke the refresh token on the server (RFC 7009) when the browser logout is skipped.
- **SR-L7 / CR-L7:** `GET /me/advertiser` locks the profile row and can write (e-mail verified, outbox event). Accepted for now: one row per user, behind authentication.
- **SR-L8:** anyone can declare a real agent's CEA number. This is K-76 (register check), plus duplicate detection later.
- **SR-L9:** the sign-in redirect uses a custom URI scheme. PKCE S256 is enforced. Move to App Links with T-16.
- **CR-L2:** the e-mail badge is never cleared. Part of K-79.
- **CR-L6:** `GetStandingAsync` has no production caller until the publish endpoint exists.
- **CR-L8:** a sign-in during restore. Covered by the session counter.
- **CR-L10:** declarations take effect at 00:00 UTC (08:00 in Singapore). Documented in API_DESIGN §9.
- **CR-L11:** `advertiser_required` returns 404 on commands. Documented.

## Checked and found correct (both reviews)

- **Contacts and codes:**
  - contact IDs are scoped to the token's user, and an unknown ID gets 404;
  - wrong code attempts are committed before the error;
  - codes come from `RandomNumberGenerator` and are compared with `FixedTimeEquals`;
  - a code never appears in a response;
  - the development code sender needs both the Development environment and the flag.
- **What leaves the module:** events, the search replica and the public listing carry only type, CEA number and the badge, never contact values.
- **Search consistency:** lock order without deadlocks, version handling per replica, and deletion versus advertiser events.
- **Code structure:** module boundaries hold (ADR-0011), EF mapping and check constraints are consistent, JSON readers are strict, and the outbox binding is correct.

## Evidence after fixes

- **.NET:** 559/559 tests (Profile 84, Core integration 135), build 0 warnings.
- **Flutter:** 192/192 tests; analyze and format clean.
- **Emulator:** run on 2026-12-20; see IMPLEMENTATION_STATUS, Phase 12, row 12.
