# Search Filter Specification

Status: **Approved by owner 2026-12-16 (Phase 01).** Normative for the Search API (Phase 07–09), saved-search reverse matching (Phase 16) and Room Wanted matching (Phase 15). Read with `SEARCH_ENGINE_DESIGN.md` and `DATABASE_DESIGN.md` §4.

The key words MUST, MUST NOT and MAY are normative.

## 1. General semantics

| # | Rule |
|---|---|
| G-1 | A filter that is absent, `null` or an empty list is **not applied**. |
| G-2 | Values inside one list filter combine with **OR** (`stations`, `lines`, `roomTypes`, `propertyTypes`, `arrangements`, `advertiserTypes`). |
| G-3 | `requiredAmenities` combine with **AND**. |
| G-4 | Different filters combine with **AND** — except the location inputs, which together form one location filter combined with **OR** (§3.1). |
| G-5 | A listing whose value for a filtered attribute is `unknown` MUST NOT match that filter — for positive (`cooking = full`) and negative (`smoking = not_allowed`) filters alike. |
| G-6 | Ranges are **inclusive** at both ends. |
| G-7 | The engine MUST NOT relax, widen or drop any filter. On zero results it MAY return `suggestions[]` describing a relaxation and its result count. |
| G-8 | Each listing appears **at most once** per result set and across pages of one query. |
| G-9 | Only active, visible listings are searchable (enforced by the read model, `DATABASE_DESIGN.md` §4). Listings of advertisers the caller has blocked are excluded for that caller, using `search.user_block` (replicated from Profile events; no query-time call to Profile). |
| G-10 | Results are deterministic: same filter + same data + same sort → same order. Final tie-breaker is `listing_id`. |

## 2. Filter object (`SearchFilter` v1)

Used in `POST /search/v1/listings`, `GET` query string form, saved searches and wanted-request matching. Unknown fields are rejected with `400` (no silent ignoring of typos).

```json
{
  "filterVersion": 1,
  "country": "SG",
  "location": {
    "stations": [101, 245],
    "lines": ["CCL"],
    "maxDistanceM": 800,
    "areas": [12],
    "postalCode": "560123",
    "point": { "lat": 1.35, "lng": 103.85, "radiusM": 1000 },
    "viewport": { "south": 1.30, "west": 103.80, "north": 1.36, "east": 103.88 }
  },
  "price": { "basis": "per_room", "min": 700, "max": 1200 },
  "maxDeposit": 1200,
  "noDeposit": false,
  "noAgentFee": true,
  "utilitiesIncluded": true,
  "maxMoveInTotal": 2500,
  "roomTypes": ["master", "common"],
  "arrangements": ["whole_room"],
  "propertyTypes": ["hdb", "condo"],
  "bathroomTypes": ["attached"],
  "furnishing": ["full", "partial"],
  "bedTypes": [],
  "groupSize": 2,
  "maxSharing": 2,
  "cooking": ["full", "light"],
  "smoking": ["not_allowed"],
  "visitors": [],
  "pets": [],
  "ownerStaying": null,
  "forGender": null,
  "couplesWelcome": null,
  "availability": { "moveIn": "2027-01-15", "flexibleDays": 14, "leaseMonths": 12 },
  "recentlyConfirmedDays": 7,
  "requiredAmenities": [3, 8],
  "advertiserTypes": ["owner", "authorised_tenant"],
  "contactVerified": true,
  "hasPhotos": true,
  "keywords": "near NTU",
  "excludeViewed": false,
  "sort": "best_match"
}
```

## 3. Filter-by-filter semantics

### 3.1 Location (FR-SRCH-01…04)

