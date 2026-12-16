# Search Ranking (Best Match v1)

Status: **Phase 01 draft, 2026-12-16 — awaiting owner review.** Implementation: Phase 09. All weights and constants are configuration (`reference.feature_flag` / search settings), not code.

## 1. Principles

1. **Filters decide eligibility; ranking only orders.** A listing that fails a hard filter is never shown, however good its score.
2. **Deterministic and explainable.** Same inputs → same order. Each result can return `matchReasons[]` (e.g. "420 m from Bishan", "confirmed 2 days ago").
3. **No pay-to-rank in v1.** Sponsored placement (future, BR-17) is shown in separate, labelled slots and never changes the best-match order.
4. **Fresh beats old.** A recently confirmed listing outranks a stale one with similar fit.

## 2. Score

`score = w_fresh·F + w_prox·P + w_comp·C + w_trust·T + w_pref·S` , each component in [0, 1].

| Component | Definition | Default weight |
|---|---|---|
| **F** Freshness | `exp(−ln2 · ageDays / halfLife)`, age from `max(availability_confirmed_at, reposted_at, published_at)`; `halfLife` 7 days | 0.35 |
| **P** Proximity | With stations/point: `1 − distance / maxDistance`. Without: 0.5 for all (neutral) | 0.25 |
| **C** Completeness | `completeness_score` from the indexer: share of optional structured fields that are known (not `unknown`), photo count (capped at 5), both languages present | 0.20 |
| **T** Trust | contact verified 0.5 + identity verified 0.5 | 0.10 |
| **S** Soft preferences | Share of the user's soft preferences met (v1: none — reserved; weight redistributed proportionally) | 0.10 |

Score is rounded to 4 decimals before sorting, then `listing_id` breaks ties.

## 3. Penalties and guards

| Rule | Effect |
|---|---|
| Availability not confirmed for > `staleDays` (default 21) | F capped at 0.1 |
| Listing under duplicate suspicion | Excluded only if moderation hides it; otherwise no ranking effect in v1 (avoid punishing false positives) |
| Same advertiser repeated | Diversity: at most 3 listings per advertiser in any page of 20 under `best_match` (configurable). Others move down, never disappear |
| Repost spamming | Cooldown (INV-04) prevents it at the source; the freshness from a repost requires a price/availability confirmation |

## 4. Implementation

- v1 computes the score in SQL from indexed columns (no per-request external calls). `completeness_score` is precomputed by the indexer.
- Score expressions are generated from configuration and covered by golden tests: a fixed synthetic dataset with expected ordering, failing on any unreviewed change.

## 5. Evaluation (Phase 09, 24)

- Offline: a judged query set (synthetic, then anonymised real queries) with NDCG@20.
- Online (after launch): click-through, contact rate, time-to-first-contact per query. No experiment ships without the owner's approval.

## 6. Open questions

| ID | Question | Proposal |
|---|---|---|
| Q-4 | Should freshness half-life differ by arrangement (bed space vs whole unit)? | Not in v1 |
| Q-5 | Advertiser diversity cap value | 3 per page |
