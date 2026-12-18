# Phase 11 Review — Authentication and User Profiles

Date: 2026-12-18 · Reviewers: Code Reviewer and Security Reviewer agents (read-only) · Scope: the uncommitted
Phase 11 changes (JWT validation in BuildingBlocks, Profile module, profile API, account deletion with the Keycloak
admin client, Listing account-closure commands, Search block replica and viewer filter, realm export, Compose and
environment checks, tests).

Before the reviews: build 0 warnings, 481/481 tests. After fixes: build 0 warnings (`-p:CI=true`), **496/496 tests**
(128 integration against PostGIS, RabbitMQ and a real Keycloak 26.7 container), repository checks pass.

No critical findings. Code review: 1 high, 4 medium, 6 low. Security review: 3 medium, 7 low (several overlap).
Found while writing the tests, before the reviews: Keycloak sends its login cookies `Secure` (the test now keeps
cookies like a browser on localhost); the realm uses the e-mail address as username; the service account got no
admin role in its token because the client has `fullScopeAllowed` off (fixed with a client scope mapping, proven by
the real-Keycloak test); EF Core's `FromSql` ignores complex-property column names (row lock taken by its own statement).

## Fixed in Phase 11

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Code H1 | High | A failing listing pause during a deletion request gave 500 after the schedule was committed, and the remaining listings stayed public for the grace period | Every listing is tried; a failure leaves `deletion_listings_hidden_at` null and the response says `listingsHidden: false`; the worker retries the hiding each run | `A_failed_listing_hide_is_reported_and_retried_by_the_worker`; `listingsHidden` asserted in `ProfileApiTests` |
| 2 | Code M1, Security L3 | Medium | Runtime role could rewrite `profile.__ef_migrations_history` and delete `deleted_account` rows (a still-valid token could then recreate a deleted profile) | Migration revokes them, as `InitialListing` does | `The_core_role_cannot_remove_deleted_account_records_or_rewrite_migration_history` |
| 3 | Code M2 | Medium | Worker never ended sessions; listings created between closing and the identity delete would stay | Order: begin → sign out everywhere → close listings → delete identity → close again → purge | `ProfileServiceTests` (order), `ProfileApiTests` |
| 4 | Code M3 | Medium | Search's block replica could not be rebuilt | `Core.Tools publish-profile-blocks` (`ProfileBlockRepublisher`, new version per profile) | `Republishing_writes_every_block_list_with_a_newer_version` |
| 5 | Code M4 | Medium | Accounts that always fail filled every batch and starved newer due accounts | `deletion_attempts` / `deletion_retry_at`: backoff from `DeletionCheckSeconds`, doubling, at most 24 h; due query skips waiting accounts | `Retry_delays_double_up_to_a_day`, `A_recorded_failure_postpones_the_next_run…`, `A_failed_identity_deletion_keeps_the_profile_and_is_retried` |
| 6 | Security M1 | Medium | Service account also had `view-users` (reads every user's e-mail and name) | Removed; `manage-users` alone deletes users and ends sessions | `KeycloakTests` (pass with the reduced role). Residual `manage-users` breadth: T-38, K-54 |
| 7 | Security M2 | Medium | No rate limits on profile endpoints (Keycloak calls, outbox fan-out, listing walks) | Per-user fixed windows from `ProfileRateLimits` (writes per minute, account actions per hour), 429 | `Account_actions_are_rate_limited_per_user` |
| 8 | Security M3, Code L5 | Medium | PATCH body buffered fully before the size check (chunked bodies); `POST /blocks` used lenient binding | Chunked bounded reader for both; `/blocks` accepts only `listingId` | Chunked 20 KB body test; unknown-field test |
| 9 | Security L1, Code L3 | Low | Block lookup accepted listings that were never public (review, rejected) | Only listings with `PublishedAt` and not in review or rejected | Draft listing → 404 in `ProfileApiTests`. Accepted residual: advertiser linkage via the existing block (T-35) |
| 10 | Security L6 | Low | Plain-http signing-key metadata or admin calls possible by configuration in production | Startup validation: `Auth:RequireHttpsMetadata` and `KeycloakAdmin:RequireHttps` may be false only in Development | `Plain_http_metadata_is_refused_outside_Development` |
| 11 | Security L7 | Low | Algorithms not pinned | `ValidAlgorithms = RS256` | `AuthenticationTests`, `KeycloakTests` |
| 12 | Code L1 | Low | Keycloak failure on "sign out everywhere" gave 500 | 502 `profile.identity_provider_unavailable` | `Signing_out_everywhere_is_passed_to_the_identity_provider` |
| 13 | Code L4 | Low | Misplaced doc comment in Listing `Contracts.cs` | Moved | — |
| 14 | Code test gaps | — | `expired` missing from closure tests; deletion test depended on batch size; no end-to-end `account_deleted` test | Added `expired`; test factory batch size 500; pipeline test now deletes the account and checks the Search tombstone through RabbitMQ | `AccountClosureTests`, `Blocks_and_the_account_deletion_reach_the_search_replica_through_RabbitMQ` |

## Tracked, not fixed

| Finding | Where |
|---|---|
| `manage-users` broader than needed; secret handling before production (Security M1 residual) | T-38, K-54 |
| Other users' blocks of a deleted account and the tombstones are kept (Security L2, Code L6) | K-51, K-52 |
| No audit log and no recent-sign-in check for deletion and sign-out (Security L4) | K-55 |
| A listing in review can be approved during the grace period; listing writes do not check account status (Security L5, Code M2 part) | K-53, K-56 |
| Realm placeholder without default (Security L7) | K-57 |
| Search refuses every unvalidated token, also during a Keycloak outage (Code L2) | K-58 |
| No test of two workers deleting the same account at once | Row lock and `deleted_account` primary key make the second run fail and retry; not covered by a test |