| Filter | Predicate | Notes |
|---|---|---|
| `stations` and/or `lines` | Listing has a row in `listing_station_distance` for any station in `stations ∪ stationsOf(lines)` with `distance_m ≤ maxDistanceM` | OR; interchange matched once. See `MRT_SEARCH_DESIGN.md` |
| `maxDistanceM` | One of 250, 500, 800, 1000, 1500, 2000, or absent = "any" (up to the precomputed max, 2 000 m) | Only valid with stations or lines. Default when stations are given: 1 000 m |
| `areas` | `area_id = ANY(areas ∪ descendants)` | OR |
| `postalCode` | Resolved to a point; then `point` semantics with default radius 1 000 m | 400 field error if the postal code is unknown. Radius `Search:Location:PostalCodeRadiusMeters` |
| `point` | `ST_DWithin(location, point, radiusM)` | `radiusM` 150–5 000 (`MinPointRadiusMeters`, at least the public point cell, K-42) `point.postalCode` (3–12 letters or digits) is only the name of the point, kept with a saved search; it filters nothing (2026-12-28). Never finds landed houses, shophouses and other property (K-229). App and website search near a postal code this way: the point comes from `POST /location/v1/search-points` |
| `viewport` | `property_type IN ('hdb', 'condo', 'apartment') AND location && ST_MakeEnvelope(...)` | Map view only. Min and max span configurable (T-31). Never finds landed houses, shophouses and other property, in results, count and alerts: their ads name only the town (ADR-0034, K-228) |

**Ads that name only the town (2027-01-02, ADR-0034, K-228, K-229).** Landed houses, shophouses and other property have no position in an answer, and no search measures anything to them:
- `viewport`, `point` and `postalCode` never find them. Together with stations or areas (OR) they are found by the station or area alone.
- `stations` and `lines` find them within `DefaultStationDistanceMeters` (1 000 m) or not at all: a smaller `maxDistanceM` leaves them out, a larger one adds none. Otherwise trying the distances would give a ring around each station.
- `nearestStation` is always their nearest station of all, also when others were chosen, with `distanceM: null`; `distanceFromPointM` is `null`.
- `nearest_mrt` and `nearest_point` put them last; the proximity of `best_match` is always 0.5 for them (the answer contains the score, and the cursor can be read).
- Count, saved-search alerts and Room Wanted matching use the same rule.

**Approximate public point (Phase 21, owner decision 2026-12-21, K-33/K-42).** `location` in the read model is never the building point: the indexer stores the centre of a fixed grid cell of `SearchIndexer:PublicPointCellMeters` (default 150 m; see `PublicPointGrid`). Every location predicate above, station distances, proximity and `nearest_mrt` are measured from that centre, so two listings in one cell are indistinguishable and no query narrows a listing below its cell. `MinPointRadiusMeters` must be at least the cell size (Search.Api readiness check `search-public-point-grid`). A station distance near the `maxDistanceM` boundary is decided on the cell centre (up to about 106 m from the building for 150 m cells); this is intended.

If several location inputs are given (e.g. stations **and** areas), they combine with **OR**: a listing matches if it is near any selected station or line, **or** in any selected area, **or** within the postal-code or point radius (decision Q-6, 2026-12-16). The location filter as a whole is then combined with all other filters by AND. Exception: `viewport` (map view) always narrows with AND, because it describes what is on screen. When stations are part of an OR with areas, the nearest-station fields are filled only for listings matched through a station.

### 3.2 Price and costs (FR-SRCH-05)

| Filter | Predicate | Unknown handling |
|---|---|---|
| `price.basis` + `min`/`max` | `price_basis = basis AND price_amount BETWEEN min AND max` | Price and basis are mandatory at publish, never unknown |
| `price` without `basis` | **Rejected (400)**. Comparing prices across bases is meaningless | — |
| `maxDeposit` | `deposit_status = 'none' OR (deposit_status = 'required' AND deposit_amount ≤ maxDeposit)` | When the advertiser gives months only, the indexer derives `deposit_amount = months × monthly price` and sets `deposit_amount_derived = true` (shown on the card as "≈ 1 month, about S$X"). `unknown` does not match |
| `noDeposit = true` | `deposit_status = 'none'` | `unknown` excluded |
| `noAgentFee = true` | `agent_fee_status = 'none'` | `unknown` excluded |
| `utilitiesIncluded = true` | `utilities_status = 'included'` | `unknown` excluded |
| `maxMoveInTotal` | `cost_estimate_complete AND est_move_in_total ≤ value` | Incomplete estimates excluded; the UI states this |

