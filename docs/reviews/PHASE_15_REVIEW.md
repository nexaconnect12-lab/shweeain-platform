# Phase 15 Review — Room Wanted and Roommate

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only). They ran on the uncommitted Phase 15 changes. The implementing session applied the fixes the same day.

**Summary**
- **Code review:** no critical or high findings; 4 medium, 11 low and some test gaps. It ran the Wanted unit tests (23 passed), but not the integration, app or repository checks.
- **Security review:** no critical or high findings; 4 medium and 7 low. It read code only and ran nothing.
- **Confirmed correct by both:**
  - ownership checks on every owner command;
  - the matching endpoint only for the caller's own live listing, with the same 404 for "not yours" and "not live";
  - no owner ID, name or contact value in answers;
  - moderators cannot decide their own ads;
  - review reasons kept on hidden ads (no state-cycling bypass);
  - the lifestyle seed has no protected attribute;
  - account closure hides ads and deletion removes them;
  - module boundaries;
  - matcher semantics against SEARCH_FILTER_SPECIFICATION.
- **Outcome:** every finding is fixed or tracked in KNOWN_ISSUES (K-114…K-120) and THREAT_MODEL (T-15, T-66…T-70). The fixes were not re-reviewed by the agents; tests cover them.

**Tests after the fixes:** see the Phase 15 checklist in IMPLEMENTATION_STATUS (deliverable 8).

## Medium

| ID | Finding | Outcome |
|---|---|---|
| SR-M1 | Wanted text accepted invisible and bidi characters, so a phone number split by zero-width spaces passed the content screen (T-25 regression) | **Fixed**: `WantedText` refuses control and format characters (ZWJ/ZWNJ allowed), like listing text. `WantedTextTests`, integration test with U+200B and U+202E (T-66) |
| SR-M2 | Bodies were bound by the default binder: unknown fields were silently dropped, and wrong types got a framework 400 | **Fixed**: strict reader (32 KB, `UnmappedMemberHandling.Disallow`, field-level 400 `wanted.validation_failed`) for post, edit and repost; integration test (unknown field, wrong type, invalid and empty JSON, oversized body) |
| SR-M3 / CR-M2 | T-15 claimed free-text moderation, but the screen only flagged contact details, links and unit numbers; "Chinese only, female preferred" went live | **Fixed (partly)**: `Wanted:ReviewTerms` (configurable, English by default, whole words) adds `protected_attribute_in_text` and sends the ad to a moderator, who decides; the app explains the reason. Myanmar terms wait for D-20 and C-12; T-15 now states the residual risk (K-116) |
| SR-M4 | Deleted and closed ads keep their text indefinitely; the own-ads list stops at 100 | **Tracked** K-118 (retention purge with K-107, Phase 23) |
| CR-M1 | Resubmitting a rejected ad bypassed the open-ads limit | **Fixed**: resubmit takes the owner lock and checks `MaxOpenAds`; integration test |
| CR-M3 | App: "show more" racing with a kind-filter change mixed pages of two filters | **Fixed**: a late page is dropped when the list changed meanwhile |
| CR-M4 | App: an empty first page with a cursor (requests whose listing went offline) showed "no requests" with no way on | **Fixed**: the empty state shows only when nothing more follows; widget test |

## Low

| ID | Finding | Outcome |
|---|---|---|
| SR-L1 | A post could slip in while account deletion closed the owner's ads | **Fixed**: closure takes the owner lock; posting checks the closing flag after the lock (T-70) |
| SR-L2 / CR-L10 | Edit, resume, resubmit and repost did not require a verified email address | **Fixed**: one check on all of them; integration test (resubmit) |
| SR-L3 | No rate limit on own-ads reads, moderation and the lifestyle list; repost had no body limit | **Fixed**: the read policy on all of them (per IP for the anonymous list); repost limited to 32 KB |
| SR-L4 | An existing tenant's ad can be linked to its poster through the listing | **Fixed (disclosed)**: the form says so; ADR-0015 and T-69 |
| SR-L5 | 60 reads a minute let an account copy about 1,200 ads a minute | **Fixed (partly)**: lowered to 30; residual risk T-67, K-119 |
| SR-L6 | Test gaps (other users, unknown fields, invisible characters, reject own ad, resubmit) | **Fixed**: integration tests added. Posting while closing was already covered. The 413 path accepts 400 or 413 |
| SR-L7 | The app's listing route did not check the ID, and `linkedListingId` reached a route unchecked | **Fixed**: UUID check on the route and in `WantedAd.fromJson`; widget test |
| CR-L1 | One query per linked listing when browsing | **Fixed**: one `ActiveIdsAsync` query |
| CR-L2 | `MatchStationRadiusMeters` could be set below the largest distance option; the station limit can truncate | **Fixed**: start-up validation; the limit is documented in ADR-0015 |
| CR-L3 | "Find rooms" is not exactly the request's search; groupSize 1 is not filtered | **Fixed (documented)**: comment corrected; the groupSize 1 exception recorded in ADR-0015 |
| CR-L4 | Configuration duplicated as constants (server price cap, app currency, date window, limits) | **Fixed (server price cap)**: uses `Budget.MaxAmount`. The app copies are tracked in K-120 |
| CR-L5 | Common server errors showed a generic failure | **Fixed**: 8 new messages (description, stations, lifestyle, group size, check fields) |
| CR-L6 | Group size stepper looked dead on the first tap | **Fixed**: choosing a group starts at 2 |
| CR-L7 | Retired lifestyle items showed raw keys | **Fixed**: the list includes retired items (`active: false`); the form offers only active ones; widget test |
| CR-L8 | The edit form filled its fields during build | **Fixed**: filled once by a listener outside build; widget test (edit with version) |
| CR-L9 | The browse station filter ignores line and "anywhere" requests | **Documented** in ADR-0015 and API_DESIGN (the app does not use it yet) |
| CR-L11 | Myanmar text can pass the app's length and fail on the server | **Tracked** K-120 (same pattern as the listing wizard) |

## Not covered

- The fixes were not re-reviewed by the agents.
- Neither review ran the full test suites; the implementing session did (see the status file).
- Not run: local-stack migration, signed-in device run and CI (K-08, K-100).
