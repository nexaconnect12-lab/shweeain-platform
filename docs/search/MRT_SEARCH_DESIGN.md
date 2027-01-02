# MRT and Transit Search Design

Status: **Approved by owner 2026-12-16 (Phase 01).** Implementation: Phase 05 (master data), Phase 08 (search). Filter semantics: `SEARCH_FILTER_SPECIFICATION.md` §3.1.

## 1. Master data

| Table (`location`) | Content |
|---|---|
| `transit_line` | `NSL`, `EWL`, `CCL`, `DTL`, `NEL`, `TEL`, LRT lines; transport type; official colour; names `en`/`my`; sort order |
| `transit_station` | One row per **physical station** (an interchange is one station), names `en`/`my`, point, `opened_on`, `closed_on` |
| `transit_station_line` | (station, line, station code e.g. `NS24`, sequence). Interchanges have several rows |

- Source: LTA DataMall / data.gov.sg, used since 2026-12-26 (ADR-0029, C-13). Development and tests also use a **synthetic** station set with realistic structure; real coordinates are not committed.
- Import: versioned, idempotent import (`data/seed/location`, run with `ShweEain.Core.Tools import-location`), Phase 05. Admins correct single records in the portal (ADR-0022); an import that would undo such a change is refused without `--overwrite-edits`.
- Future stations are stored with a future `opened_on` and are not selectable or indexed until that date. Closed stations stop being indexed from `closed_on`, the first day out of service (open on a date means `opened_on <= date < closed_on`).
- `my` names need native-speaker review (D-20).

## 2. Precomputation

On each listing snapshot (and on `location.transit_station_changed`), the indexer computes:

```sql
SELECT s.station_id, round(ST_Distance(s.location, :listing_point))::int
FROM search.transit_station s
WHERE s.is_open AND ST_DWithin(s.location, :listing_point, :max_precompute_m)   -- default 2 000
```

and replaces the listing's rows in `search.listing_station_distance`. Typical Singapore density gives 1–10 rows per listing; ≈ 1M rows at 100k listings.

Distances are **straight-line** and always labelled "approx. straight-line distance" in the UI (FR-SRCH-03). Walking distance is a future `IRoutingService` (Phase 25).

## 3. Query

1. Expand `lines` to station IDs using `search.transit_station_line`; union with `stations`; de-duplicate (interchanges).
2. Find listing IDs with `MIN(distance_m) ≤ maxDistanceM` over the selected stations — grouped by listing, so one row per listing (dedup, G-8). Keep the nearest station and its distance.
3. If areas, a postal code or a point are also given, union their matching listing IDs with step 2 (location inputs combine with OR, `SEARCH_FILTER_SPECIFICATION.md` §3.1); listings matched only by area have no selected-station distance, so they sort last under `nearest_mrt`.
4. Join with the other predicates on `room_listing_index`, sort, keyset-paginate.

The SQL sketch is in `SEARCH_ENGINE_DESIGN.md` §5. Index `(station_id, distance_m, listing_id)` makes step 2 an index range scan per station.

Planner note: when the station set is large (a whole line, up to ~30 stations) **and** other filters are very selective, scanning `room_listing_index` first can be cheaper. Phase 09 benchmarks both plans; the API may choose a plan by estimated selectivity.

## 4. Result presentation

Each result carries `nearestStation { stationId, code(s), name, lineColours[], distanceM }`, chosen among the **selected** stations. A listing that matched another way (area, postal code or point; owner decision 2026-12-25) and a search with no station filter show the nearest station overall (from the same table, up to 2 km; beyond that, none is shown).

## 5. Autocomplete (NFR-PERF-03: p95 < 200 ms)

`GET /search/v1/transit/stations?q=…&country=SG` matches station codes (prefix), `en` names (prefix + trigram) and `my` names (trigram). Station master data is small (< 300 rows) and is served from an in-memory cache refreshed on change events, so the target is easily within budget. Results are grouped by line, carry line colours, and mark interchanges.

## 6. UI rules (Phase 10, recorded here for traceability)

Select by station or whole line; chips for each selection; interchanges show all line colours; a line selection collapses to one chip; distance picker with the fixed options; result count updates live.

## 7. Tests (Phase 08)

- Interchange selected via two lines → listing appears once.
- Listing near two selected stations → appears once with the nearer station.
- Boundary: distance exactly `maxDistanceM` → included (inclusive).
- Future station not selectable; closed station not indexed.
- Station moved (`transit_station_changed`) → distances recomputed for affected listings.

## 8. As built (Phase 08)