All prices carry a `price_period`; in the MVP it is always `monthly` (DOMAIN_MODEL, `Price`). `est_move_in_total` = first month's rent + deposit (stated or derived) + agent fee + known upfront charges, computed by the indexer. There is no cross-basis conversion.

### 3.3 Room and property (FR-SRCH-06)

`roomTypes` → `room_types && :roomTypes` (any room in the offer matches). `arrangements`, `propertyTypes`, `bathroomTypes`, `furnishing`, `bedTypes` → `= ANY(...)`. Selecting a value never matches `unknown` (G-5); there is no "include unknown" option in v1.

### 3.4 Occupancy (FR-SRCH-07)

| Filter | Predicate |
|---|---|
| `groupSize` (1–8) | `available_spaces ≥ groupSize` (unknown excluded) |
| `maxSharing` (1–8) | `max_occupancy ≤ maxSharing` (unknown excluded) |

### 3.5 House rules (FR-SRCH-08)

`cooking` ∈ {`full`, `light`, `none`}; `smoking`, `visitors`, `pets` ∈ {`allowed`, `restricted`, `not_allowed`}; `ownerStaying` ∈ {`yes`, `no`}. Each is `= ANY(:values)`. A listing with `unknown` never matches.

`forGender` ∈ {`male`, `female`}: whom the room must be open to. Predicate: `for_gender IN (:value, 'both')`; `unknown` never matches (K-216).

`couplesWelcome` = `true`: only ads that say couples are welcome. Predicate: `couples = 'yes'`; `unknown` never matches. `false` is the same as no filter.

### 3.6 Availability (FR-SRCH-09)

| Filter | Predicate |
|---|---|
| `moveIn` only | `available_from ≤ moveIn` |
| `moveIn` + `flexibleDays` | `available_from ≤ moveIn + flexibleDays` |
| "Immediate" (UI shortcut) | `moveIn = today` in the country's time zone |
| `leaseMonths` | `(min_lease_months IS NULL OR min_lease_months ≤ leaseMonths) AND (max_lease_months IS NULL OR max_lease_months ≥ leaseMonths)` — **exception to G-5, see below** |
| `recentlyConfirmedDays` | `availability_confirmed_at ≥ now() − days` |

Exception: unknown minimum or maximum lease is treated as "no constraint" because most advertisers state none; the result card shows "lease terms not stated". This exception is explicit, listed here, and covered by a test. Owner review requested (open question Q-1).

### 3.7 Amenities (FR-SRCH-10)

`requiredAmenities` → `amenity_ids @> :ids` (AND). Amenity IDs come from reference data; inactive IDs are rejected.

### 3.8 Advertiser and trust (FR-SRCH-11)

`advertiserTypes` (OR), `contactVerified = true` (the ad offers a contact the advertiser confirmed with a code and shows, K-79; not offered in app and website until codes can be sent, D-09), `hasPhotos = true` (`photo_count > 0`). `excludeViewed` requires sign-in and excludes listings in `search.user_viewed` for the caller (written by the listing-detail endpoint; capped and expiring, `DATABASE_DESIGN.md` §4). Blocked advertisers are always excluded for the caller (G-9).

### 3.9 Keywords

