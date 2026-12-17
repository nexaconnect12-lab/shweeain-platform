# Phase 09 Search Benchmark — 100k listings (2026-12-18)

Status: **local evidence on a developer workstation.** It meets the evidence list of SEARCH_PERFORMANCE_PLAN §4 for
this host only. It is **not** a production claim: database, API and load generator share one machine, traffic goes
through Docker Desktop's NAT, and requests do not pass the gateway (K-44). Raw data is in
[`phase-09-2026-12-18/`](phase-09-2026-12-18/).

## Setup

| Item | Value |
|---|---|
| Host | Intel Core Ultra 9 285K, 31.3 GiB RAM, Windows 11; Docker Desktop 29.6.2 (24 CPUs, 15.25 GiB) |
| Database | `postgis/postgis:17-3.5` (pinned digest), PostgreSQL 17.5 in its own container: `shared_buffers` 1 GB, `effective_cache_size` 3 GB, `work_mem` 16 MB, `random_page_cost` 1.1, `max_connections` 200, JIT on |
| API | Search.Api, Release build, Development environment, Kestrel on 127.0.0.1, rate limits raised to 100,000/min, telemetry off, Npgsql pool 100 |
| Load | k6 v2.4.0 in Docker (pinned digest), constant arrival rate (open model) |
| Dataset | `ShweEain.Search.Bench seed --listings 100000 --seed 20261217`, written through the real index writers: 100,000 active listings, 179 stations on 8 lines (13 interchanges, 3 % opening in 2031), 30 areas, 4,000 postal points; listings clustered around postal points (8 % uniform); 15–30 % unknown per optional field; price by property type; ages up to 28 days; seeded advertiser type, verification and 0–12 photo mixes. Tables: `room_listing_index` 139 MB, `listing_station_distance` 107 MB |
| Mix | 50 searches/s (40 % 1–3 stations + price + extras, 15 % line, 15 % area or postal, 10 % viewport, 10 % no location, 10 % deep paging pages 2–10), 50 counts/s, 150 autocomplete/s, plus 5/s worst-case searches |
| Duration | 1 min warm-up, then 10 min measured, once with caches on and once with all caches off (`CountCacheSeconds = 0`, `StationSuggestionCacheSeconds = 0`) |

Command: `pwsh ./scripts/bench/run-search-bench.ps1 -UncachedRun -ReplaceContainer`.

## Results (measured phase, milliseconds, k6 client side)

| Operation | Budget (p95) | Cached p50 / p95 / p99 | Uncached p50 / p95 / p99 | Requests (cached) |
|---|---|---|---|---|
| Search, all shapes | 300 | 8.4 / **59.9** / 99.8 | 8.7 / **60.5** / 100.3 | 44,694 |
| — page 1 | | 8.0 / 62.9 / 119.4 | 8.1 / 63.4 / 121.4 | 30,001 |
| — next pages | | 9.1 / 57.0 / 71.1 | 9.8 / 56.2 / 71.1 | 14,693 |
| Count | 500 | 5.7 / **36.9** / 54.7 | 7.7 / **42.8** / 57.5 | 30,001 |
| Station autocomplete | 200 | 0.6 / **1.5** / 2.6 | 1.9 / **2.5** / 3.3 | 90,001 |

Failed requests 0 of 171,486 (cached) and 0 of 171,779 (uncached); every response was 200; duplicate results 0; no API
errors logged; API working set at most 174 MB. All k6 thresholds passed in both runs.

### Search p95 per shape (cached; uncached within 3 ms)

| Shape | p95 | Shape | p95 |
|---|---|---|---|
| 1–3 stations | 21.7 | Viewport | 10.2 |
| Whole line | 89.2 | No location, price sort | 5.3 |
| Area or postal radius | 124.1 | Deep paging (pages 1–10) | 54.9 |

### Worst cases (5/s, outside the planned mix)

| Shape | p50 | p95 | p99 |
|---|---|---|---|
| Best match, no location, page 1 | 73.8 | 80.3 | 105.3 |
| Best match, no location, pages 1–10 | 93.3 | 99.0 | 110.8 |
| Largest allowed viewport (0.5°), latest | 4.5 | 6.0 | 10.9 |
| Common keyword ("room"), best match | 85.1 | 95.1 | 121.9 |
| Rare keyword (a station name), best match | 62.5 | 90.8 | 95.2 |
| 30 stations, 2 km, `nearest_mrt` | 352.2 | **384.8** | 400.0 |
| 3 whole lines, 2 km, best match | 392.3 | **467.8** | 497.4 |