- **Replica, not cross-schema reads.** Location publishes `location.area_changed`, `transit_line_changed`, `transit_station_changed` and `postal_address_changed` from `location.outbox` (DOMAIN_EVENTS §4); Search.Indexer copies them into `search.area`, `transit_line`, `transit_station`, `transit_station_line` and `postal_point` (point and area only). Search never reads the `location` schema. `Core.Tools publish-location` fills a new search database from existing data.
- **§1 deviation:** distances are stored for **all** stations within the precompute radius, open or not; whether a station is open is checked at query time against the local date (`Search:Location:TimeZoneId`, Asia/Singapore) of the query's `asOf`, which the cursor carries. So a station opening or closing needs no recompute, and a station that is future or closed cannot be selected (400) and is never shown. Stations are never deleted; they leave through `closedOn`.
- **§2 as built:** precompute radius `SearchIndexer:StationDistanceMeters` + 0.5 m (distances are rounded to whole metres, so 2 000.4 m still counts as ≤ 2 000). Recomputed when a listing is indexed and when a station changes (exclusive advisory lock against listing writers, which take it shared, so neither misses the other's rows). A postal point change updates `area_id` of the listings with that postal code.
- **§3 as built:** stations, lines, areas, postal code and point are a `UNION` of candidate listing IDs (station arm on the distance table's primary key, area arm with descendants on `ix_rli_area_id`, circle arms on the GiST index), joined to the other predicates by AND; the viewport always narrows. The nearest station shown is picked by a `LATERAL` over `(listing_id, distance_m, station_id)`, joined in the page query only for `nearest_mrt` and for best match with stations, otherwise looked up for the page rows only. Query plans are not measured yet (K-39). Since 2027-01-01 areas alone are a plain condition on `area_id` without the `UNION`, and a search uses one database process (`max_parallel_workers_per_gather=0`): see `PHASE_22_LIVE_SERVER.md`.
- **§4 as built:** `nearestStation { stationId, name {my, en}, codes[], lineColours[], distanceM, straightLine, location {lat, lng} }`; `lineColours` pairs with `codes` (`null` for a line not replicated yet); `distanceM` is rounded to `Search:Location:DistanceDisplayStepMeters` (50 m) so exact distances cannot be trilaterated (THREAT_MODEL T-31).
- **§5 deviation (Phase 09 update):** suggestions and the line list are now cached in process for `Search:Location:StationSuggestionCacheSeconds` (300 s; empty results not cached), refreshed by expiry rather than by change events (K-46). Phase 08: autocomplete reads the replicated tables per request and returns each open station once with all its lines and colours and an `interchange` flag, ordered by exact code, code prefix, English-name prefix, then English/Myanmar name similarity ≥ `Search:Location:StationNameSimilarity`. `GET /search/v1/transit/lines` lists the lines for whole-line selection. Latency evidence for NFR-PERF-03 is Phase 09 (K-43).
- **§7 tests:** interchange via two lines once, nearer station shown, exactly `maxDistanceM` included, future/closed stations rejected and not shown, opening day open and closing day closed, station moved → distances recomputed and older versions ignored: `SearchLocationTests`; event flow end to end: `SearchPipelineTests.Location_imports_reach_the_search_replica_and_set_listing_areas_and_distances`.

## 9. Approximate public point (Phase 21)

Owner decision 2026-12-21 ("round all listings", K-33/K-42, THREAT_MODEL T-23/T-31):

- The indexer stores each listing at the centre of a fixed grid cell (`SearchIndexer:PublicPointCellMeters`, default 150 m; `PublicPointGrid.Snap`), never at the building point from the snapshot. Station distances, the nearest station shown, `nearest_mrt` order, proximity, point and postal circles and viewports are all measured from that centre. Two listings in one cell have identical stored points and distances; `nearest_mrt` then falls back to `listing_id`.
- The grid is anchored at 0°/0°: latitude rows of `cell / 111 320`°, longitude columns of `cell / (111 320 · cos(row latitude))`°. Snapping is stable per location and idempotent; the largest error is half a cell diagonal (about 106 m). Shown distances stay rounded to 50 m and labelled "About … (straight line)".
- `Search:Location:MinPointRadiusMeters` (default 150) must be at least the cell size: Search.Api readiness check `search-public-point-grid` reads the size recorded in `search.index_setting` (`public_point_cell_meters`).
- Existing rows: migration `PublicPointGrid` snaps them in SQL (150 m, same float8 arithmetic), recomputes all distances and records 150. An indexer started with another cell size re-snaps the stored points in batches and records the new size; `Core.Tools rebuild-search-index --confirm <db>@<host>` recomputes every cell from the exact points (idempotent).
- Tests: `PublicPointGridTests` (unit), `SearchPublicPointTests` (same cell indistinguishable, point circles cannot separate them, readiness, migration SQL equals the C# snap and is idempotent, grid change re-snaps once).