`keywords` (max 100 characters) is split into words at spaces, commas, brackets, quotes and Myanmar punctuation (`KeywordWords`). **Every word** must fit, each in the title, the name of the listing's town (not the region above it) or the name of an open station within `DefaultStationDistanceMeters` (1 km, straight line). A word in Latin letters fits by full text (`plainto_tsquery('english', :word)`, no operators) or, from 5 letters on, by similarity to a whole word (`<<%`, at least `Search:KeywordSimilarity`, 0.5) for typing mistakes; similarity to a part of a word would find Commonwealth for "common". A word in another script (Myanmar) must appear exactly: similar letters make other words there ("အမျိုးသား" and "အမျိုးသမီး"). English words without a meaning of their own ("the") narrow nothing. Keywords **narrow** results (AND with all other filters). They never replace structured filters, and they search title and area names only, not free-text descriptions (structured-first principle).

## 4. Validation

| Rule | Response |
|---|---|
| Unknown field, wrong type, value outside enumerations | `400` problem details listing each invalid field |
| `min > max` | `400` |
| More than 30 stations, 10 lines, 20 areas | `400` (limits configurable) |
| `maxDistanceM` without stations or lines | `400` |
| `price` without `basis` | `400` |
| Inactive station or amenity ID | `400` (stations: unknown, future or closed on the local date; amenities: not yet, K-38) |
| Filter version newer than the server | `400` with supported versions |

## 5. Sorting (FR-SRCH-12)

| `sort` | Order | Notes |
|---|---|---|
| `best_match` (default) | Score desc (`SEARCH_RANKING.md`) | |
| `price_asc` / `price_desc` | `price_amount` | **Requires `price.basis`** (400 otherwise, same as the price filter). The UI pre-selects the basis most common in the current results |
| `lowest_move_in` | `est_move_in_total` asc | Incomplete estimates last |
| `nearest_mrt` | nearest matching station distance asc | Requires stations or lines |
| `nearest_point` | distance to `location.point` asc | Requires `location.point` (400 otherwise). Measured from the listing's public grid cell, in steps of `Search:Location:PointDistanceStepMeters` (100 m); results carry it as `distanceFromPointM`, `null` without a point (2026-12-28) |
| `latest` | `published_at` desc (repost counts as publish) | |
| `recently_updated` | `updated_at` desc | |
| `earliest_available` | `available_from` asc | |
| `fewest_occupants` | `current_occupants` asc | Unknown last |
| `recently_confirmed` | `availability_confirmed_at` desc | Null last |

Every sort ends with `listing_id` as tie-breaker (G-10).

## 6. Pagination and count (FR-SRCH-13)

- Page size 20 (max 50). Keyset cursor: opaque, signed, encodes `(sort values…, listing_id, filterHash)`. A cursor used with a different filter is rejected.
- `best_match` pages use a fixed reference time: the first page sets `asOf = now()`, the cursor carries `asOf` together with the last score and `listing_id`, and every later page computes freshness against that same `asOf`. Without this, scores decay between requests and a listing from page 1 could reappear on page 2.
- Guarantee, stated precisely: if no listing's data changes between page requests, pages never skip or repeat a listing. If a listing's **data** changes in between (repost, edit, confirmation), its sort value moves: it may be skipped, or — when its value drops past the cursor — returned again. Clients therefore MUST de-duplicate by `listingId` across pages, so the user never sees a repeat. Server-side tests assert zero repeats on unchanged data; load tests assert zero duplicates in what the client shows (NFR-PERF-06). The same applies to every sort, not only best match.
- Best-match cursors also carry the `score_generation` (`SEARCH_RANKING.md` §4); an outdated cursor returns `409` with problem code `search.stale_cursor` and the client reloads from page 1.
- `GET /search/v1/listings/count` applies identical predicates without sorting. It MAY be cached for 30 s by normalised filter hash. For signed-in callers who have blocks or use `excludeViewed`, the cache key also includes the user ID.

### 6.1 As built (Phase 07)

