# Phase 09 Review — Search Ranking and Performance

Date: 2026-12-18 · Reviewers: Code Reviewer, Security Reviewer and Search Architect agents (read-only) · Scope: the
uncommitted Phase 09 changes (event-lag metric, DLQ monitor and redrive, relay parking, reconciliation and rebuild,
count / location / station caches, station distance radius guard, benchmark seeder, k6 script and runner, tests).

Before fixes: build 0 warnings; Search unit tests 92/92 and the six new operations integration tests passed (the
full suite was not re-run at that point). After fixes: build 0 warnings
(`-p:CI=true`), **401/401 tests** (101 Search unit, 79 Location unit, 67 Listing/Reference unit, 112 integration against
PostGIS and RabbitMQ containers, 13 architecture, 29 others), repository checks pass.

No critical findings. Security review: 1 high, 4 medium, 7 low. Search review: 7 high, 9 medium, several low.
Code review: 2 high, 5 medium, 10 low (many overlap). The benchmark run that was in progress during the reviews was
stopped and repeated after the fixes, because the search review showed its dataset and query mix could not support
the `base_score` decision (H6, H7, M6).

**Found by the benchmark (pre-existing since Phase 08):** `SqlSearchReadModel.QueryAsync` disposed the page reader
twice: explicitly, then again by `await using` at the end of the method. A data-source command hands its connection
back to the pool when the reader is disposed, so the second dispose drained a connection another request was already
using. Under sustained concurrent load (about 4 minutes at 50 searches/s) this caused Npgsql protocol errors ("A
command is already in progress", "unexpected BackendMessageCode") and exhausted the pool (HTTP 500 after the 5 s pool
wait), and the API's memory grew past 10 GB. The 30 s smoke runs never showed it. Fix: one scoped `await using` block;
regression test `Concurrent_searches_never_share_a_connection` (600 concurrent searches; without the fix it hangs on
the corrupted pool, so it fails after a 90 s deadline). An earlier full run also hit a k6 problem: each cursor URL
became its own metric series (> 100k series). k6 requests now carry a fixed `name` tag.

