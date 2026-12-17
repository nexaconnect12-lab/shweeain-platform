# MRT and Transit Search Design

Status: **Approved by owner 2026-12-16 (Phase 01).** Implementation: Phase 05 (master data), Phase 08 (search). Filter semantics: `SEARCH_FILTER_SPECIFICATION.md` §3.1.

## 1. Master data

| Table (`location`) | Content |
|---|---|
| `transit_line` | `NSL`, `EWL`, `CCL`, `DTL`, `NEL`, `TEL`, LRT lines; transport type; official colour; names `en`/`my`; sort order |
| `transit_station` | One row per **physical station** (an interchange is one station), names `en`/`my`, point, `opened_on`, `closed_on` |
| `transit_station_line` | (station, line, station code e.g. `NS24`, sequence). Interchanges have several rows |

- Source: LTA DataMall / data.gov.sg, licence and attribution to confirm (D-08, C-13). Until confirmed, development uses a **synthetic** station set with realistic structure; real coordinates are not committed.
- Import: versioned, idempotent import (`data/seed/location`, run with `ShweEain.Core.Tools import-location`), Phase 05. Admins edit in the portal (Phase 20).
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
3. If areas, a postal code or a point are also given, union their matching listing IDs with step 2 (location inputs combine with OR, `SEARCH_FILTER_SPECIFICATION.md` §3.1); listings matched only by area have no nearest-station distance.
4. Join with the other predicates on `room_listing_index`, sort, keyset-paginate.

The SQL sketch is in `SEARCH_ENGINE_DESIGN.md` §5. Index `(station_id, distance_m, listing_id)` makes step 2 an index range scan per station.

Planner note: when the station set is large (a whole line, up to ~30 stations) **and** other filters are very selective, scanning `room_listing_index` first can be cheaper. Phase 09 benchmarks both plans; the API may choose a plan by estimated selectivity.

## 4. Result presentation

Each result carries `nearestStation { stationId, code(s), name, lineColours[], distanceM }`, chosen among the **selected** stations only. With no station filter, the nearest station overall is shown (from the same table, no distance limit beyond 2 km; beyond that, none is shown).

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