The last two exceed 300 ms. Plans (`explain.log`, shapes `worst_three_lines`, `worst_thirty_stations_nearest`): the
filter matches about 54 % of all listings, and most of the time is the per-row nearest-station lookup (one index probe
on `ix_listing_station_distance_listing` per matching row) that proximity scoring and `nearest_mrt` need; the candidate
scan and its join to the listing rows take about 115 ms. Precomputing `base_score` would not remove it. Follow-up K-48: take the minimum distance per
listing inside the candidate scan, which already reads those rows.

## EXPLAIN (ANALYZE, BUFFERS)

`explain.log` holds `auto_explain` output (every statement, ANALYZE and BUFFERS) for one fixed query per shape, sent
3 s apart with the caches off; `explain-markers.txt` gives each shape's start time. Summary (page query / count query):

| Shape | Page query | Count | Access paths |
|---|---|---|---|
| Stations | 14.6 | 4.7 | `pk_listing_station_distance` range scan per station, `pk_room_listing_index` |
| Stations, `nearest_mrt` | 50.2 | 12.9 | same plus per-row nearest lookup |
| Line | 68.1 | 33.5 | `ix_transit_station_line_line_code`, distance PK, `ix_rli_price` |
| Area | 2.4 | 30.3 | `ix_area_parent_id`, `ix_rli_listed`, `ix_rli_room_types` |
| Postal radius | 17.9 | 13.4 | `pk_postal_point`, GiST `ix_rli_location` |
| Viewport | 1.7 | 2.1 | GiST `ix_rli_location`, `ix_rli_price` |
| No location, price sort | 0.2 | 34.1 | `ix_rli_price` (keyset) |
| Best match, no location | 61.3 | 29.9 | sequential scan + top-N sort (score at query time) |
| Max viewport, latest | 0.1 | 21.7 | `ix_rli_listed` |
| Keyword common / rare | 80.3 / 62.5 | 49.5 / 89.7 | `ix_rli_fts`, `ix_rli_trgm` |
| 3 lines / 30 stations | 461.5 / 341.1 | 99.8 / 62.7 | see worst cases above |

## Decision: `base_score`

SEARCH_RANKING §4 planned a precomputed `base_score` if query-time scoring missed the budget. Owner decision for
Phase 09: benchmark first. Best match with no location — the case `base_score` was meant for — has p95 80 ms on page 1
and 99 ms over pages 1–10 at 100k listings, well within 300 ms. **Decision: keep query-time scoring; do not build
`base_score` / `score_generation`.** Revisit at 1M listings or if production latency (Phase 24) shows otherwise.

## Caches

Caching changed little at this load: count p95 36.9 vs 42.8 ms, autocomplete 1.5 vs 2.5 ms, search unchanged (searches
are never cached). The count cache's hit rate is low here because the synthetic filter space is large; real traffic
repeats filters more. Both numbers are within budget either way, so the uncached run is the main evidence.

## What went wrong on the way (kept for the record)

1. **Concurrency bug in search (fixed).** The first full runs collapsed after a few minutes: HTTP 500, p95 over 5 s on
   every endpoint, the API above 10 GB. The API log showed Npgsql protocol errors: `SqlSearchReadModel` disposed the page
   reader twice, and the second dispose drained a pooled connection already handed to another request. Fixed, with the
   regression test `Concurrent_searches_never_share_a_connection` (PHASE_09_REVIEW).
2. **k6 metric cardinality (fixed).** Cursor URLs created more than 100k metric series; requests now carry a fixed
   `name` tag.

## Not covered

- Index-sync and hide-sync latency (budget p95 < 5 s): the lag metric exists (`shweeain.event.lag`), but no load test
  publishes events while searching, so there is no measurement yet (K-44).
- Requests through the gateway with authentication, a production-like VM, 1M listings, a CI-sized regression job (K-44).
- Alert latency (Phase 16).
