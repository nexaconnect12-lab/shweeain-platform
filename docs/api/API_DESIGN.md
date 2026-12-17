# API Design Standards

Status: **Approved by owner 2026-12-16 (Phase 01).** Applies to every HTTP API behind the YARP gateway. Each service publishes an OpenAPI 3.1 document generated from code; the documents are the contract and are checked in CI from Phase 03.

## 1. Style

- Resource-oriented REST over HTTPS, JSON (`application/json; charset=utf-8`). Real-time messaging uses SignalR (Phase 17).
- URL form: `/{service}/v{major}/{resources}` e.g. `/search/v1/listings`, `/listings/v1/listings/{id}/repost`.
- Plural nouns, kebab-case paths, camelCase JSON fields, enum values snake_case strings.
- Commands that are not CRUD use a sub-resource verb with `POST`: `/repost`, `/pause`, `/resume`, `/mark-rented`, `/confirm-availability`.
- `GET` is used for search with filters in the query string; `POST /search/v1/listings:query` with the same `SearchFilter` body is also accepted for long filters (both forms tested to give identical results).

## 2. Versioning

- Major version in the path. Additive changes (new optional fields, new endpoints, new enum values documented as "clients must tolerate unknown values") do not change the version.
- A breaking change ships as `v2` alongside `v1`; `v1` gets a `Deprecation` and `Sunset` header and stays for at least 6 months or 2 mobile releases, whichever is longer (old app versions stay in use).

## 3. Requests

| Topic | Rule |
|---|---|
| Auth | `Authorization: Bearer <access token>` from Keycloak. Public endpoints (search, listing detail) accept anonymous calls |
| Language | `Accept-Language: my, en`. Responses localise messages and labels; data fields carry both languages where stored |
| Correlation | `X-Correlation-Id` accepted or generated at the gateway; returned on every response and propagated to events |
| Idempotency | `Idempotency-Key` header **required** on create, publish, repost and message-send commands; stored 24 h; a replay returns the original response |
| Concurrency | Aggregate `version` returned as `ETag`; updates require `If-Match`; mismatch → `412` |
| Time | ISO 8601 UTC with `Z`; dates as `YYYY-MM-DD` in the country's time zone |
| Money | Responses: `{ "amount": "850.00", "currency": "SGD" }` — amount as a string to avoid float loss. Requests accept a string or a JSON number. A price always carries `basis` and `period` (`monthly` in the MVP) |
| Unknown | Fields that can be unknown are returned as `"unknown"` (enum) or `{ "status": "unknown" }`; never omitted, never `0`/`false` |

## 4. Responses

- Collections: `{ "items": [...], "page": { "size": 20, "nextCursor": "…" }, "meta": { … } }`. No total count on search pages; use the count endpoint.
- Errors: RFC 9457 Problem Details, with a stable `type` URI, localised `title`, `errors` for field validation, and `correlationId`.

```json
{
  "type": "https://api.shweeain.example/problems/repost-cooldown",
  "title": "This ad can be reposted after 17 Dec 2026, 14:05",
  "status": 409,
  "code": "listing.repost_cooldown",
  "retryAfter": "2026-12-17T06:05:00Z",
  "correlationId": "…"
}
```

(The domain shown is a placeholder; real domains come from configuration — D-03.)

| Status | Use |
|---|---|
| 400 | Validation (incl. unknown fields) |
| 401 / 403 | Not authenticated / not permitted |
| 404 | Never existed, draft, or not visible to the caller (no leak of private listings) |
| 410 | Public listing that was published but is now rented, expired, archived or removed. Small public body only: "no longer available" plus links to similar searches (same area or stations); no other details. Web pages send `410` too, so search engines drop them (FR-WEB-03) |
| 409 | Domain rule conflict (cooldown, invalid state transition, duplicate live listing, occupancy cap exceeded, stale search cursor) |
| 412 | ETag mismatch |
| 422 | Not used — domain conflicts are 409, validation 400 |
| 429 | Rate limited, with `Retry-After` |

## 5. Rate limiting (gateway, configurable)

| Caller | Default |
|---|---|
| Anonymous search | 60 req/min per IP |
| Location lookups (/location/v1/postal-codes) | 30 req/min per IP anonymous, 60 per user; required before real postal data is imported (K-25) |
| Signed-in search | 120 req/min per user |
| Publish / repost | 20/hour per user |
| Messages | 30/min per user, new conversations 20/day for new accounts |
| Auth endpoints | Keycloak brute-force detection |

## 6. Initial endpoint map (MVP)

