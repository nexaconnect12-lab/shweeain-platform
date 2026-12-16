# Search Performance Plan

Status: **Phase 01 draft, 2026-12-16 — awaiting owner review.** No target has been measured yet. All numbers below are **targets**, proven only by the evidence described in §4 (Phase 09).

## 1. Budgets (from NFR-PERF-01…07)

| Operation | Target | Measured at |
|---|---|---|
| Search page (20 results) | p95 < 300 ms | Gateway, server-side |
| Count | p95 < 500 ms | Gateway |
| MRT autocomplete | p95 < 200 ms | Gateway |
| Index sync (event → visible) | p95 < 5 s | `shweeain_event_lag_seconds` + end-to-end probe |
| Hide sync (rented/paused/removed → gone) | p95 < 5 s | visibility queue lag |
| Saved-search alert | p95 < 60 s | publish → notification record |
| Duplicate results | 0 | Automated assertion in every load test |

Search page latency budget split (initial): gateway + auth 20 ms · API overhead 20 ms · SQL 200 ms · serialisation 20 ms · headroom 40 ms.

## 2. Test dataset

- **Synthetic generator** (Phase 06/07, `data/seed`): 100k active listings, later 1M, with realistic distributions — clustered around stations, price by property type, 10–30 % `unknown` per optional field, 0–12 photos, amenity sets.
- Same seed → same data (reproducible runs). No real or competitor data (CLAUDE.md §4).

## 3. Query mix (load profile)

| Share | Query shape |
|---|---|
| 40 % | 1–3 stations + price basis/range + 1–3 other filters, best match |
| 15 % | Whole line + price |
| 15 % | Area or postal radius + room type |
| 10 % | Map viewport |
| 10 % | No location, price sort |
| 10 % | Deep pagination (pages 2–10) |

Plus count calls at 1:1 with searches and autocomplete at 3:1.
Concurrency target: to be agreed with the owner with the budget (D-17); the proposal is 50 searches/s sustained on the initial single-VM footprint.

## 4. Evidence required to claim a target

1. k6 script and dataset seed committed.
2. Hardware and configuration recorded (VM size, Postgres settings).
3. Report with p50/p95/p99, error rate, run length ≥ 10 min after warm-up.
4. `EXPLAIN (ANALYZE, BUFFERS)` for each query shape, stored with the report.
5. Results recorded in `docs/testing/PERFORMANCE_REPORTS/`. Without these, the status stays "not measured".

## 5. Techniques (in order of preference)

1. Correct indexes and query shape (`DATABASE_DESIGN.md` §4), keyset pagination, no `OFFSET`.
2. Precomputed columns (distance rows, totals, completeness, card JSON) so queries do no joins to other schemas and no per-row computation beyond the score.
3. Count caching (30 s by filter hash) and autocomplete in memory.
4. Postgres tuning: `work_mem`, `random_page_cost` for SSD, `effective_cache_size`; keep the search schema hot in memory (≈ 1–2 GB at 100k listings, estimate to verify).
5. Read replica for Search.Api when CPU-bound.
6. Only if 1–5 fail with evidence: OpenSearch (ADR-0003 revisit).

## 6. Continuous checks

- CI (Phase 09): a reduced benchmark (10k listings) runs on every change to Search; regression > 20 % on p95 fails the build.
- Production: dashboards and alerts on the budgets in §1 (Phase 21/24).
