# Phase 01 Design Review

Date: 2026-12-16 · Reviewer: Claude (self-review of its own drafts; the project Code Reviewer agent does not exist until Phase 02) · Scope: the 12 Phase 01 documents (commit `c2f70f3`).

Verdict (at review): **Not ready to approve as is.** The structure is sound, but 7 defects would cause wrong results or wrong data if implemented as written. All have a proposed fix; none changes an accepted ADR.

**Resolution, 2026-12-16:** the owner asked for all fixes to be applied, including Q-6 = OR. All 17 findings (R-01…R-17) are **fixed in the documents**. One fix was refined while applying it: R-01's guarantee is now stated as "no skips or repeats when the data is unchanged; when a listing changes between pages it may move, and clients de-duplicate by `listingId`", because a score that drops after an edit can still cross the cursor. R-08 added a `score_generation` counter so a page sequence never mixes two hourly score refreshes. The documents are still drafts awaiting owner approval.

Severity: **High** = wrong results, broken invariant or data model gap · **Medium** = likely problem or unclear product rule · **Low** = tidy-up.

## High

| ID | Document | Defect | Proposed fix |
|---|---|---|---|
| R-01 | SEARCH_FILTER_SPEC §6, SEARCH_RANKING §2 | **Duplicates across pages under best match.** Freshness is computed from `now()`, so every score drops between page requests. The keyset cursor stores the score from page 1; on page 2 a page-1 listing whose score has decayed below the cursor value is returned again. This breaks G-8 and NFR-PERF-06 (zero duplicates). | Put a fixed reference time `asOf` in the cursor and compute freshness against it for all pages of one query. State the remaining case precisely: a listing edited between pages may be skipped, never repeated; add a client-side de-duplication by `listingId` as a second guard. |
| R-02 | SEARCH_RANKING §3 | **Advertiser diversity cap conflicts with keyset pagination.** Moving a listing "down" breaks the sort order the cursor relies on, so moved listings are skipped or repeated. | Drop the cap from v1 (keep Q-5 for later) or apply it only within page 1 as a re-ordering of the first page's own items. Recommend dropping it. |
| R-03 | DOMAIN_MODEL §1, DATABASE_DESIGN §3 | **Price has no period.** `Price = money + basis` does not say per month, per week or per day. "First period's rent" in the move-in total is undefined. | Add `price_period` (`monthly` only in the MVP, enforced) so the data and API are explicit and ready for other countries. |
| R-04 | SEARCH_FILTER_SPEC §3.2 | **"Max deposit" excludes most real ads.** Singapore deposits are usually stated in months ("1 month"). A listing with months but no amount never matches `maxDeposit`. | Indexer derives `deposit_amount = months × monthly price` when the price is monthly and the amount is missing, with `deposit_amount_derived = true` shown on the card. |
| R-05 | DOMAIN_MODEL INV-06 | **Occupancy cap checked at the wrong level.** HDB/URA caps apply to the whole flat, but INV-06 checks one offer at a time. Three bed-space offers of 3 each in one flat pass individually and break the cap together. | Check the cap in a domain service at publish time: sum of `max_occupancy` across the property's live offers plus declared other occupants (incl. the owner household when `owner_staying`). If it exceeds the rule, publishing is blocked. |
| R-06 | SEARCH_FILTER_SPEC G-9, §3.8; DOMAIN_EVENTS §4 | **Search has no data for "blocked advertisers" or "hide viewed".** Search must not call other modules at query time, but no event carries user blocks and nothing stores viewed listings. | Add `profile.user_blocked` / `profile.user_unblocked` events and a `search.user_block` table; store recently viewed in `search.user_viewed` (written by the detail endpoint, capped, TTL 90 days). Include the caller in the count cache key when they have blocks. |
| R-07 | SEARCH_ENGINE_DESIGN §11, DOMAIN_EVENTS §3 | **Two implementations of the filter rules.** The alert worker "runs the stored filter against the single listing" in parallel with the indexer, implying a second, in-memory copy of the filter semantics that can drift from the SQL version. It can also run before the listing is indexed. | Alert matcher consumes a new `search.listing_indexed` event and runs the same SQL predicate builder against `room_listing_index WHERE listing_id = :id`. One implementation, tested once. Still within the 60 s target. |

## Medium

| ID | Document | Issue | Proposed fix |
|---|---|---|---|
| R-08 | SEARCH_RANKING §4, PERFORMANCE_PLAN | Best-match score is computed per row at query time and cannot use an index. A broad query (no location, ~100k matches) must score and sort every row per page, a real risk to the 300 ms target. | Precompute a `base_score` (freshness bucket, completeness, trust) in the indexer, refreshed hourly; only proximity is added at query time. Benchmark both in Phase 09. |
| R-09 | SEARCH_FILTER_SPEC §3.1 | Stations **and** areas combine with AND. Users who pick "near Bishan MRT" and "Toa Payoh" probably mean OR. | Owner decision (new Q-6). Proposal: OR across all location inputs; AND with all other filters. |
| R-10 | SEARCH_FILTER_SPEC §5 | Price filter without a basis is rejected, but price **sort** without a basis "groups by basis" — inconsistent, and grouping complicates keyset paging. | Price sorts require `price.basis` (400 otherwise); the UI pre-selects the basis most common in the current results. |
| R-11 | DOMAIN_MODEL INV-07 | HDB **whole-flat** rentals also have a minimum lease (and other eligibility rules); INV-07 covers room rental only. | Generalise: minimum lease comes from rule data for every HDB arrangement; legal review via C-01. |
| R-12 | DATABASE_DESIGN §3 | `offer_key` (enforces one live ad per offer) is never defined, and two bed-space ads in the same room would collide. | Define `offer_key = hash(property_id, sorted room_ids, arrangement)`; one bed-space listing per room carries all its spaces in `available_spaces`. |
| R-13 | API_DESIGN §4 | A shared link to a rented or removed ad returns 404. Users and search engines get no explanation. | Return `410 Gone` with a small public body ("no longer available") and links to similar searches; still no details of the ad. |

## Low

| ID | Issue | Fix |
|---|---|---|
| R-14 | State machine has no draft deletion, no `Paused → Archived`, no exit from `Rejected` other than edit | Add `Draft → [*]` (delete), `Paused → Archived`, `Rejected → Archived` |
| R-15 | DATABASE_DESIGN names PostgreSQL 17; 18 is the current major | Pin the current supported major with a PostGIS image in Phase 03 |
| R-16 | `offer_key` added by `ALTER TABLE` after the `CREATE` in the sketch | Fold into the table definition |
| R-17 | Filter request uses numbers for prices; responses use strings (`API_DESIGN` §3) | Accept both in requests; document |

## Checked and found consistent

Unknown-value handling (G-5) across filters, schema defaults and API · visibility events, version guard and deletion model · outbox, inbox and retry design matches ADR-0005 · regulatory rules as data (ADR-0008) · no cross-schema joins · Keycloak clients and MFA match ADR-0004 · no NRIC (C-07) · no payments (C-11) · no performance claim made without evidence.

## Not covered by this review

Legal correctness of the Singapore rules (needs counsel, D-19) · Myanmar copy (D-20) · the 25 mandatory search scenarios (master instructions not in the repository, D-01).