| Service | Endpoints (abridged) | Phase |
|---|---|---|
| Search | `GET /search/v1/listings`, `GET …/listings/count`, `GET …/transit/stations`, `GET …/transit/lines`, `GET …/areas/autocomplete` | 07–09 |
| Listings | `POST /listings/v1/drafts`, `PATCH …/drafts/{id}`, `POST …/drafts/{id}/publish`, `GET …/listings/{id}` (public detail), `GET …/me/listings`, `POST …/listings/{id}/{repost|pause|resume|mark-rented|confirm-availability}` | 06 (`GET …/listings/{id}` only, built), 13–14 |
| Location | `GET /location/v1/postal-codes/{code}`, `GET …/countries/{code}` | 05 |
| Media | `POST /media/v1/uploads` (pre-signed URL), `POST …/uploads/{id}/complete` | 13 |
| Profile | `GET/PATCH /profile/v1/me`, `POST …/me/advertiser`, `POST …/me/contact-channels/{id}/verify`, `POST …/blocks` | 11–12 |
| Alerts | `GET/POST/DELETE /alerts/v1/saved-searches` | 16 |
| Wanted | `/wanted/v1/requests`, `/wanted/v1/roommates` | 15 |
| Messaging | `/messaging/v1/conversations`, SignalR hub `/messaging/hub` | 17 |
| Moderation | `POST /moderation/v1/reports`; admin endpoints under `/admin/v1/...` (admin client only) | 20 |

## 7. Public listing detail and privacy

The public listing response never contains: unit number (unless opted in), exact coordinates (block-level only), email, phone, or Keycloak IDs. Contact channels are revealed by a separate, authenticated, rate-limited call (`POST …/listings/{id}/contact-reveal`) that is logged — this limits scraping (THREAT_MODEL T-05).

Phase 06 implementation (`GET /listings/v1/listings/{id}`, anonymous): 200 with the public projection for active listings whose validity has not ended; 404 `listing.not_found` for unknown IDs, drafts, listings under review, rejected and paused listings; 410 `listing.no_longer_available` for rented, expired, archived and removed listings (and active ones past `expires_at` before the expiry job runs). The projection has no advertiser ID, review flags or removal reason; the location is the block/building point (`precision: "building"`) with block, street, building and postal code; `contactChannels` lists only the channel types (for example `in_app_chat`), never the details. Unknown values are `null`.

## 8. Search API as built (Phases 07–08)

| Endpoint | Body / query | Responses |
|---|---|---|
| `POST /search/v1/listings` | Body: `SearchFilter` v1 (`SEARCH_FILTER_SPECIFICATION.md` §2), `application/json`, max 16 KiB. Query: `pageSize` (1–50, default 20), `cursor` (opaque, from `nextCursor`) | 200 `{ items, nextCursor, sort, asOf, suggestions: [] }`; 400 `search.invalid_filter` with `errors` per field (unknown fields, wrong types, values outside the enumerations, rules of §4); 400 `search.invalid_cursor` (tampered, or issued for another filter or sort); 409 `search.stale_cursor` (older than `Search:CursorMaxAgeMinutes`); 413 `search.filter_too_large`; 415 `search.json_required` |
| `POST /search/v1/listings/count` | Body: `SearchFilter` v1 | 200 `{ count }`; same 400/413/415 |
| `GET /search/v1/transit/stations` (Phase 08) | Query: `q` (1–40 characters, required), `country` (default `Search:DefaultCountryCode`), `limit` (1–20, default 10) | 200 `{ items: [{ stationId, name {my, en}, lines [{ lineCode, stationCode, colour }], interchange }] }`, open stations only, ordered: exact code, code prefix, English-name prefix, then English/Myanmar name similarity; 400 `search.invalid_query` |
| `GET /search/v1/transit/lines` (Phase 08) | Query: `country` | 200 `{ items: [{ code, transportType, colour, name {my, en} }] }` in line order; 400 `search.invalid_query` |

- Anonymous, rate-limited per IP (the transit endpoints share the search limit). Result items carry no advertiser ID, address, postal code or coordinates. Money is the string form of §3; `score` (4 decimals, as a string) is present only for `best_match`.
- Phase 08: each item has `nearestStation { stationId, name {my, en}, codes[], lineColours[], distanceM, straightLine: true }` or `null` — among the selected stations when stations or lines are filtered, otherwise the nearest open station within 2 km. Location inputs (`location.*`, `SEARCH_FILTER_SPECIFICATION.md` §3.1) and `sort = nearest_mrt` work; unknown or not-open stations, unknown lines and areas, and unknown postal codes give 400 `search.invalid_filter` with the field. `excludeViewed = true` is still rejected until Phase 11; nothing is silently ignored.
- Deviation from §1 and the Search row of §6: the filter travels in a `POST` body to `/search/v1/listings` (not `GET` with a query string or `POST …:query`), so a saved search and a request use the same JSON. The `GET` query-string form for shareable links is tracked in K-36.
