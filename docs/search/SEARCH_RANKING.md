# Search Ranking (Best Match v1)

Status: **Approved by owner 2026-12-16 (Phase 01).** Implementation: Phase 09. All weights and constants are configuration (`reference.feature_flag` / search settings), not code.

## 1. Principles

1. **Filters decide eligibility; ranking only orders.** A listing that fails a hard filter is never shown, however good its score.
2. **Deterministic and explainable.** Same inputs → same order. Each result can return `matchReasons[]` (e.g. "420 m from Bishan", "confirmed 2 days ago").
3. **No pay-to-rank in v1.** Sponsored placement (future, BR-17) is shown in separate, labelled slots and never changes the best-match order.
4. **Fresh beats old.** A recently confirmed listing outranks a stale one with similar fit.

## 2. Score

`score = w_fresh·F + w_prox·P + w_comp·C + w_trust·T + w_pref·S` , each component in [0, 1].

| Component | Definition | Default weight |
|---|---|---|
| **F** Freshness | `exp(−ln2 · ageDays / halfLife)`, age = `asOf − max(availability_confirmed_at, reposted_at, published_at)`; `halfLife` 7 days. `asOf` is fixed per query and carried in the cursor (`SEARCH_FILTER_SPECIFICATION.md` §6) | 0.35 |
| **P** Proximity | With stations/point: `1 − distance / maxDistance`. Without: 0.5 for all (neutral) | 0.25 |
| **C** Completeness | `completeness_score` from the indexer: share of optional structured fields that are known (not `unknown`), photo count (capped at 5), both languages present | 0.20 |
| **T** Trust | contact verified (a confirmed contact this ad offers, K-79) 0.5 + identity verified 0.5 | 0.10 |
| **S** Soft preferences | Share of the user's soft preferences met (v1: none — reserved; weight redistributed proportionally) | 0.10 |

Score is rounded to 4 decimals before sorting, then `listing_id` breaks ties.

## 3. Penalties and guards

| Rule | Effect |
|---|---|
| Availability not confirmed for > `staleDays` (default 21) | F capped at 0.1 |
| Listing under duplicate suspicion | Excluded only if moderation hides it; otherwise no ranking effect in v1 (avoid punishing false positives) |
| Same advertiser repeated | **No diversity cap in v1.** Moving listings down breaks keyset pagination (skips or repeats). Repost cooldown and duplicate detection limit flooding instead. Revisit with a pagination-safe method if data shows a problem (Q-5) |
| Repost spamming | Cooldown (INV-04) prevents it at the source; the freshness from a repost requires a price/availability confirmation |

## 4. Implementation

- Scoring per row at query time cannot use an index; a broad query (~100k matches) would score and sort every row for every page. So the score is split:
  - `base_score` = `w_fresh·F + w_comp·C + w_trust·T`, precomputed by the indexer on every change and refreshed for all rows by an hourly job (`base_score_at` records when). Indexed with `listing_id` (`DATABASE_DESIGN.md` §4). With no location input, best match orders by `base_score` alone and is served from that index.
  - When stations or a point are given, `score = base_score + w_prox·P`, computed only over the location-matched rows (already a small set).
  - Page stability: the hourly refresh updates all rows in **one transaction** and increments the single-row `search.score_generation` counter. The cursor carries the generation; a cursor from an older generation gets a `409 stale-cursor` and the client reloads from page 1. A page sequence therefore never mixes two refreshes.
- Phase 09 benchmarks this against full query-time scoring and keeps the simpler one if both meet the budget.
- `completeness_score` is precomputed by the indexer.
- Score expressions are generated from configuration and covered by golden tests: a fixed synthetic dataset with expected ordering, failing on any unreviewed change.

### As built (Phase 07)

- Owner decision: **query-time score**. Every best-match query computes `round(((w_fresh·F + w_comp·C + w_trust·T + w_prox·0.5) / Σw)::numeric, 4)` per row, against the `asOf` time of the first page; the cursor carries `asOf`, so later pages use the same time and scores never shift between pages (integration test with a moving clock). Proximity was a constant 0.5 in Phase 07; see Phase 08 below.
- Freshness `F = 0.5^(age_days / half_life)` with age from the later of `listed_at` and `availability_confirmed_at`; when older than `StaleDays` (21) it is capped at `StaleFreshnessCap` (0.1). Weights, half-life and cap come from `Search:Ranking` (validated: weights ≥ 0, sum > 0).
- Cursors older than `Search:CursorMaxAgeMinutes` (60) are refused with 409 `search.stale_cursor`, which bounds how far `asOf` can lag.
- `completeness_score` is computed by the indexer: 0.7 × share of 18 known facts + 0.2 × min(photos, 5)/5 + 0.1 × both titles present. Trust uses `contact_verified` / `identity_verified` / advertiser type, which stay at their unknown defaults until Profile events exist.
- Phase 09 benchmarks this against the precomputed `base_score` design above with production-like volumes; no performance claim is made yet.

### As built (Phase 08)

- **P** is always 0.5 for ads that name only the town (landed, shophouse, other; K-229). Otherwise it is the best of: `1 − d/maxDistanceM` to the nearest selected open station (0 when the listing matched without a station), and `max(0, 1 − d/radius)` to each point or postal-code centre. Areas and the viewport add no proximity term: with only those, P = 0.5 for all. P is rounded to `Search:Location:ProximityStep` (0.1) before scoring, so the 4-decimal score does not reveal exact distances (THREAT_MODEL T-31).

### As built (Phase 09)

- Decision on the split score above: **query-time scoring stays; `base_score` and `score_generation` are not built.** At 100k listings best match without location has p95 80 ms (page 1) and 99 ms (pages 1–10) under the full load mix (docs/testing/PERFORMANCE_REPORTS/PHASE_09_SEARCH_BENCHMARK.md). Revisit at 1M listings or with production data.
- Golden ordering test: `SearchRankingTests` recomputes the expected best-match scores in C# for a fixed synthetic set and requires the exact order (ties by listing ID), so any unreviewed change to weights or expressions fails.
- The slow best-match cases are location-heavy (3 lines or 30 stations within 2 km): the cost is the per-row nearest-station lookup for proximity, not the score (K-48).

## 5. Evaluation (Phase 09, 24)

- Offline: a judged query set (synthetic, then anonymised real queries) with NDCG@20. Not done in Phase 09 (no judged set without real queries); Phase 24.
- Online (after launch): click-through, contact rate, time-to-first-contact per query. No experiment ships without the owner's approval.

## 6. Open questions

| ID | Question | Proposal |
|---|---|---|
| Q-4 | Should freshness half-life differ by arrangement (bed space vs whole unit)? | Not in v1 |
| Q-5 | Advertiser diversity cap | Withdrawn for v1 (review R-02); revisit with data |
