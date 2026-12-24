# Search Engine Design — Proposal v1.0 (Phase 00)

Status: **Accepted proposal (Phase 00), refined in Phase 01.** Where this document and the Phase 01 documents differ, the Phase 01 documents win: `SEARCH_FILTER_SPECIFICATION.md` (filter semantics), `DATABASE_DESIGN.md` §4 (read model: hidden listings are deleted rather than flagged; `room_types` is an array), `MRT_SEARCH_DESIGN.md`, `SEARCH_RANKING.md`, `SEARCH_PERFORMANCE_PLAN.md`. Implemented in Phases 07–09.

## 1. Principles
1. Structured first: every filterable attribute is a typed column, never parsed from free text.
2. Deterministic and explainable: the same query and data always give the same order. Each result can carry a `matchReasons[]` list.
3. Honest data: an **unknown** value is a third state, never coerced to zero or false.
4. Fresh: a listing that becomes unavailable disappears from results within 5 s.
5. One result per listing: deduplicated, with the nearest matching station attached.

## 2. Read model

```mermaid
erDiagram
  ROOM_LISTING_INDEX ||--o{ LISTING_STATION_DISTANCE : "near"
  ROOM_LISTING_INDEX ||--o{ LISTING_AMENITY : has
  TRANSIT_STATION ||--o{ LISTING_STATION_DISTANCE : "measured from"
  TRANSIT_LINE ||--o{ TRANSIT_STATION_LINE : contains
  TRANSIT_STATION ||--o{ TRANSIT_STATION_LINE : "belongs to (interchange = many)"
```

`search.room_listing_index` (one row per **active rental offer**; columns indicative):

| Column | Type | Notes |
|---|---|---|
| listing_id, offer_id, aggregate_version | uuid, uuid, bigint | Idempotency and reconciliation |
| status, visibility | enum | Only `active` + `visible` are returned |
| country_code, currency | char(2), char(3) | Multi-country ready |
| location | geography(Point,4326) | Approximate public point: the centre of a fixed grid cell (`SearchIndexer:PublicPointCellMeters`, 150 m; Phase 21, K-33/K-42), never the building or the unit |
| area_id, district_id, postal_code | | |
| property_type, room_type, rental_arrangement, bathroom_type, furnishing | enum | |
| price_amount, price_basis | numeric, enum(`per_person`,`per_bed`,`per_room`,`per_property`) | |
| deposit_status, deposit_amount, deposit_months | enum(`required`,`none`,`unknown`), numeric NULL | |
| agent_fee_status, utilities_status | enum incl. `unknown` | |
| est_monthly_total, est_move_in_total, cost_estimate_complete | numeric NULL, bool | |
| max_occupancy, current_occupants, available_spaces | smallint NULL | |
| cooking_policy | enum(`full`,`light`,`none`,`unknown`) | |
| house rules (smoking, visitors, pets, owner_staying …) | enum incl. `unknown` | |
| available_from, min_lease_months, max_lease_months | date, smallint | |
| amenity_ids | int[] (GIN) | Configurable master data |
| advertiser_type, contact_verified, identity_verified, has_photos, photo_count | | |
| published_at, updated_at, availability_confirmed_at, reposted_at | timestamptz | |
| title_tsv, keywords_trgm | tsvector, text | `en` full-text + trigram; Myanmar via trigram (known limitation) |

`search.listing_station_distance(listing_id, station_id, distance_m)` is precomputed at index time for every station within the configured maximum (2 km), using `ST_Distance(geography)`.

## 3. Filter semantics (normative)

| Rule | Implementation |
|---|---|
| Multiple stations | `EXISTS (… station_id = ANY(:stations) AND distance_m <= :radius)` |
| Multiple lines | Expanded to their station sets, unioned with the explicit stations (OR) |
| Interchange | A station belongs to several lines through `transit_station_line`. It is matched once |
| Room or property types | `= ANY(:types)` (OR) |
| Required amenities | `amenity_ids @> :required` (AND) |
| Different categories | Combined with AND |
| Unspecified filter | Predicate omitted |
| Unknown value | `cooking_policy = 'full'` naturally excludes `unknown`. "No deposit" means `deposit_status = 'none'`, which excludes `unknown` |
| Price | Inclusive `BETWEEN`, **always scoped to the selected price basis**. A price filter or price sort without a basis is rejected (400); see `SEARCH_FILTER_SPECIFICATION.md` §3.2 and §5 |
| Moved-in date | `available_from <= :moveIn` (and lease-duration compatibility when known) |
| Exclusions | status ≠ active, blocked advertiser, user-blocked advertiser, moderated |
| No silent relaxation | When there are 0 results, the API returns `suggestions[]` (for example "expand radius to 1 km gives 12 results") but never changes the user's query |