- Implemented: §3.2–§3.9, §4, §5 (all sorts except `nearest_mrt`), §6. Location (§3.1) and `nearest_mrt` followed in Phase 08 (§6.2); `excludeViewed` is refused until Phase 11.
- Room filters (bathroom, furnishing, bed, room type) match when **any** room of the offer matches (owner decision; closes that part of K-32).
- The move-in estimate is `complete` only when deposit and agent fee are known (`none` or an amount); `maxMoveInTotal` never matches an incomplete estimate. A deposit stated in months is filtered as months × price.
- `recentlyConfirmedDays = n` matches `availability_confirmed_at >= asOf − n days` (inclusive).
- Rows past `expires_at` never match, even before the expiry job removes them.
- The filter is sent as a JSON body: `POST /search/v1/listings` and `POST /search/v1/listings/count` (API_DESIGN §8; GET form is K-36). Unknown fields and wrong types are refused, never ignored. Error messages never echo the submitted value. Keywords: at most `Search:MaxKeywordLength` characters, no control characters.
- The cursor is HMAC-signed and bound to the normalised filter (hash), sort and `asOf`; amounts are normalised so `700` and `700.00` give the same filter.
- Amenity IDs are not checked against the Reference catalogue (an unknown ID simply matches nothing); inactive amenities stay on indexed rows until the listing changes (K-38).
- Limits: `Search:SearchRequestsPerMinute` / `CountRequestsPerMinute` per client IP (429), `Search:StatementTimeoutMilliseconds` per query (503 `search.timeout`).
- `suggestions` is always an empty list until Phase 10 (§7).

### 6.2 As built (Phase 08)

- §3.1 implemented. `maxDistanceM` defaults to `Search:Location:DefaultStationDistanceMeters` (1 000) when stations or lines are given; the "absent = any" reading above is not used. Allowed values `DistanceOptionsMeters`, none above `MaxStationDistanceMeters` (validated at startup).
- Limits (`Search:Location`): stations, lines and areas are counted **before** duplicates are removed; line codes are 2–4 letters (upper-cased); point radius `MinPointRadiusMeters`–`MaxPointRadiusMeters`; viewport between `MinViewportSpanDegrees` and `MaxViewportSpanDegrees` on each axis; an empty `location` object is an error.
- Unknown or not-open stations, unknown lines, unknown areas and unknown postal codes → 400 with the field (`location.stations` …). Station distances compare whole metres (inclusive); circles compare the exact distance; the viewport is `&&` on geography and leaves out ads that show no position (2027-01-02, K-228).
- `nearest_mrt` requires stations or lines; with an OR of areas or circles, listings matched without a selected station sort last; their `nearestStation` is the nearest open station within 2 km, or `null` (2026-12-25). Ties break by `listing_id`.
- Normalisation (before the filter hash): stations and areas de-duplicated and sorted, lines upper-cased, postal code without spaces and upper-cased, default `maxDistanceM` filled in.

## 7. Empty results (FR-SRCH-15)

When the result is empty, the API returns up to 3 `suggestions`, each a concrete single-filter relaxation evaluated with a count, e.g. `{ "change": "maxDistanceM", "to": 1000, "resultCount": 12 }`. The query itself is unchanged (G-7).

## 8. Traceability to mandatory search scenarios

The 25 mandatory search scenarios (master instructions §34) are not yet stored in the repository (D-01). Once the master instructions are saved, each scenario is mapped to the rules above in `docs/testing/ACCEPTANCE_TESTS.md`, and each rule here gets at least one automated test in Phase 07–08.

## 9. Open questions for the owner

| ID | Question | Proposal |
|---|---|---|
| Q-1 | Unknown lease terms: treat as "no constraint" (§3.6)? | Yes, with a visible label |
| Q-2 | Offer an "include listings with unknown values" toggle? | Not in v1; revisit with usage data |
| Q-3 | Default MRT distance when the user selects stations | 1 000 m |
| Q-6 | Stations and areas together: AND or OR? | **Decided 2026-12-16: OR** (owner applied review fix R-09) |

Price fields in requests accept JSON numbers or strings (`850` or `"850.00"`); responses always use the string money form (`API_DESIGN.md` §3).