## Fixed in Phase 09

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Security H1, Search H4, Code M1 | High | A rebuild deleted the hidden listings' tombstones; an older snapshot still queued (retry queue, DLQ redrive) would show a rented or removed listing again (T-03) | Rebuild is now **in place**: nothing is deleted; every non-draft listing is rewound and republished (hidden events for non-active ones keep the tombstone) | `Rebuild_rewrites_the_read_model_in_place_and_keeps_hidden_listings_hidden` (old snapshot after the rebuild is `Stale`) |
| 2 | Search H1, Code H2, Security M1 | High | A different state at the **same** version was planned for republish, but the indexer skips `version <= last`: the tool reported success and nothing changed | New **rewind** action: lower `index_state.last_version` to `source − 1` (never raise), then republish | `A_different_state_at_the_same_version_is_rewound…` (unit); `Index_ahead_or_in_another_state_at_the_same_version_is_rewound_and_repaired…` (integration) |
| 3 | Search H2, Code H1, Security M2 | High | Source was scanned before the index: a listing published in between looked like an orphan; hiding it invented version `+1`, so its next real event was dropped | Index-first windowed merge (index page, then source rows in the same ID range); orphans re-checked against the source just before hiding; hide only if the observed state is unchanged (row lock); no invented version | Same integration test (stale observation leaves the row) |
| 4 | Search H3 | High | Index ahead of the source was only reported; a visible row could stay visible | Ahead is part of rewind: `--fix` repairs it (still reported, exit code 4 without `--fix`) | Same |
| 5 | Search H5, Code M2 | High | Rebuild emptied search first and was not resumable; one listing without its property aborted it after the index was empty | In place (search keeps serving), safe to repeat; republish in batches of 100, skipping and counting bad rows | Rebuild test (`ListingsRepublished + ListingsSkipped` = non-draft count) |
| 6 | Search H6, H7, M6, M7 | High | Benchmark lacked worst cases; profile fields were constants; all station names alike; no per-shape plans | Worst-case scenario (best match without location pages 1 and 10, max viewport, 3 lines, 30 stations `nearest_mrt`, common and rare keywords); seeded realistic advertiser type, verification and photo mixes; distinct station names; price by property type; ages up to 28 days; per-shape and per-page p95; EXPLAIN mode with one fixed query per shape | Smoke run and the 100k run (report) |
| 7 | Security M3 | Medium | Destructive commands neither confirmed the target nor left a trace | Target printed; rebuild needs `--confirm <database>@<host>`; audit log line (action, OS user, machine, target) for reconcile, rebuild and unpark (T-32) | Manual |
| 8 | Security M4 | Medium | Parking could leave a visibility event unpublished forever (T-03) | Visibility rows are never parked (`OutboxDefinition.NeverParkCondition`) | Parking test: a refused visibility row keeps being retried past the limit |
| 9 | Search M1 | Medium | The radius recompute held the exclusive lock in one long transaction before consuming started, delaying hides | Incremental adjustment in short transactions under the shared lock, in the background while consuming | `The_indexer_recomputes_station_distances_when_its_radius_changes` (shrink and grow) |
| 10 | Search M2 | Medium | Reconciliation compared `index_state` only; a missing or outdated read-model row went unnoticed | LEFT JOIN with `room_listing_index`; row missing or older → rewind | Unit tests C and D |
| 11 | Search M3 | Medium | Reconciliation loaded both sides into memory | Streaming window merge (one page per side) | — |
| 12 | Search M4 | Medium | A count-cache hit still resolved the location in the database | Successful location resolutions cached (30 s); failures not cached | `Location_resolutions_are_cached_only_when_valid` |
| 13 | Search M5, Code L3 | Medium | Count cache key has no user; staleness undocumented | Filters that depend on the user (`excludeViewed`) bypass the cache; staleness documented (K-46) | `Counts_that_depend_on_the_user_are_never_cached` |
| 14 | Search M8, Security L1 | Medium | Lag metric mixed replays with live events | `replay=true` for `*_republished` and redriven messages (`x-shweeain-redriven`) | `Republished_and_redriven_messages_are_tagged_as_replays` |
| 15 | Code M3 | Medium | An unexpected exception in `DeadLetterMonitor` stopped the indexer host | Every non-cancellation exception logged (warning) and retried | — (see deferred) |
| 16 | Code M4 | Medium | Rows that counted attempts under the old relay may be parked on upgrade | Documented: run `outbox-unpark` once after deploying (DOMAIN_EVENTS §5, docker README, K-47) | — |
| 17 | Code M5 | Medium | Docs did not match the ops design | DOMAIN_EVENTS §5/§7 rewritten; K-45 records the deviation (manual command instead of a nightly job through a Listing API) | — |
| 18 | Security L2, Search Low | Low | Empty station/line lookups were cached for 300 s | Empty results not cached | `Empty_station_lookups_are_not_cached…` |
| 19 | Security L3, Code L8 | Low | Benchmark script left connection settings and passwords in the session environment | Every variable it sets is restored in a `finally` block | Manual (smoke run) |
| 20 | Security L4 | Low | Seeder relied on the database marker only | Also refuses non-loopback hosts and an already-seeded database | — |
| 21 | Security L5, Code L8 | Low | k6 image not pinned | Pinned by digest | — |
| 22 | Security L6, Code L8 | Low | Script removed an existing benchmark container without asking | Needs `-ReplaceContainer`; `-SkipSeed` (which could never work) removed; header names the real output files | — |
| 23 | Code L1, L2, L6, L9 | Low | Misplaced doc comment; exit code 4 undocumented; misleading log on recompute failure; hardcoded bench radius | Fixed; `--radius` option; own log message | — |
| 24 | Code L10 | Low | Integration tests relied on an arbitrary listing and emptied the shared schema | Tests create their own listings; the rebuild no longer empties anything. Also fixed `DatasetImportTests`, which counted outbox rows per version and broke once location events were republished (now counts distinct records) | Full integration suite |

## Deferred (tracked)

| Source | Finding | Tracking |
|---|---|---|
| Search M9, Code | CI-sized benchmark job not built; benchmark is a manual local run with caveats | K-44 (Phase 21) |
| Search Low | No background write churn during the load test; Zipf station skew; k6 random not seeded (this k6 version has no `randomSeed`) | K-44 |
| Code L4, design | Caches use TTLs, not change-event refresh; `ToLowerInvariant` vs PostgreSQL case folding; no single-flight | K-46 |
| Code L5 | Two indexers with different radii during a rolling deploy | K-41 (documented rule) |
| Code L7 | `OutboxRelay` uses a static `Meter`, `IndexerMetrics` uses `IMeterFactory` | Cleanup when the relay moves to DI metrics (no behaviour impact) |
| Security T-29 | `search.index_setting` writable by the shared search role | K-35 |
| Code (tests) | No automated test for `DeadLetterMonitor` exception handling, for a broker outage not counting attempts, or for the occurred-at header end to end (only parsing is unit-tested) | Not covered; recorded here |
| Ranking §5 | Offline relevance evaluation (judged query set, NDCG@20) | Phase 24 (needs real queries); Phase 09 adds the golden ordering test `SearchRankingTests` |

## Benchmark and `base_score` decision

See `docs/testing/PERFORMANCE_REPORTS/PHASE_09_SEARCH_BENCHMARK.md`.