## 4. Geospatial
- Radius: `ST_DWithin(location, :point, :m)` on a GiST index.
- Map viewport: `location && ST_MakeEnvelope(...)`. Clustering is done on the server with `ST_SnapToGrid` (zoom-dependent) or on the client below N = 500.
- Distances are straight-line in the MVP and labelled "approx. straight-line distance". Walking distance is a future routing provider behind `IRoutingService`.
- Phase 21 (K-33/K-42): all of the above work on the approximate public point (cell centre), never the building point; a point circle is at least one cell wide (`MinPointRadiusMeters` ≥ cell size). See `SEARCH_FILTER_SPECIFICATION.md` §3.1.

## 5. Multi-MRT query (sketch)

```sql
WITH sel AS (
  SELECT station_id FROM location.transit_station WHERE station_id = ANY(:stations)
  UNION
  SELECT station_id FROM location.transit_station_line WHERE line_id = ANY(:lines)
), near AS (
  SELECT d.listing_id, MIN(d.distance_m) AS nearest_m,
         (ARRAY_AGG(d.station_id ORDER BY d.distance_m))[1] AS nearest_station
  FROM search.listing_station_distance d JOIN sel USING (station_id)
  WHERE d.distance_m <= :radius_m
  GROUP BY d.listing_id                      -- deduplicates
)
SELECT i.*, near.nearest_station, near.nearest_m
FROM search.room_listing_index i JOIN near USING (listing_id)
WHERE i.status = 'active' AND /* other category predicates */
ORDER BY /* sort */, i.listing_id            -- deterministic tiebreak
LIMIT 20;                                    -- keyset pagination
```

## 6. Pricing
- Money is stored as `amount + currency`. The pricing basis is mandatory when publishing.
- `est_move_in_total = first month + deposit + agent fee + known upfront charges`. If any component is unknown, `cost_estimate_complete = false` and the UI shows "estimate incomplete".

## 7. Occupancy
`available_spaces = max_occupancy − current_occupants` when both are known. Filters: `available_spaces >= :groupSize`, `max_occupancy <= :maxSharing`. Values are validated against the regulatory rules (ADR-0008).

## 8. Availability and freshness
Only active offers are indexed. The "recently confirmed" filter uses `availability_confirmed_at >= now() − :days`.

## 9. Pagination and count
Keyset pagination with a cursor `(sort_key, listing_id)` for stable pages. The count endpoint runs the same predicates without a sort. It can be cached in Redis for 30 s, keyed by a normalised filter hash.

## 10. Ranking (best match v1)
Deterministic weighted score: filter-fit (number of soft preferences met) + freshness (exponential decay on `availability_confirmed_at`) + completeness (photos, structured fields) + proximity (when stations are selected) + verification (contact verified). Weights are configuration. Sponsored listings never change best-match order and are labelled. Details: `SEARCH_RANKING.md` (Phase 01).

## 11. Saved-search alerts
When the indexer reports `search.listing_indexed` for a published or reposted listing, the alert worker runs each candidate saved filter against **that single index row** using the same SQL predicate builder as the Search API (one implementation of the rules), and inserts into `alert.alert_delivery(saved_search_id, listing_id, offer_version)` with a unique key, so the same alert is never sent twice. Delivery is instant or in a daily digest. Details: `../architecture/DOMAIN_EVENTS.md` §6.

## 12. Synchronisation
See ADR-0005. Events: ListingCreated, Published, Updated, Reposted, Paused, Resumed, Expired, Removed, Moderated, RoomAvailabilityChanged, RoomMarkedAsRented, ListingPriceChanged, AdvertiserSuspended. Index lag is exported as a metric, with an alert when it exceeds 5 s at p95.

## 13. Transit master data
Singapore MRT and LRT stations, lines, codes and colours. Coordinates come from an official or licensed source (LTA DataMall / data.gov.sg, licence to confirm, D-08). The data is imported by a versioned script and managed in the admin portal, with future and closed stations marked by `opened_on` and `closed_on`. Transport type is generic (`mrt`, `lrt`, `bus`, …) per country.

## 14. Known limitations / open questions
- Myanmar word segmentation is not supported by PostgreSQL full-text search. Trigram matching is the MVP approach, with evaluation planned.
- Postal-code geocoding source (OneMap, licence and terms to confirm, D-08).
