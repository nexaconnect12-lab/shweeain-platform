# Phase 08 Review — Advanced MRT and Geospatial Search

Date: 2026-12-17 · Reviewers: Code Reviewer, Security Reviewer and Search Architect agents (read-only) · Scope: the
uncommitted Phase 08 changes (Location outbox and events, postal → area link and dataset v2, shared outbox relay,
location replica and station distances in Search, location filters, `nearest_mrt`, `nearestStation`, station
autocomplete and line list, tests).

Before fixes: build 0 warnings, 376/376 tests. After fixes: build 0 warnings (`-p:CI=true`), **378/378 tests**
(86 Search unit, 79 Location unit, 67 Listing/Reference unit, 104 integration against PostGIS and RabbitMQ
containers, 13 architecture, 29 others), Location and Search migrations in sync with their models
(`has-pending-model-changes`), repository checks pass.

No critical findings. Security review: 2 high, 2 medium, 4 low. Search review: 2 high, 4 medium, 3 low and doc
items. Code review: 3 medium, 4 low (overlapping the others).

A bug found while writing tests, before the reviews: the shared outbox relay opened its own transaction, which
the Location context's retrying execution strategy refuses, so no location event was ever published. Each batch
now runs inside the execution strategy (`Location_imports_reach_the_search_replica_and_set_listing_areas_and_distances`).

## Fixed in Phase 08

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Security H1 | High | A viewport had no minimum size: halving it ~40 times finds a listing's stored point | `Search:Location:MinViewportSpanDegrees` (0.005°) | Filter case "viewport too small" |
| 2 | Security H2 | High | Exact `nearestStation.distanceM` and a 4-decimal proximity score allow trilateration of the stored point | Shown distance rounded to `DistanceDisplayStepMeters` (50 m); proximity rounded to `ProximityStep` (0.1). The stored point itself stays exact until K-33/K-42 | `Opening_dates_shown_distances_and_mixed_inputs_follow_the_rules`; API test |
| 3 | Search H1 | High | The station filter was a predicate on a per-row LATERAL join: the distance table's station index was never range-scanned, and an OR with areas blocked index use | Location inputs are a `UNION` of candidate listing IDs (station arm on `listing_station_distance`, area arm on `ix_rli_area_id`, circle arms on the GiST index); the LATERAL only picks the station shown | All location integration tests |
| 4 | Search H2 | High | The nearest-station LATERAL ran for every matching row even without a location filter | Joined in the page query only when a sort key reads it (`nearest_mrt`, best match with stations); otherwise looked up for the page rows after the page is chosen | Same |
| 5 | Search M3 | Medium | Distances are stored rounded but precomputed with the exact limit: 2000.4 m was never stored yet should match "≤ 2000" | Precompute radius `StationDistanceMeters + 0.5` | — (boundary inside one metre) |
| 6 | Search M4, Code M3 | Medium | Location limits could disagree and silently narrow results (default distance above the maximum, options above the maximum) | Startup validation of `Search:Location` (ranges, default ∈ options, options ≤ maximum, radius and viewport order, time zone). The cross-process rule (API maximum ≤ indexer precompute) is K-41 | — (startup) |
| 7 | Search M5 | Medium | Each LATERAL probe read every distance row of the listing and sorted | Index `(listing_id, distance_m, station_id)` replaces `(listing_id)` (migration `ListingStationDistanceOrderedIndex`) | Migrations in sync |
| 8 | Code M1, Security L3 | Medium | Codes used a LEFT JOIN and colours an inner join: a station replicated before its line got misaligned colours | Both LEFT JOIN; `lineColours` pairs with `codes`, `null` for a line not yet replicated | Station written before its line in `Opening_dates_…` |
| 9 | Code M2 | Medium | The time zone was resolved on every request (a typo breaks every search); the test could not tell UTC from Singapore dates | Validated at startup; test at 17:00 UTC (next day in Singapore) | `Unknown_stations_or_postal_codes_are_rejected_…` |
| 10 | Security L1 | Low | No size limit before parsing indexer messages | `SearchIndexer:MaxMessageBytes` (256 KiB): larger messages go to the DLQ unparsed | — |
| 11 | Security L2 | Low | Station, line and area names from events were not checked for control or bidi characters | Rejected (ZWJ/ZWNJ allowed for Myanmar script) → DLQ | `Malformed_or_inconsistent_events_are_invalid` |
| 12 | Search L9, Code L5 | Test gaps | Opening/closing day, area-only listings under `nearest_mrt`, viewport with stations | Tests added | `Opening_dates_shown_distances_and_mixed_inputs_follow_the_rules` |
| 13 | Search | Docs | As-built semantics | MRT_SEARCH_DESIGN, SEARCH_FILTER_SPECIFICATION §3.1/§4/§6.2, SEARCH_RANKING, DATABASE_DESIGN, DOMAIN_EVENTS, API_DESIGN updated | — |

## Deferred (tracked)

| Source | Finding | Tracking |
|---|---|---|
| Security H2 (rest), M1 | The read model stores the exact building point; nearest_mrt order and 100 m circles still narrow a listing down to ~100 m | K-42, T-31 (release blocker with K-33: index an approximate public point and make the minimum radius at least its uncertainty) |
| Security M2 | "Unknown postal code" in search reveals which codes exist (180 requests/min/IP) | K-25, T-20 (same gateway limits before real postal data) |
| Search M4 (rest) | API maximum distance and indexer precompute radius are separate settings; no tool recomputes all distances after a change | K-41 |
| Search M6 | No station delete event: stations leave through `closedOn` | MRT_SEARCH_DESIGN §1 as built |
| Search L7 | Limits count IDs before duplicates are removed | SEARCH_FILTER_SPECIFICATION §4 as built |
| Search L8 | Autocomplete reads the database per request (no cache), stations listed with their lines rather than grouped by line | MRT_SEARCH_DESIGN §5 as built; K-43 |
| Search | No EXPLAIN/latency evidence for the location query shapes or autocomplete (NFR-PERF-03) | K-39, K-43 (Phase 09) |
| Code L4, L6 | One search time zone for all countries; `publish-location` writes every event in one transaction | K-43 |

## Owner decisions requested

1. Approximate public point for search and listing pages (K-33 with K-42) before real listings.
