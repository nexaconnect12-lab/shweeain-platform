# Phase 16 Review — Saved Rooms and Search Alerts

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only, code reading only; they ran no tests). They reviewed the uncommitted Phase 16 changes; both stopped once on the usage limit and were resumed. The implementing session applied the fixes the same day.

**Summary**
- **Code review:** no critical findings; 2 high, 5 medium, 5 low and some test gaps.
- **Security review:** no critical or high findings; 4 medium and 9 low.
- **Confirmed correct by both:**
  - every saved-room, saved-search, inbox, preference and device query is scoped to the token subject;
  - the viewer ID cannot be spoofed in filters;
  - wanted-matches returns request IDs only, for the caller's own live listing;
  - the matcher writes the delivery row and the outbox row in one transaction;
  - account deletion clears Search's alert data and Core's inbox, preferences and devices;
  - all raw SQL is parameterised;
  - the FCM key comes from a configured file, with the token endpoint pinned;
  - module boundaries and configuration rules are kept.
- **Outcome:** every finding is fixed or tracked in KNOWN_ISSUES (K-121, K-122, K-125…K-129) and THREAT_MODEL (T-71…T-78). The fixes were not re-reviewed by the agents; new tests cover them.

## High

| ID | Finding | Outcome |
|---|---|---|
| CR-H1 / SR-L5 | Pushes were sent inside a database transaction that EF's retry strategy could re-run, so a commit error re-sent them; row locks were held during HTTP calls | **Fixed**: claim (short transaction, `push_claimed_at`), send with no transaction, settle (second transaction). A stale claim is failed after `PushClaimLeaseSeconds`, never re-sent. Migration `NotificationPushClaims`; integration test with a claim left by a stopped dispatcher |
| CR-H2 | The daily cap counted distinct `pushed_at` values, so every pass counted once and about 55 pushes a day got through | **Fixed**: each push has a `push_id` (a digest shares one); the cap counts push IDs. The integration test now runs a second pass on the same day |

## Medium

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 | An edited or reposted request that stayed active never alerted advertisers again | **Fixed**: Search queues the request when its filter or publication time changes; `wanted_alert` still allows one alert per advertiser. Integration test (edit queues it, one alert) |
| CR-M2 / SR-M1 | Alerts arriving after an account deletion was complete created inbox items again (only pending deletion was checked) | **Fixed**: the member check also reads the deleted-account record; integration test (T-76) |
| CR-M3 / SR-L1 | The app kept the previous account's saved searches after a sign-out and sign-in | **Fixed**: saved searches, saved rooms, inbox and preferences rebuild on every sign-in change; app test |
| CR-M4 / SR-L4 | Any FCM 404 deleted the device, so a wrong project ID would wipe every device | **Fixed**: only FCM's `UNREGISTERED`, or `INVALID_ARGUMENT` about the registration token, removes a device; unit tests over FCM error bodies |
| CR-M5 | Room-request alerts limited listings before taking one per advertiser, so advertisers beyond the 500 newest listings were missed | **Fixed**: one row per advertiser (`DISTINCT ON`) before the limit, which now counts advertisers |
| SR-M2 | Wanted-matches scanned every active request with no bound, under the general read limit | **Fixed**: at most `Alerts:WantedMatchMaxScan` (2000) requests a call, its own per-user limit `WantedMatchesPerMinute` (10). Tracked with the benchmark in K-121 (T-75) |
| SR-M3 | A push token registered by another account moves to it without proof | **Partly**: tokens must match the FCM alphabet and 20–512 characters. Install-ID proof is tracked in K-126 (T-71) |
| SR-M4 | Push not safe to switch on: no unregister on sign-out; the lock screen showed the saved search's own name | **Fixed (name)**: pushes carry a generic title and the public listing title only. Unregister on sign-out is a condition for switching push on (K-122, T-72) |

## Low

| ID | Finding | Outcome |
|---|---|---|
| CR-L1 | A candidate changed while the matcher holds it can be dropped | Tracked K-129 (harmless while deliveries are deduplicated forever) |
| CR-L2 | Deleting a saved search left its unsent alerts in the outbox | **Fixed**: deleted with the search |
| CR-L3 / SR info | Saved rooms ignore the viewer's blocks | Tracked K-129 |
| CR-L4 | Two simultaneous registrations of one new token can answer 500 | Tracked K-129 |
| CR-L5 | The FCM client was one long-lived `HttpClient` | **Fixed**: pooled connections recycled every 5 minutes |
| SR-L2 | Published outbox rows keep personal data; `wanted.outbox` is never purged | Tracked K-127 (with K-107) |
| SR-L3 | Saved-search alerts ignored blocks made by the advertiser | **Fixed**: alerts honour blocks both ways; integration test (T-74) |
| SR-L6 | A token near 4096 characters broke the unique index (500) | **Fixed**: FCM alphabet, 20–512 characters |
| SR-L7 | Devices never expire | Tracked K-126 |
| SR-L8 | A non-integer event version was retried instead of ignored; the broker has no per-service users | **Fixed** (`TryGetInt32`); broker users tracked K-128 (T-73) |
| SR-L9 | Search.Api shares the indexer's database role | Tracked K-128 |
| SR info | Inbox items keep the listing title after the listing is removed | Tracked K-125 |
| SR gap | No Phase 16 threats in the threat model | **Fixed**: T-71…T-78 |

**Tests after the fixes:** see the Phase 16 checklist in IMPLEMENTATION_STATUS (deliverable 8).
