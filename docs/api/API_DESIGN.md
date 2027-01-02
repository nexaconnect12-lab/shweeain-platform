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
| Compression | The gateway compresses JSON (Brotli or gzip) when the client accepts it; photos and exports are sent as they are |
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
| Location lookups (/location/v1/postal-codes) | Signed-in members only: 20 a minute and 200 a day per member (`ListingRateLimits:PostalLookups*`); 503 `location.address_service_unavailable` when OneMap does not answer or the shared daily limit on new addresses is reached (`Location:OneMap:SearchesPerDay`, 500; stored codes keep working; ADR-0029)  |
| Search points (/location/v1/search-points) | Without sign-in: 20 a minute and 200 a day per address (`ListingRateLimits:SearchPointsPerMinute`, `SearchPointsPerDay`; each website visitor counts by their own address, K-85). Searches may use 40% of the shared daily limit on new addresses (`Location:OneMap:SearchersPercent`), the rest stays for ads |
| Ad pages (`GET /listings/v1/listings/{id}`) | 120 a minute and 3,000 a day per member, else per address (IPv6 per /64): `ListingRateLimits:DetailsPerMinute`, `DetailsPerDay`; each website visitor counts by their own address (K-87) |
| Photos (`GET /media/v1/photos/{id}/{variant}`) | 1,200 a minute per member, else per address (IPv6 per /64, as for every limit by address): `ListingRateLimits:PhotosPerMinute` |
| Sitemap pages | 20 a minute per address (`Search:SitemapRequestsPerMinute`); reused for `Search:SitemapCacheSeconds` (300) |
| Signed-in search | 120 req/min per user |
| Publish / repost | 20/hour per user |
| Messages | 30/min per user, new conversations 20/day for new accounts |
| Auth endpoints | Keycloak brute-force detection |

## 6. Initial endpoint map (MVP)

| Service | Endpoints (abridged) | Phase |
|---|---|---|
| Search | `GET /search/v1/listings`, `GET …/listings/count`, `GET …/transit/stations`, `GET …/transit/lines`, `GET …/areas` | 07–09 |
| Listings | `GET/POST /listings/v1/drafts`, `GET/PUT/DELETE …/drafts/{id}`, `POST …/drafts/{id}/check`, `POST …/drafts/{id}/publish` (built, §10), `GET …/listings/{id}` (public detail), `GET/PUT/DELETE …/my-listings[/{id}]`, `POST …/my-listings/{id}/{pause|resume|mark-rented|confirm-availability|archive|resubmit|repost}`, `GET …/my-listings/{id}/{history|stats}`, `POST …/listings/{id}/shares` (built, §11; replaces the planned `…/me/listings`) | 06 (`GET …/listings/{id}` only, built), 13–14 (built) |
| Location | `GET /location/v1/postal-codes/{code}`, `GET …/countries/{code}` | 05 |
| Media | `POST /media/v1/photos` (image body through the API, ADR-0013; replaces the planned pre-signed uploads), `GET …/photos/{id}/{variant}`, `DELETE …/photos/{id}` (built, §10) | 13 |
| Profile | `GET/PATCH /profile/v1/me`, `…/me/blocks`, `…/me/deletion`, `…/me/sessions/revoke` (built, Phase 11, §9); `POST …/me/advertiser`, `POST …/me/contact-channels/{id}/verify` | 11–12 |
| Saved & alerts | `GET /search/v1/saved-listings[/ids]`, `PUT/DELETE …/saved-listings/{id}`, `GET/POST /search/v1/saved-searches`, `PATCH/DELETE …/saved-searches/{id}`, `GET /search/v1/listings/{id}/wanted-matches` (built, §13; in Search.Api, ADR-0016, replacing the planned `/alerts/v1`) | 16 (built) |
| Notifications | `GET /notifications/v1/inbox[/unread-count]`, `POST …/inbox/{id}/read`, `POST …/inbox/read-all`, `GET/PUT …/preferences`, `PUT …/devices`, `POST …/devices/unregister` (built, §14; in Core.Api until Messaging.Api exists) | 16 (built) |
| Wanted | `GET /wanted/v1/lifestyle-options`, `GET /wanted/v1/requests[/{id}]`, `GET …/requests/batch?ids=` (Phase 16; replaces `…/requests/matching`), `GET/POST/PUT/DELETE …/my-requests[/{id}]`, `POST …/my-requests/{id}/{pause|resume|mark-found|archive|resubmit|repost}`; moderation under `/moderation/v1/wanted` (built, §12; roommate ads are kinds of request, so there is no separate `/roommates`) | 15 (built) |
| Messaging | `GET/POST /messaging/v1/conversations`, `GET …/unread-count`, `GET/POST …/conversations/{id}/messages`, `POST …/conversations/{id}/{read|hide|block|report}`, `POST …/listings/{id}/contact`, SignalR hub `/messaging/v1/hub` (built, §15; in Core.Api, ADR-0017) | 17 (built) |
| Moderation and admin | `/admin/v1/...` on Core.Api, admin-portal tokens with MFA only, never through the gateway; member reports `POST /reports/v1/listings\|wanted/{id}` (built, Phase 20, §16) | 20 |

## 7. Public listing detail and privacy

The public listing response never contains: unit number (unless opted in), exact coordinates (block-level only), email, phone, or Keycloak IDs. Contact channels are revealed by a separate, authenticated, rate-limited call (`POST …/listings/{id}/contact-reveal`) that is logged — this limits scraping (THREAT_MODEL T-05).

`houseRules.forGender` is `male`, `female`, `both` or `unknown`; the draft field is `offer.forGender` (optional, K-216). Search results carry it in `houseRules.forGender` too, and the filter `forGender` takes `male` or `female`.

`houseRules.couples` is `yes`, `no` or `unknown`; `houseRules.aircon` is `any_time`, `limited_hours` or `unknown`; `floorLevel` is `low`, `middle`, `high` or `unknown` (never the exact floor, which is part of the private unit number). Draft fields, all optional: `offer.couples`, `offer.aircon`, `offer.floor` (K-207). Search results do not carry them; the filter `couplesWelcome: true` finds ads that say `yes`.

Phase 06 implementation (`GET /listings/v1/listings/{id}`, anonymous): 200 with the public projection for active listings whose validity has not ended; 404 `listing.not_found` for unknown IDs, drafts, listings under review, rejected and paused listings; 410 `listing.no_longer_available` for rented, expired, archived and removed listings (and active ones past `expires_at` before the expiry job runs); for rented and expired ones the problem also has `areaId`, the town, so the website can offer other rooms there. The projection has no advertiser ID, review flags or removal reason; `contactChannels` lists only the channel types (for example `in_app_chat`), never the details. Unknown values are `null`.

`GET /listings/v1/amenities` (anonymous, `Cache-Control: public, max-age=` `Reference:CacheSeconds`): 200 `{ groups: [{ key, name: { en, my }, amenities: [{ id, name: { en, my }, active }] }] }` in display order. Hidden amenities (`active: false`) are listed so ads that carry them stay readable; they are not offered. An ad's `amenityIds` holds only what the advertiser ticked: anything else is "not stated". The draft check names an amenity that is unknown or hidden as `listing.amenities_invalid` on `offer.amenityIds`.

`GET /listings/v1/limits` (anonymous, `Cache-Control: public, max-age=` `AdRules:RefreshSeconds`): 200 `{ maxPhotos }`, the photos one ad may have now (ADR-0023). A draft may hold up to 30 photo IDs; more than `maxPhotos` is the check problem `listing.photos_invalid` on `photoIds`. An edit may keep the photos an ad has, but not go above the limit with new ones.

`GET /profile/v1/app-versions` (2026-12-29, anonymous, `Cache-Control: public, max-age=` `AppVersions:CacheSeconds`, 300): 200 `{ android: { newestBuild, oldestBuild }, ios: { … } }` (`ios` since 2026-12-31), build numbers, 0 = nothing to say. `oldestBuild` is never above `newestBuild`, whatever the settings say: a version that the store does not have would lock everybody out. The app sends no version and no token.

Phase 19 (K-70, data minimisation): the address is `{ street, building, town }` only. For `landed`, `shophouse` and `other` street and building are `null` and `town { my, en }` (or `null` when not known) stands for them; for other types `town` is `null` (K-33, 2026-12-28). Block, postal code and the map point are no longer public (Phase 21, K-33/K-42: the public detail carries no coordinates at all, neither exact nor approximate; the advertiser's own My Ads and draft views keep the exact address) (the website indexes these pages); they will come with the contact step. The nearest MRT for a listing comes from search results.

## 8. Search API as built (Phases 07–08)

| Endpoint | Body / query | Responses |
|---|---|---|
| `POST /search/v1/listings` | Body: `SearchFilter` v1 (`SEARCH_FILTER_SPECIFICATION.md` §2), `application/json`, max 16 KiB. Query: `pageSize` (1–50, default 20), `cursor` (opaque, from `nextCursor`), `counted` (default true; `false` for a page that searches by itself, so it stays out of the statistics, ADR-0024) | 200 `{ items, nextCursor, sort, asOf, suggestions: [] }`; 400 `search.invalid_filter` with `errors` per field (unknown fields, wrong types, values outside the enumerations, rules of §4); 400 `search.invalid_cursor` (tampered, or issued for another filter or sort); 409 `search.stale_cursor` (older than `Search:CursorMaxAgeMinutes`); 413 `search.filter_too_large`; 415 `search.json_required` |
| `GET /search/v1/listings/{listingId}` (2026-12-29) | - | 200 one result item with its nearest station (the picture for shared links); 404 `search.listing_not_found` when search does not show it |
| `POST /search/v1/listings/count` | Body: `SearchFilter` v1 | 200 `{ count }`; same 400/413/415 |
| `POST /location/v1/search-points` (2026-12-28) | Body: `{ country, postalCode }`; `POST` so that the code is in no address or log | 200 `{ countryCode, postalCode, latitude, longitude }`, rounded to 3 decimals (about 110 m), nothing of the address; 400 `location.postal_code_invalid`, 404 `location.postal_code_not_found`, 503 `location.address_service_unavailable`, 429. Use the point as `location.point` with `sort = nearest_point` |
| `GET /search/v1/transit/stations` (Phase 08) | Query: `q` (1–40 characters, required), `country` (default `Search:DefaultCountryCode`), `limit` (1–20, default 10) | 200 `{ items: [{ stationId, name {my, en}, lines [{ lineCode, stationCode, colour }], interchange }] }`, open stations only, ordered: exact code, code prefix, English-name prefix, then English/Myanmar name similarity; 400 `search.invalid_query` |
| `GET /search/v1/areas` | Query: `country` | 200 `{ items: [{ areaId, type: region \| planning_area, parentId, name {my, en} }] }` by English name, cached like the lines; postal districts are left out; 400 `search.invalid_query` |
| `GET /search/v1/transit/lines` (Phase 08) | Query: `country` | 200 `{ items: [{ code, transportType, colour, name {my, en} }] }` in line order; 400 `search.invalid_query` |
| `GET /search/v1/transit/directory` (Phase 19) | Query: `country` | 200 `{ items: [...] }`: every station open today (Search time zone), same item shape as `/transit/stations`, ordered by English name; cached like the suggestions; 400 `search.invalid_query` |
| `GET /search/v1/sitemap/listings` (Phase 19) | Query: `country`, `page` (0 or more, default 0) | 200 `{ items: [{ listingId, updatedAt }], page, pageCount, pageSize }`: what search shows (country, not expired), by listing ID, `Search:SitemapPageSize` (default 10,000, at most 25,000, because the website writes two URLs per listing) per page; a page past the end is empty; 400 `search.invalid_query` |

- Anonymous, rate-limited per IP (the transit endpoints share the search limit). Result items carry no advertiser ID, address, postal code or coordinates. Phase 21 (K-33/K-42): distances, `nearest_mrt` order, proximity and point/postal circles are measured from each listing's approximate public point (centre of a 150 m grid cell), never the building; `location.point.radiusM` is at least `Search:Location:MinPointRadiusMeters` (150).
- Phase 21 (K-35): Search.Api connects to PostgreSQL as the read-only `shweeain_search_api`. Money is the string form of §3; `score` (4 decimals, as a string) is present only for `best_match`.
- Phase 22 (2027-01-02, ADR-0034): each item has `approximateLocation { lat, lng }`, the centre of its public grid cell (150 m), never the building; `null` for landed houses, shophouses and other property, whose ads name only the town. For the same reason `location.viewport` never finds these, in `/listings`, the count and saved-search alerts (K-228), nor do `location.point` and `location.postalCode`; their `nearestStation.distanceM` and `distanceFromPointM` are `null` everywhere, and `nearestStation` is their nearest of all stations (K-229). Clients must accept a station without a distance.
- Phase 08: each item has `nearestStation { stationId, name {my, en}, codes[], lineColours[], distanceM, straightLine: true, location {lat, lng} }` or `null` (`location` since 2027-01-02) — among the selected stations when stations or lines are filtered; for a listing that matched another way (area, postal code or point), and without a station filter, the nearest open station within 2 km. Location inputs (`location.*`, `SEARCH_FILTER_SPECIFICATION.md` §3.1) and `sort = nearest_mrt` work; unknown or not-open stations, unknown lines and areas, and unknown postal codes give 400 `search.invalid_filter` with the field. `excludeViewed = true` is still rejected (viewing history is not recorded yet, K-40); nothing is silently ignored.
- Deviation from §1 and the Search row of §6: the filter travels in a `POST` body to `/search/v1/listings` (not `GET` with a query string or `POST …:query`), so a saved search and a request use the same JSON. The `GET` query-string form for shareable links is tracked in K-36.

### 8.1 Mobile client notes (Phase 10)

- The app sends `Accept-Language: my, en;q=0.5` or `en, my;q=0.5` and every filter field only when set; with stations
  or lines it always sends `maxDistanceM` ("any" is the 2 km maximum). Price sorts are sent only with a price basis,
  `nearest_mrt` only with stations or lines.
- 409 `search.stale_cursor` → "The results changed" with a new search from page one; 404 and 410 on detail have their
  own pages; 429 shows a wait message and is never retried automatically.
- The detail endpoint returns money as numbers, not the strings of §3 (K-68).

### 8.2 Website notes (Phase 19)

- `apps/web` calls these APIs from its server only (ADR-0012), never from browsers, and caches the answers in
  memory with a hard expiry (`SHWEEAIN_CACHE_SECONDS`, station lists `SHWEEAIN_DIRECTORY_CACHE_SECONDS`, points of postal codes `SHWEEAIN_POSTAL_CACHE_SECONDS`). Each call names the
  visitor in `X-Forwarded-For` (`SHWEEAIN_TRUSTED_PROXY_HOPS`), so the rate limits count visitors, not the website (K-85).
  The website has its own limit in front (`SHWEEAIN_PAGES_PER_MINUTE`, `SHWEEAIN_BACKGROUND_PER_MINUTE`): 429 with `Retry-After`.
- Search pages carry the filter in the query string (`place` = words typed into the search bar, turned into a station, area, postal code or `q` on the server; `station`, `line`, `distance`, `basis`, `min`, `max`,
  `arrangement`, `type`, `room`, `cooking`, `amenity`, `area`, `postal`, `within`, `maxDeposit`, `bathroom`, `furnishing`, `bed`, `people`, `sharing`, `smoking`, `visitors`, `pets`, `ownerStaying`, `forGender`, `couples`, `advertiser`, `verified`, `photos`, `noAgentFee`, `moveIn`, `sort`, `cursor`) and turn it into `SearchFilter`
  v1; values the API would refuse are dropped, never guessed. 409 `search.stale_cursor` and 400 `search.invalid_cursor`
  offer a new search from page one; 429 shows a wait message.
- Deviation from the 410 row of §4: website listing pages answer **404** with `noindex` for listings the API reports
  as 410, because Next.js pages cannot send 410 (K-86). Search engines drop both.

## 9. Profile API as built (Phase 11)

All routes are in Core.Api under `/profile/v1/me`, need a Keycloak **access token** (`typ` `Bearer`, audience `shweeain-api`, `sub` a UUID) and permission `profile.manage` (realm role `user`). The account is always the token's subject; no route takes a user ID. The profile row is created on first use.

| Route | Body / result | Errors |
|---|---|---|
| `GET /` | 200 `{ displayName, language (my/en), appearance (system/light/dark), notifications { savedSearchAlerts, messages, listingReminders }, marketingConsent, marketingConsentAt, deletion { requestedAt, scheduledFor } or null, createdAt, updatedAt }` — no account ID, e-mail or role | 410 `profile.account_deleted` |
| `PATCH /` | Any subset of `displayName` (string or null), `language`, `appearance`, `notifications.*`, `marketingConsent`; at most 16 KB. Unknown fields and wrong types are errors, never ignored | 400 `profile.invalid_request` (field errors), `profile.display_name_invalid`, `profile.display_name_too_long` |
| `GET /terms` | 200 `{ requiredVersion (0 = none), acceptedVersion, acceptedAt }` (ADR-0031) | |
| `POST /terms` | Exactly `{ version }`, the version shown to the person → 200 as `GET /terms`; accepting again keeps the first time | 400 `profile.invalid_request`; 409 `profile.terms_outdated` |
| `GET /blocks` | 200 `{ items: [{ blockId, listingId, createdAt, conversation }] }`, newest first. `conversation` is `{ id, role (starter/owner), subjectKind (listing/wanted_request), titleEn, titleMy }`: the caller's own conversation with that person about the blocked listing, else the latest one (hidden ones too), or null; never an account ID | |
| `POST /blocks` | Exactly `{ listingId }` (other fields are refused) of a listing that has been public (published, not in review or rejected) → 201 with the block; blocking the same advertiser again returns the existing block. The advertiser's account ID is never returned | 400 `profile.invalid_request`, `profile.block_self`; 404 `profile.listing_not_found`; 409 `profile.block_limit` (`Profile:MaxBlocks`) |
| `DELETE /blocks/{blockId}` | 204 | 404 `profile.block_not_found` (also for another user's block) |
| `POST /deletion` | 202 with the profile; Needs a recent sign-in (§18). `deletion.scheduledFor` = request + `Profile:DeletionGraceDays`; the deletion can take up to `Profile:DeletionHoldMaxDays` (30) after the request. Active listings are paused at once; `deletion.listingsHidden` is false if that failed (the deletion worker retries it; repeating the request is also safe and never moves the date) | |
| `DELETE /deletion` | 200; cancels a pending deletion (listings stay paused) | 409 `profile.no_deletion_pending`, `profile.deletion_in_progress` |
| `POST /sessions/revoke` | 204; ends every Keycloak session of the user (refresh tokens stop working; access tokens expire within their lifetime) | 502 `profile.identity_provider_unavailable` when Keycloak refuses, fails or times out; 409 `profile.staff_account` for staff (only on the server, `remove-staff.sh`) |

Bodies are read in chunks and refused beyond 16 KB, with or without Content-Length. Rate limits per user (token subject), from `ProfileRateLimits`: `PATCH`, `POST /blocks` and `DELETE /blocks/{id}` share `WritesPerMinute` (30); `POST /deletion` and `/sessions/revoke` share `SensitivePerHour` (10), `DELETE /deletion` counts as a write; beyond them 429. Concurrent changes of one profile are serialised by a row lock; a lost race on creation is retried once, then 409 `profile.concurrent_change`. Search.Api reads the optional bearer token on `POST /search/v1/listings` and `/count`: with a valid token, listings of advertisers the caller blocked are left out (and the count is not cached); an invalid or expired token gives 401 `auth.invalid_token` rather than a silently anonymous search.

**Terms of use (ADR-0031):** until the current version is accepted, these answer 403 `profile.terms_required`: `POST /listings/v1/drafts`, `…/drafts/{id}/publish`, `PUT /listings/v1/my-listings/{id}`, `…/resubmit`, `…/repost`, `POST /media/v1/photos`, `POST` and `PUT /wanted/v1/my-requests`, `…/resubmit`, `…/repost`, `POST /messaging/v1/conversations`, `…/messages`, and `PATCH /profile/v1/me` with a display name.

### 9.1 Advertiser onboarding as built (Phase 12)

Same rules as §9 (token subject only, `profile.manage`, strict 16 KB bodies with unknown fields refused). Problem codes are listed per route.

| Route | Body / result | Errors |
|---|---|---|
| `GET /profile/v1/declarations/current` (public) | 200 `{ version, effectiveFrom (date), items: [{ id, text { my, en } }] }`: the latest version whose `effectiveFrom` ≤ today in **UTC** (a version dated 2027-01-01 applies from 08:00 Singapore time) | |
| `GET /me/advertiser` | 200 `AdvertiserResponse` `{ advertiserType (owner/authorised_tenant/agent), ceaNumber, ceaNumberStatus ("declared" — format-checked only, never "verified", K-76), declarations { currentVersion, acceptedVersion, acceptedAt, upToDate }, emailVerified, contactVerified (a contact is confirmed and shown; an e-mail address does not count, K-79), contacts [ContactResponse], readyToPublish, contactChecksAvailable (false while no code can be sent; then every `canVerify` is false too), whatsAppChecksAvailable }` | 404 `profile.advertiser_required` (not an advertiser yet) |
| `PUT /me/advertiser` | `{ advertiserType, ceaNumber? }` → 200. Agents need a CEA number matching `R\d{6}[A-Z]` or `L\d{7}[A-Z]` (spaces removed, upper-cased); other types must not send one | 400 `profile.cea_number_required`, `profile.cea_number_invalid`, `profile.cea_number_not_applicable`, `profile.advertiser_type_invalid` |
| `POST /me/advertiser/declarations` | `{ version }` of the current set → 200; accepting the same version again changes nothing. Each new acceptance is kept in `declaration_acceptance` | 409 `profile.declarations_outdated`; 404 `profile.advertiser_required` |
| `POST /me/contacts` | `{ kind (phone/whatsapp/telegram/viber), value, showOnListings }` → 201 `ContactResponse { id, kind, value, showOnListings, verified, verifiedAt, canVerify, canVerifyByWhatsApp, codeExpiresAt }`. Phones in E.164 (8 digits without `+` get `Advertiser:DefaultCallingCode`); Telegram usernames 5–32 characters, stored lower-case | 400 `profile.contact_value_invalid`; 409 `profile.contact_exists`, `profile.contact_limit` (`Advertiser:MaxContacts`) |
| `PATCH /me/contacts/{id}` | `{ showOnListings }` → 200 | 404 `profile.contact_not_found` (also another user's ID) |
| `DELETE /me/contacts/{id}` | 204 | 404 |
| `POST /me/contacts/{id}/verification` | 202 `{ expiresAt, resendAfter }`; never contains the code | 400 `profile.contact_not_verifiable` (Telegram, or a calling code outside `Advertiser:VerifiableCallingCodes`); 409 `profile.contact_already_verified`; 429 `profile.code_cooldown`, `profile.code_limit` (per contact `MaxSendsPerDay`, per advertiser `MaxSendsPerUserPerDay`); 503 `profile.verification_unavailable` (no provider, D-09) |
| `POST /me/contacts/{id}/verification/confirm` | `{ code }` → 200 `ContactResponse` | 400 `profile.code_wrong` (attempt stored first), `profile.code_expired`, `profile.code_missing`, `profile.code_attempts` |
| `POST /me/contacts/{id}/whatsapp-check` | 200 `{ number, code, expiresAt }`: the message to `number` must contain `code` (ADR-0033). The code is refused by `/verification/confirm` | 503 `profile.verification_unavailable` while `WhatsApp:Enabled` is false; 400, 409, 429 as above |
| `GET`, `POST /profile/v1/whatsapp/webhook` | For Meta only: address check, and messages signed with `X-Hub-Signature-256` → 200 | 403 wrong word or signature; 404 while switched off |

The public ad detail names in `advertiser.contacts` the kinds of contact it shows to signed-in people (offered, confirmed and allowed), for example `["whatsapp"]`; never the values.

Settings (section `Advertiser`): `CodeLifetimeMinutes` 10, `ResendCooldownSeconds` 60, `MaxSendsPerDay` 5, `MaxCodeAttempts` 5, `MaxSendsPerUserPerDay` 10, `VerifiableCallingCodes` ["65","95"], `MaxContacts` 5, `DefaultCallingCode` "65", `DevelopmentCodeLog` false (only honoured in Development, where the code is written to the log). Rate limit `profile-code` (`ProfileRateLimits:CodeRequestsPerHour`, 30) covers both code routes; the others share `WritesPerMinute`.

The public listing detail (`GET /listings/v1/listings/{id}`) adds `advertiser { type, ceaNumber, ceaNumberStatus, contactVerified }` (`contactVerified`: this ad offers a contact the advertiser confirmed and shows), or null when the advertiser has no profile. It never includes the advertiser's ID or any contact value.

## 10. Ad wizard, photos and moderation as built (Phase 13)

Signed-in callers only, unless marked public. The token subject is the advertiser. Drafts and photo writes need `listing.manage` (realm role `user`); moderation needs `listing.moderate` (realm role `moderator`).

**Drafts** (`/listings/v1/drafts`). A draft is a JSON document of partial answers (`DraftDocument`): `countryCode`, `postalCode`, `unitNumber`, `property`, `rooms[]`, `offer`, `text`, `contactChannels[]` (optional: `in_app_chat` is always added when the ad is published or edited, K-211), `photoIds[]`, `step`.
- Enum values are snake_case strings; numbers must be JSON numbers.
- Unknown members, wrong types and unknown values give 400 with `errors` keyed by path, for example `data.offer.priceBasis`.
- An unanswered question is absent, never zero or false.
- `unitNumber` is normalised to `#05-123`, encrypted (ASP.NET Data Protection) into its own column, and returned only to the owner. It is never in the stored document.
- Bodies are limited to 32 KB plus an envelope.
- Responses are `Cache-Control: no-store`.
- `photoIds` is kept as sent, but only the caller's own photos count as used by the draft.

| Route | Body / result | Errors |
|---|---|---|
| `GET /listings/v1/drafts` | 200 `{ items: [{ id, version, titleMy, titleEn, step, coverPhotoId, updatedAt }] }`, newest first | |
| `POST /listings/v1/drafts` | `{ data }` → 201 `DraftResponse { id, version: 1, data, createdAt, updatedAt }` | 403 `listing.advertiser_required` (no advertiser profile); 409 `listing.draft_limit` (`Listing:MaxDrafts`) |
| `GET /…/drafts/{id}` | 200 `DraftResponse` | 404 `listing.draft_not_found`, also for another user's draft |
| `PUT /…/drafts/{id}` | `{ version, data }` replaces the whole document and returns 200 with `version + 1` (autosave) | 409 `listing.draft_version_conflict`; 400 validation |
| `DELETE /…/drafts/{id}` | 204 | 404 |
| `POST /…/drafts/{id}/check` | 200 `{ canPublish, willBeReviewed, problems: [{ code, message, field }], reviewReasons: [] }`. `field` is a path in the document, such as `offer.priceAmount` | 404 |
| `POST /…/drafts/{id}/publish` | `{ version }` → 201 `{ listingId, state: active \| pending_review, reviewReasons }`. Creates the property and listing in one transaction and deletes the draft | 422 `listing.publish_blocked` with `problems`; 409 `listing.draft_version_conflict`, `listing.offer_already_live` |

Problem codes include:
- `listing.field_required` (with `field`)
- `listing.photo_not_found` (a photo that is not the caller's)
- `listing.postal_code_not_found`
- the domain's own codes (for example `listing.owner_staying_required`, `listing.declarations_required`)

**Review decision** (`Listing:ReviewMode`): `Flagged` (default), `All` or `None`.
- With `Flagged`, a listing goes live unless a risk reason fires:
  - `contact_details_in_text` (8 or more digits, after removing dates and money amounts; e-mail addresses; messaging handles; Myanmar digits are read too)
  - `link_in_text`
  - `unit_number_in_text`
  - `offensive_word_in_text` (a word of the setting `OffensiveWords`; also for room requests. Chat answers 400 `messaging.message_offensive` and does not send)
  - `name_in_text` (a likely name of a person, setting `PersonNames`; also for room requests)
  - `possible_duplicate` (a photo with the same content hash uploaded by another account, or another advertiser's live listing with the same postal code, arrangement and rent)
  - `first_listing` (`Listing:ReviewFirstListing`)
- `All` adds `review_all`.
- Compliance notes (for example `occupancy_rule_missing`) are listed in `reviewReasons` but never hold a listing on their own.

**Photos** (`/media/v1/photos`, ADR-0013):

| Route | Body / result | Errors |
|---|---|---|
| `POST /media/v1/photos` | The raw image body with `Content-Type` `image/jpeg`, `image/png` or `image/webp`, at most `Media:MaxUploadBytes`. Returns 201 `{ id, width, height, urls { thumb, medium, large } }` (relative URLs). Stored as three JPEG variants (1600, 800 and 320 px) without any metadata. Needs an advertiser profile | 403 `listing.advertiser_required`; 415 `media.unsupported_type`; 413 `media.too_large` (also from `Content-Length`, before reading); 422 `media.unsupported_image`, `media.image_too_small` (`MinShortEdge`), `media.image_too_large` (`MaxPixels`, or `MaxDecodedPixels` for formats decoded at full size, such as PNG); 409 `media.photo_limit` (`MaxPhotosPerUser`); 503 `media.busy` (no processing slot within `ProcessingWaitSeconds`), `media.storage_unavailable` |
| `GET /media/v1/photos/{id}/{thumb\|medium\|large}` (public or owner) | 200 `image/jpeg`. Anyone may read it while an active, unexpired listing shows the photo (`Cache-Control: public, max-age=PublicCacheSeconds`); otherwise only the owner, or a caller with `listing.moderate` while a listing waiting for review shows it (`private, no-store`, `Vary: Authorization`). Always sent with `X-Content-Type-Options: nosniff` and `Content-Security-Policy: default-src 'none'; sandbox` | 404 `media.not_found` for everyone else and for unknown variants |
| `DELETE /media/v1/photos/{id}` | 204 | 404; 409 `media.in_use` (a listing or draft uses it) |

The public listing detail adds `photos: [{ id, urls { thumb, medium, large } }]` in display order; the first photo is the cover. Search results add `coverPhotoId`; `photoCount` now counts the listing's photos. Since Phase 22 search results also have `photoIds`, all photos in display order (empty for a listing not indexed again since the update, then only the cover is known).

**Moderation** (`/moderation/v1/listings` in Phase 13; moved to `/admin/v1/listings` with reasons, audit and notices in Phase 20, §16):
- `GET /` → `{ items: [{ listingId, title, reviewReasons, submittedAt }] }`, oldest first, at most 100.
- `GET /{id}` → `{ state, reviewReasons, listing }`.
- `POST /{id}/approve` and `POST /{id}/reject` → 204.
- 409 `listing.invalid_state` when the listing is not waiting for review. 403 `listing.own_listing` when the moderator is the listing's advertiser. Approving re-checks the advertiser's current standing.
- Each decision is logged with the moderator's ID (event 1301).

**Rate limits** per user (`ListingRateLimits`):
- `DraftWritesPerMinute` (60): draft writes and photo deletes.
- `PublishesPerHour` (20): publishing.
- `UploadsPerHour` (120): photo uploads.

**Lifecycle workers** (Core.Api):
- Every `Listing:MaintenanceIntervalMinutes`: expire due listings, and delete drafts not saved for `DraftRetentionDays`.
- Every `Media:CleanupIntervalMinutes`: delete photos unused for `UnusedRetentionHours`.

## 11. My Ads, repost, history and statistics as built (Phase 14)

Group `/listings/v1/my-listings` (ADR-0014):
- Signed in, `listing.manage`. The token subject is the advertiser.
- Only the caller's own published listings are visible. Drafts, soft-deleted listings and other advertisers' listings answer 404 `listing.not_found`.
- Responses are `Cache-Control: no-store`.
- Every write checks the listing's state, and edits check `version`.

`MyListing` = `{ id, version, state, titleMy, titleEn, cover { id, urls } | null, price { amount, currency, basis }, availableFrom, publishedAt, expiresAt, expiresSoon, repostedAt, repostCount, repostAvailableAt, availabilityConfirmedAt, reviewReasons, commands, views30Days, answerBy, pausedWithoutAnswer, updatedAt }`
- `answerBy`: until when the advertiser should say whether the room is still available (absent when not asked); `pausedWithoutAnswer`: paused because they did not. `confirm-availability` answers both, and shows a paused one again.
- `state` is one of: `active`, `pending_review`, `paused`, `rented`, `expired`, `archived`, `rejected`, `removed`.
- `commands` lists what is allowed now: `edit`, `pause`, `resume`, `mark_rented`, `confirm_availability`, `repost`, `archive`, `delete`, `resubmit`. The app shows only these.
- `expiresSoon` is true within `Listing:ExpiryReminderDays` (3) before expiry.
- `repostAvailableAt` is when the repost cooldown (`Listing:RepostCooldownHours`, 24) ends. It is null when the state does not allow a repost.
- `reviewReasons` is filled only for `pending_review` and `rejected`.
- `views30Days` counts views over 30 days.

| Route | Body / result | Errors |
|---|---|---|
| `GET /` | 200 `{ items: [MyListing] }`, most recently changed first, at most 200 | |
| `GET /{id}` | 200 `{ listing: MyListing, data: DraftDocument }`: the listing as the wizard's document, with the decrypted `unitNumber` for its owner | 404 |
| `PUT /{id}` | `{ version, data }`, where `data` is a full `DraftDocument` (same validation as drafts). The address, property, rooms and arrangement are kept from the listing; text, photos, contact options, price, deposit, utilities, move-in and house rules may change. Returns 200 `{ listing: { listing, data }, heldForReview, reviewReasons }`. A flagged change to an Active listing moves it to `pending_review`; on a hidden listing (paused, expired, rented, rejected) the reasons are kept and its resume, repost or resubmission goes to review. `heldForReview` is true in both cases (ADR-0014). `offer.roomIndexes` other than the listing's own are refused. A changed move-in date may be at most `Listing:AvailableFromMaxDaysAhead` (365) days ahead | 409 `listing.concurrent_change`, `listing.offer_identity_locked`, `listing.invalid_state` (also while the listing waits for review); 422 `listing.publish_blocked` with `problems`; 400 `listing.title_required`, `listing.photo_not_found`, validation |
| `POST /{id}/pause`, `/resume`, `/mark-rented`, `/confirm-availability`, `/archive` | 200 `MyListing`. `resume` goes to `pending_review` when an edit made while paused was flagged | 409 `listing.invalid_state`, `listing.expired` (resume after expiry), `listing.offer_already_live`; 403 `listing.advertiser_required` (resume with an advertiser profile that is not ready) |
| `POST /{id}/resubmit` | 200 `MyListing`. A rejected listing goes back to review (straight back to Active only when `ReviewMode` is `None`) | 409 `listing.invalid_state`, `listing.offer_already_live`; 422 `listing.publish_blocked` |
| `POST /{id}/repost` | `{ priceAmount, priceBasis, availableFrom }`: the confirmed rent, basis and move-in date (FR-LST-09), the date from today up to `AvailableFromMaxDaysAhead` days ahead. Returns 200 `MyListing`, Active with a new validity, recorded in the history; `pending_review` (with the new validity) when an edit made while it was hidden was flagged. The cooldown runs from the last publication or repost in every state | 409 `listing.repost_cooldown`, `listing.offer_already_live`, `listing.invalid_state`; 400 `listing.available_from_out_of_range`, validation |
| `DELETE /{id}` | 204. Soft delete: the listing becomes `archived` with `deletedAt` and leaves My Ads; a `removed` listing stays removed. Active listings cannot be deleted (pause, mark rented or archive first) | 409 `listing.invalid_state` |
| `GET /{id}/history` | 200 `{ items: [{ at, action, stateAfter, changes, priceAmount }] }`, newest first. `action` is one of: `submitted`, `approved`, `rejected`, `edited`, `held_for_review`, `resubmitted`, `paused`, `resumed`, `marked_rented`, `expired`, `reposted`, `availability_confirmed`, `paused_without_answer`, `archived`, `removed`, `deleted`. `changes` lists the parts an edit changed: `text`, `photos`, `contact`, `price`, `availability`, `details`; `photo_removed` when a moderator took a photo out | 404 |
| `GET /{id}/stats?days=30` | 200 `{ from, to, totalViews, totalShares, days: [{ day, views, shares }] }`, with every day included (0 when nothing happened) in `Listing:StatsTimeZone` | 400 when `days` is not 1–365; 404 |

**Statistics:** counts only, with no viewer ID, IP address or device (ADR-0014).
- `GET /listings/v1/listings/{id}` counts a view unless the caller is the listing's advertiser (the app sends its token when signed in). At most `Listing:ViewsPerClientPerMinute` (20) views per IP address (IPv6 per /64) are counted per minute; more are served but not counted. The answer has `number` (the ad number) and `views`: all counted views, or `null` while there are fewer than `Listing:PublicViewsFrom` (10). My listings have `number` too.
- `POST /listings/v1/listings/{id}/shares` (public) counts a share:
  - 204, or 404 when the listing is not active;
  - rate-limited per IP address by `ListingRateLimits:SharesPerMinute` (30).
- Counts are buffered in memory (`Listing:MaxPendingStats`), written every `Listing:StatsFlushSeconds`, and kept for `Listing:StatsRetentionDays`.

**Rate limits:**
- Edits and lifecycle commands use `DraftWritesPerMinute`.
- `resubmit` and `repost` use `PublishesPerHour`.

**Workers:** the listing maintenance worker also:
- raises `listing.expiry_reminder_due` once per validity (delivered as a push notification in Phase 16);
- deletes statistics rows past retention.

## 12. Room Wanted and roommate ads as built (Phase 15)

ADR-0015. Requests are visible to signed-in users only. The website neither shows nor indexes them, and answers never carry the poster's ID, name or a contact value.

`GET /wanted/v1/lifestyle-options` (anonymous, `Cache-Control: public, max-age=3600`): 200 `{ items: [{ key, name: { en, my }, active }] }`: the lifestyle items from reference data (everyday habits only; no protected attribute). Retired items (`active: false`) are listed so ads that carry them still show a name; clients offer only active ones. Rate-limited per IP address.

`WantedAd` = `{ id, kind, criteria | null, linkedListingId | null, lifestyle: { aboutMe, lookingFor }, description: { my, en }, contactChannels, postedAt, mine }`
- `kind` is one of: `room_wanted`, `roommate_wanted`, `existing_tenant_seeking`, `group_seeking`.
- `criteria` = `{ stations: [{ id, name: { en, my }, lines }], lineCodes, maxDistanceM, budget: { max, currency, basis }, maxDeposit, roomTypes, arrangements, propertyTypes, cooking, groupSize, maxSharing, moveIn, flexibleDays, leaseMonths, preferredAmenityIds, areas: [{ id, name: { en, my } }] }`. It is null for `existing_tenant_seeking`, which links the poster's live listing instead.
- `areas` (sent as `areaIds`): regions and towns from `GET /search/v1/areas`, at most `Wanted:MaxAreas` (5); a region includes its towns. A room fits near a chosen station **or** in a chosen area (Q-6). `maxDistanceM` needs stations or lines. In a `PUT` without `areaIds` the ad keeps its areas. 422 `wanted.area_invalid` (unknown, or a postal district), `wanted.too_many_areas`.
- `preferredAmenityIds`: amenities the person would like (names from `GET /listings/v1/amenities`), sorted, at most `Wanted:MaxAmenities` (10). A wish: it is shown and never used for matching or alerts. In a `PUT` without the field the ad keeps what it has. A hidden amenity stays valid on an ad that already has it; otherwise 422 `wanted.amenities_invalid`.
- `contactChannels` names only the channels (`in_app_chat`, `phone`, `whatsapp`, `telegram`, `viber`); `in_app_chat` is always added when a request is posted or edited (K-211). Contact itself comes with messaging (Phase 17).
- `mine` is true for the caller's own ad.

**Group `/wanted/v1/requests`:** `wanted.use`, rate-limited per user (`WantedRateLimits:ReadsPerMinute`, 30), `no-store`.

| Route | Result | Errors |
|---|---|---|
| `GET /?kind=&station=&basis=&price=&cursor=&limit=` | 200 `{ items: [WantedAd], nextCursor }`, freshest first (keyset on publication or repost time). `kind` and `station` take comma-separated values (OR). `basis` with `price` keeps requests with the same basis whose budget reaches the price. An existing tenant's ad is hidden while its listing is not live. `limit` is at most `Wanted:BrowsePageSize` (20) | 400 `wanted.validation_failed` |
| `GET /batch?ids=` | 200 `{ items: [WantedAd] }`: the active requests among the comma-separated IDs, in the order asked; IDs that are not active are left out (Phase 16). The app gets the IDs from Search (§13) | 400 `wanted.validation_failed` (an ID that is not a UUID); 422 `wanted.batch_too_large` (more than `Wanted:BatchLimit`, 50) |
| `GET /{id}` | 200 `WantedAd` for an active ad, or for the caller's own ad in any state except deleted | 404 `wanted.not_found` |

**Group `/wanted/v1/my-requests`:** `wanted.use`, `no-store`. Reads share the read limit. Bodies are read strictly: at most 32 KB, and unknown fields, values of the wrong type or invalid JSON answer 400 `wanted.validation_failed` with the field. Every write except pause, mark-found, archive and delete needs a verified email address (403 `wanted.email_unverified`).

`MyWantedAd` = `{ ad: WantedAd, state, version, reviewReasons, commands, createdAt, updatedAt, publishedAt, expiresAt, repostAvailableAt, repostCount }`
- `state` is one of: `pending_review`, `active`, `paused`, `found`, `expired`, `archived`, `rejected`.
- `commands` lists what is allowed now: `edit`, `pause`, `resume`, `mark_found`, `archive`, `repost`, `resubmit`, `delete`.

| Route | Body / result | Errors |
|---|---|---|
| `GET /` | 200 `{ items: [MyWantedAd] }` | |
| `GET /{id}` | 200 `MyWantedAd` | 404 |
| `POST /` | `{ kind, criteria, linkedListingId, lifestyle: { aboutMe, lookingFor }, description: { my, en }, contactChannels }`, at most 32 KB. Returns 201 `MyWantedAd`: `active`, or `pending_review` when the text has contact details, links or unit numbers, or names a protected attribute from `Wanted:ReviewTerms` (`reviewReasons`: `contact_details_in_text`, `link_in_text`, `unit_number_in_text`, `protected_attribute_in_text`, `review_all`). Rate limit: `PublishesPerHour` | 403 `wanted.email_unverified`, `wanted.account_closing`; 409 `wanted.open_ads_limit` (`Wanted:MaxOpenAds`, 3); 400 `wanted.validation_failed` (body shape); 422 with the rule's code, for example `wanted.station_invalid`, `wanted.line_invalid`, `wanted.lifestyle_invalid`, `wanted.distance_invalid`, `wanted.move_in_out_of_range`, `wanted.group_size_invalid`, `wanted.contact_channel_invalid`, `wanted.description_too_long`, `wanted.description_my_invalid`, `wanted.description_invalid` (control or invisible characters), `wanted.listing_invalid` |
| `PUT /{id}` | The same body with `version`. Returns 200 `{ ad: MyWantedAd, heldForReview }`. The kind cannot change. A flagged change to an Active ad moves it to `pending_review`; on a hidden ad the reasons are kept for the next resume or repost | 409 `wanted.concurrent_change`, `wanted.kind_locked`, `wanted.invalid_state` (also while it waits for review); 400 |
| `POST /{id}/pause`, `/resume`, `/mark-found`, `/archive` | 200 `MyWantedAd` | 409 `wanted.invalid_state`; 403 `wanted.account_closing` (resume) |
| `POST /{id}/resubmit` | 200 `MyWantedAd`: back to review. The ad becomes open again, so the open-ads limit applies | 409 `wanted.invalid_state`, `wanted.open_ads_limit` |
| `POST /{id}/repost` | `{ moveIn }`: the confirmed move-in date. 200 `MyWantedAd`, Active with a new validity (INV-05: `Wanted:ValidityDays` 30, `DaysAfterMoveIn` 7, `MaxValidityDays` 90). The cooldown (`RepostCooldownHours`, 24) runs from the last publication or repost | 409 `wanted.repost_cooldown`, `wanted.invalid_state`, `wanted.open_ads_limit`; 400 |
| `DELETE /{id}` | 204. Soft delete; refused while Active | 409 `wanted.invalid_state` |

Edits and lifecycle commands use `DraftWritesPerMinute`; post, resubmit and repost use `PublishesPerHour`.

**Group `/moderation/v1/wanted`** (moved to `/admin/v1/wanted` in Phase 20, §16): `wanted.moderate` (role `moderator`), under the read limit. `GET /` lists ads waiting for review, oldest first; `GET /{id}` returns one with its reasons; `POST /{id}/approve` and `POST /{id}/reject` decide. A moderator cannot decide their own ad (403 `wanted.own_ad`). Decisions are logged (event 1501) and are not audited yet (K-102).

**Worker:** the Wanted maintenance worker expires ads past their validity in batches of `Wanted:ExpiryBatchSize` every `MaintenanceIntervalSeconds`.

## 13. Saved rooms, saved searches and alerts as built (Phase 16)

ADR-0016. Served by Search.Api. Every route needs `alerts.use` (any signed-in member), answers `no-store`, and is rate-limited per user: reads `Alerts:ReadsPerMinute` (120), writes `Alerts:WritesPerMinute` (30). An account that has been deleted gets 403 `search.account_closed` on writes.

**Group `/search/v1/saved-listings`:**

| Route | Result | Errors |
|---|---|---|
| `GET /?cursor=` | 200 `{ items: [{ listingId, savedAt, available, listing: SearchResultItem \| null }], nextCursor }`, newest first, `Alerts:SavedListingsPageSize` (50) a page. A room that is no longer live has `available: false` and no card; it is dropped after `Alerts:UnavailableRetentionDays` (90) | 400 `search.invalid_cursor` |
| `GET /ids` | 200 `{ ids }`: every saved listing ID, for the hearts | |
| `PUT /{listingId}` | 204. Idempotent; only a live listing can be saved | 404 `search.listing_not_found`; 409 `search.saved_listings_limit` (`Alerts:MaxSavedListings`, 500) |
| `DELETE /{listingId}` | 204, also when it was not saved | |

**Group `/search/v1/saved-searches`:** bodies are strict JSON, at most 16 KB (415 `search.json_required`, 413 `search.body_too_large`).

`SavedSearch` = `{ id, name, filter: SearchFilter v1, frequency: instant | daily, alertsEnabled, createdAt, updatedAt }`

| Route | Body / result | Errors |
|---|---|---|
| `GET /` | 200 `{ items: [SavedSearch] }` | |
| `POST /` | `{ name, filter, frequency, alertsEnabled? }` → 201 `SavedSearch`. The filter is checked by the search validator (§8); a sort is not stored. The same filter saved twice returns the existing search | 400 `search.invalid_saved_search` with `errors`; 409 `search.saved_searches_limit` (`Alerts:MaxSavedSearches`, 10) |
| `PATCH /{id}` | any of `{ name, filter, frequency, alertsEnabled }` → 200 `SavedSearch` | 400; 404 `search.saved_search_not_found` |
| `DELETE /{id}` | 204; removes its alert history too | 404 |

**`GET /search/v1/listings/{listingId}/wanted-matches`** (`wanted.use`, its own limit `Alerts:WantedMatchesPerMinute`, 10): 200 `{ requestIds }`, the active Room Wanted requests that fit one of the caller's own live listings, newest first, at most `Alerts:WantedMatchLimit` (50), checking at most `Alerts:WantedMatchMaxScan` (2000) requests. No owner ID is returned. 404 `search.listing_not_found` when the listing is not the caller's or not live.

**Matching (Search.Indexer):** a listing that becomes visible is matched against every saved search with alerts on, through the search SQL with the search owner as viewer; a new request is matched against live listings (excluding the requester's own and blocked either way). Each match writes `alert.matched` v1 to the outbox, once per saved search and listing, and once per request and advertiser.

## 14. Notifications as built (Phase 16)

ADR-0016. Served by Core.Api through the gateway. Group `/notifications/v1`: `alerts.use`, `no-store`, per-user limits `Notifications:ReadsPerMinute` (120) and `WritesPerMinute` (30). Bodies are strict JSON.

`Notification` = `{ id, kind: saved_search_match | wanted_match | expiry_reminder, data: { savedSearchId?, savedSearchName?, listingId?, requestId?, titleEn?, titleMy?, expiresAt?, step? }, createdAt, readAt }`. The app writes the text in the reader's language; unknown kinds are shown generically.

| Route | Body / result | Errors |
|---|---|---|
| `GET /inbox?cursor=` | 200 `{ items: [Notification], nextCursor, unreadCount }`, newest first, `Notifications:InboxPageSize` (30) a page; items older than `RetentionDays` (90) are deleted | 400 `notification.invalid_cursor` |
| `GET /inbox/unread-count` | 200 `{ count }` | |
| `POST /inbox/{id}/read` | 204 | 404 `notification.not_found` |
| `POST /inbox/read-all` | 204 | |
| `GET /preferences`, `PUT /preferences` | `{ pushEnabled, savedSearchAlerts, wantedAlerts, expiryReminders, messages, messageText }` (`messages` since Phase 17; `messageText` since 2026-12-31: message pushes show the beginning of the message); everything is on until changed. Preferences govern push only; the inbox always records | 400 `notification.validation_failed` |
| `PUT /devices` | `{ token, platform: android \| ios, language: my \| en }` → 204. Registers or refreshes an FCM token (20–`MaxTokenLength` (512) letters, digits, `-`, `_` or `:`). At most `MaxDevicesPerUser` (10); the one seen longest ago is dropped | 400; 409 `notification.account_closing` |
| `POST /devices/unregister` | `{ token }` → 204, only the caller's own token | 400 |

**Workers (Core.Api):** a RabbitMQ consumer on `Notifications:Queue` takes `alert.matched` and `listing.expiry_reminder_due`, records one inbox item per source event, retries with `RetryDelaySeconds` up to `MaxDeliveryAttempts`, then dead-letters. The push dispatcher (every `DispatchIntervalSeconds`) honours preferences, quiet hours (22:00–08:00 Asia/Singapore), the daily cap (`MaxPushesPerDay`, 10) and the daily digest (`DigestTime`, 19:00); it claims, sends and settles in separate steps, and a push shows the ad's price with basis, nearest MRT, title and preview picture (`DataLink:WebBaseUrl`, https only), never the saved search's name (ADR-0016, amended 2026-12-29). With `Push:Enabled` false (the default) nothing is sent and items are marked `off` (K-122).

## 15. Messaging, contact reveal and sharing as built (Phase 17)

ADR-0017. Served by Core.Api through the gateway (route `core-messaging`). Group `/messaging/v1`: permission `messaging.use` (role `user`), `no-store`, per-user limits `Messaging:ReadsPerMinute` (120), `MessagesPerMinute` (20), `WritesPerMinute` (60) and `RevealsPerMinute` (10). Bodies are strict JSON (at most 32 KiB). Messaging is free (BR-04).

`Conversation` = `{ id, subjectKind: listing | wanted_request, subjectId, role: starter | owner, titleEn, titleMy, lastMessageAt, lastMessage, lastMessageMine, unread, lastSeq, otherReadSeq, pinned, canSend }`; `canSend` is null in the list and set when one conversation is read. The other participant is never named. `Message` = `{ id, conversationId, seq, mine, body, sentAt, replyTo: { id, mine, body, deleted } | null, myReaction, otherReaction, edited, deleted, editableUntil, starred }`; `pinned` and `starred` are the caller's own, never the other person's; `editableUntil` is set for the caller's own messages (sent + `Messaging:EditMinutes`, at most `MaxEditsPerMessage` edits); a message deleted for everyone has `deleted: true`, an empty `body` and nothing else; `replyTo.body` is the first 120 characters, null when the caller deleted that message for themselves; reactions are `like \| love \| laugh \| wow \| sad \| thanks` or null. Text is 1–`MaxMessageLength` (2000) characters after trimming and NFC; control, format and separator characters are refused (line feed, tab, ZWJ and ZWNJ allowed).

| Route | Body / result | Errors |
|---|---|---|
| `GET /conversations?cursor=` | 200 `{ items: [Conversation], nextCursor }`, newest message first, `ConversationPageSize` (30); hidden ones left out. The first page starts with the caller's pinned conversations, in addition to the page size | 400 `invalid_cursor` |
| `GET /unread-count` | 200 `{ count }` (unread messages across visible conversations) | |
| `POST /conversations` | `{ subjectKind, subjectId, body }` → 201 `{ conversation, message }`; 200 when the caller already has a conversation about it (the message goes there). A new one needs a verified email; at most `NewConversationsPerDay` (20) a day | 404 `subject_unavailable`; 403 `email_unverified`, `blocked`, `account_closing`; 409 `chat_not_offered`, `own_subject`, `conflict`; 429 `daily_limit` |
| `GET /conversations/about?subjectKind=&subjectId=` | 200 `{ conversationId }`: the conversation the caller already started about this listing or request (also a hidden one), or null | 400 |
| `GET /conversations/{id}/messages?before=` | 200 `{ conversation, items: [Message] (newest first), nextBeforeSeq }`, `MessagePageSize` (50) | 404 `not_found` (also for non-participants) |
| `POST /conversations/{id}/messages` | `{ body, replyToId? }` → 201 `{ conversation, message }` | 404 (also `message_not_found`: the answered message is not there or was deleted by the caller); 403 `blocked` (either way, or the other account is closing), `account_closing` |
| `PUT /conversations/{id}/messages/{messageId}` | `{ body }` → 200 `Message`: edits the caller's own message. No push, no new place in the list; every version is kept for reports | 404 `not_found`, `message_not_found` (also another person's or a deleted one); 409 `edit_closed`; 403 `blocked`, `account_closing`, `profile.terms_required`; 400 as for sending |
| `DELETE /conversations/{id}/messages/{messageId}` | 204, "delete for everyone": the caller's own message, at any time, also across a block. Both then get `deleted`; the text stays, unseen, as evidence | 404 |
| `PUT /conversations/{id}/messages/{messageId}/reaction` | `{ reaction }` → 204; null removes it. No push, no unread count, no new place in the list | 404 `not_found`, `message_not_found`; 403 `blocked` (setting only), `account_closing`, `profile.terms_required` |
| `POST /conversations/{id}/messages/{messageId}/hide` | 204, "delete for me": gone for the caller only (page, list preview, quotes); it stays for the other person and as evidence for a report. Cannot be undone | 404 |
| `PUT`, `DELETE /conversations/{id}/messages/{messageId}/star` | 204; the caller's own star. The other person is not told; possible across a block and without the terms | 404 `not_found`, `message_not_found` (also a deleted one) |
| `GET /starred?cursor=` | 200 `{ items: [{ subjectKind, role, titleEn, titleMy, message: Message (without `replyTo`) }], nextCursor }`: the caller's starred messages, latest star first, `StarredPageSize` (30); also from hidden conversations | 400 `invalid_cursor` |
| `PUT`, `DELETE /conversations/{id}/pin` | 204; keeps it at the top of the caller's own list, at most `MaxPinnedConversations` (5). Pinning brings a hidden one back | 404; 409 `pin_limit` |
| `POST /conversations/{id}/read` | `{ seq }` → 204; never moves back, clamped to the last message | 404 |
| `POST /conversations/{id}/hide` | 204; hidden for the caller until a new message arrives; marks it read and unpins it | 404 |
| `POST /conversations/{id}/block` | 204; blocks the other participant (Profile blocks; the listing is kept as the source). No user ID is accepted | 404; 409 `block_limit` |
| `POST /conversations/{id}/report` | `{ reason: spam \| scam \| harassment \| danger \| other, messageId?, details?, block? }` → 204. Evidence: the named message (it must be the other person's) or their last `ReportEvidenceMessages` (5) messages | 404; 400 |
| `POST /listings/{listingId}/contact` | 200 `{ channels: [{ kind: phone \| whatsapp \| telegram \| viber, value }] }`: the advertiser's verified channels marked to show on listings and offered by this listing; empty when none (not counted). Verified email; at most `ContactRevealsPerDay` (20) different listings a day; the same listing again within a day is not counted again | 404 `subject_unavailable`; 403 `email_unverified`, `blocked`, `account_closing`; 409 `own_subject`; 429 `daily_limit` |

Error codes are prefixed `messaging.`.

**Hub** `/messaging/v1/hub`: SignalR JSON protocol, WebSockets only, no negotiation; the token in the `Authorization` header; closed when the token expires; at most `HubMaxReceiveBytes` (4096) a message. After each commit the server sends `message` (a `Message` as each participant sees it), `changed` (a `Message` that was edited or deleted for everyone), `read` (`{ conversationId, seq }`), `reaction` (`{ conversationId, messageId, myReaction, otherReaction }`) and, to the person's own apps, `hidden` (`{ conversationId, messageId }`); clients only listen.

**Events:** `messaging.message_received` v1 (conversation, recipient, subject; never the text), once per unread burst and again after `Messaging:NotifyAgainAfterMinutes` (15), becomes a `message_received` push (ad title and the beginning of the newest unread message, read when it is sent; with `messageText` off "New message", "About: {ad title}"), governed by the `messages` preference, outside the daily cap and the inbox.

**Sharing (app):** the website page `<SHWEEAIN_WEB_BASE_URL>/{my|en}/listings/{id}` with a QR code; text only when it is not configured. These links open in the Android app when it is installed (K-84, K-132).

## 16. Administration, moderation and reports as built (Phase 20)

ADR-0018. **Admin API** `/admin/v1` on Core.Api: only admin-portal tokens (`azp` = `AdminAuth:ClientId`, `acr` = `AdminAuth:RequiredAcr`) carry administrative roles; the gateway does not route `/admin` or `/moderation`. Every response is `no-store`; limit `Admin:RequestsPerMinute` (120) per administrator; decision bodies at most 8 KiB. Notes are up to 1000 characters (trimmed, NFC; control and invisible characters refused: `admin.note_too_long`, `admin.note_invalid_characters`, 422). Each change is written to the audit log with the correlation ID. Request bodies refuse unknown fields (400). An administrator whose own account is suspended gets 403 `admin.actor_suspended` everywhere.

| Route | Permission | Body / result | Errors |
|---|---|---|---|
| `GET /me` | `admin.access` | `{ userId, roles, permissions }` | |
| `GET /dashboard` | `admin.access` | `{ pendingListings, pendingWanted, pendingLimit (200), openCases, urgentCases, overdueCases, activeSuspensions, openAppeals, overdueAppeals, newFeedback }` | |
| `GET /listings?state=&q=&cursor=` | `listing.moderate` | All ads, newest first: `{ items: [{ listingId, title, state, advertiserId, createdAt, publishedAt, expiresAt }], nextCursor }`, `Admin:QueuePageSize` (50). Without `state`: active and paused. `q` (at most 200): words in the title, the number, ID or link of an ad (any state), or the ID of its advertiser. No drafts, none the advertiser deleted | 400 state, q, cursor |
| `GET /wanted?state=&q=&cursor=` | `wanted.moderate` | The same for Room Wanted ads: `{ items: [{ ownerId, request }], nextCursor }`; words in the text | 400 state, q, cursor |
| `GET /listings/review` | `listing.moderate` | `{ items: [{ listingId, title, reviewReasons, submittedAt }], bulkLimit }`, oldest first, at most 100 | |
| `GET /listings/{id}` | `reports.view` | `{ state, reviewReasons, advertiserId, listing }` (any state) | 404 `listing.not_found` |
| `POST /listings/{id}/approve` | `listing.moderate` | 204 | 403 `listing.own_listing`; 409 `listing.invalid_state` |
| `POST /listings/{id}/reject`, `/remove` | `listing.moderate` | `{ reason, note? }` → 204; reject: waiting for review; remove: live or paused. The advertiser gets a `moderation_notice` | 400 reason; 403; 404; 409 |
| `GET /wanted/review`, `GET /wanted/{id}` | `wanted.moderate`, `reports.view` | the queue `{ items, bulkLimit }`; one request `{ ownerId, request }` | 404 `wanted.not_found` |
| `POST /wanted/{id}/approve`, `/reject`, `/remove` | `wanted.moderate` | as for listings; remove closes an open request | 403 `wanted.own_ad`; 409 `wanted.invalid_state` |
| `POST /listings/{id}/photos/{photoId}/remove` | `listing.moderate` | `{ reason, note? }` → 204; takes one photo out of an ad that is live or waiting for review, which stays as it is. The advertiser gets a `moderation_notice` with `decision` `photo_removed` | 400 reason; 403 `listing.own_listing`; 404 `listing.not_found`, `listing.photo_not_found`; 409 `listing.invalid_state` |
| `POST /listings/reject`, `POST /wanted/reject` | `listing.moderate`, `wanted.moderate` | Several waiting ads (ADR-0026): `{ ids (1 to bulkLimit), reason, note? }` → 200 `{ results: [{ id, code }] }`; `code` is null when rejected, otherwise the code of the single rejection, or `admin.not_completed` | 400 ids, reason, unknown fields; 422 `admin.note_too_long` |
| `GET /reports?status=open\|resolved\|dismissed&kind=listing\|wanted_request\|conversation&cursor=` | `reports.view` | `{ items: [Case], nextCursor }`, urgent first then oldest, `Admin:QueuePageSize` (50) | 400 |
| `GET /reports/{id}` | `reports.view` | `{ case, reports: [{ id, reporterId?, reason, details, createdAt, evidence? }] }`; `evidence` (conversation reports) comes from Messaging: `{ conversationId, messageId, details, evidence, subjectKind, subjectId, titleEn, titleMy }`. Audited (`case.viewed`) | 404 `admin.case_not_found` |
| `POST /reports/{id}/resolve` | `reports.handle` | `{ outcome: content_removed \| account_suspended \| advertiser_contacted \| other_action, note? }` → 200 Case | 403 `admin.own_case` (about or reported by the caller); 409 `admin.case_closed` |
| `POST /reports/{id}/dismiss` | `reports.handle` | `{ note? }` → 200 Case | same |
| `GET /users/{id}` | `users.view` | profile summary (display name, language, created, deletion date, suspended at, advertiser kind, has CEA number, block count), listing and request counts by state, suspensions, the latest 50 cases about the account, its appeals. Audited (`account.viewed`) | 404 `admin.account_not_found` |
| `POST /users/{id}/suspend` | `users.suspend` | `{ reason: scam \| spam \| harassment \| discrimination \| fake_listings \| other, note? }` → 201 Suspension, or 200 when already suspended (applied again) | 403 `admin.self`, `admin.target_protected` (staff need a super admin; super admins cannot be suspended here); 404 `admin.account_not_found` (unknown at Keycloak or deleted); 502 `admin.enforcement_failed` (recorded; repeat). For a staff member the portal is closed at once, but Keycloak keeps the sign-in until `remove-staff.sh` ran |
| `POST /users/{id}/unsuspend` | `users.suspend` | `{ note? }` → 200 Suspension | 409 `admin.not_suspended`; 403 `admin.self`, `admin.target_protected`; 502 (nothing recorded) |
| `GET /audit?before=&actor=&target=` | `audit.view` | `{ items: [{ sequence, occurredAt, actorId, actorRoles, action, targetKind, targetId, reason, details, correlationId, hash }], nextBefore }`, newest first, `Admin:AuditPageSize` (100) | 400 |
| `POST /audit/verify` | `audit.view` | `{ checked, lastSequence, valid, firstInvalidSequence }`; the check is itself audited; at most `Admin:AuditVerifiesPerMinute` (2) | 429 |
| `GET /master-data/location` | `masterdata.view` | `{ lines, stations, areas }` of the default country, each with `editedAt` and `revision` | |
| `GET /master-data/amenities` | `masterdata.view` | `{ categories, amenities }`, hidden ones too | |
| `POST /master-data/{stations \| lines \| areas \| amenities}` | `masterdata.manage` | The record with its permanent `key` (lines: `code`) → 200 `{ id, key, summary }` | 409 `location.key_taken`, `reference.key_taken`; 422 `location.*`, `reference.*` with the broken rule |
| `POST /master-data/{kind}/{id}` | `masterdata.manage` | The whole record with the `revision` read before → 200 `{ id, key, summary }`; `summary` is null when nothing changed (then nothing is recorded) | 404 `*.not_found`; 409 `*.changed`; 422 as above |
| `GET /settings/ad-rules` | `settings.manage` | `{ revision, changedAt, changedBy, listing: { validityDays, repostHours, reminderDays, review, reviewFirstAd, maxDrafts, maxPhotos, daysAfterMoveIn, maxDays, checkDays, answerDays }, wanted: { validityDays, repostHours, review, maxOpenAds, daysAfterMoveIn, maxDays }, limits }`; revision 0: nothing saved, these are the configured rules (then `review` can be `off`) | |
| `POST /settings/ad-rules` | `settings.manage` | `{ revision, listing, wanted }`, every rule; `review` is `flagged` or `all` → 200 `{ summary }`, null when nothing changed (then nothing is recorded) | 400; 409 `settings.changed`; 422 `settings.out_of_range`, `settings.reminder_too_long`, `settings.max_days_too_short`, `settings.review_required` |
| `GET /settings/ai` | `settings.manage` | `{ revision, changedAt, changedBy, enabled, monthlyBudgetUsd, requestsPerDay, limits, service: { configured, sample, model }, thisMonth: { requests, costUsd } }` | |
| `POST /settings/ai` | `settings.manage` | `{ revision, enabled, monthlyBudgetUsd, requestsPerDay }` → 200 `{ summary }`, null when nothing changed | 400; 409 `settings.changed`; 422 `settings.out_of_range` |
| `GET /statistics?period=` | `statistics.view` | `period`: `7d`, `30d` (default) or `yyyy-MM` → `{ period, from, to, months, searches: { hideBelow, countedFrom, total, noResult, places: [{ kind: station \| line \| area, place, nameEn, nameMy, searches }] }, days: [{ day, searches, newListings, newWanted, rented, reports }], reportReasons: [{ reason, count }] }`. A search number below `hideBelow` is null; so are days before `countedFrom`, the first day with a count (null: none yet), which the portal shows as "not counted yet"; `searches` itself is null when Search.Api does not answer. Periods end yesterday | 400 for a period that is not offered |
| `GET /statistics/searches?from=&to=&country=` (Search.Api, for Core.Api) | `statistics.view` | `{ hideBelow, total, noResult, days, places, countedFrom }`, complete kept days only | 400 `statistics.invalid_period` |

| `GET /appeals?status=open\|accepted\|declined\|closed&cursor=` | `reports.view` | `{ items: [Appeal], nextCursor }`, open ones oldest first, the others newest first | 400 |
| `GET /appeals/{id}` | `reports.view` | `{ appeal, explanation, decisionBy, recordedBy, closedBy, note, blocked }`; `blocked` says why the caller cannot decide: `permission`, `same_decider`, `own`, or null | 404 `appeal.not_found` |
| `POST /appeals/{id}/accept`, `/decline` | `reports.handle` and `listing.moderate`, `wanted.moderate` or `users.suspend` by kind | `{ note? }` → 200 as above. `status` is `closed` when the ad or suspension is no longer there | 403 `appeal.same_decider`, `appeal.not_permitted`, `admin.own_case`; 409 `appeal.closed`; 502 as for unsuspend |
| `POST /users/{id}/appeals` | `reports.handle` | An appeal sent by e-mail: `{ explanation, receivedOn: yyyy-MM-dd (Singapore) }` → 201 as above | 403 `admin.self`; 409 `admin.not_suspended`, `appeal.already_made`, `appeal.window_closed`; 422 `appeal.received_invalid`, `appeal.explanation_*` |
| `GET /feedback?status=new\|done&cursor=` | `reports.view` | `{ items: [Feedback], nextCursor }`, new ones oldest first, done ones newest first | 400 |
| `GET /feedback/{id}` | `reports.view` | `{ id, topic: problem \| idea \| other, text, email, language, hasScreenshot, createdAt, status, doneBy, doneAt }` | 404 `feedback.not_found` |
| `GET /feedback/{id}/screenshot` | `reports.view` | `image/jpeg`, `no-store` | 404 `feedback.not_found` |
| `POST /feedback/{id}/done` | `reports.handle` | 200 as above; a second time changes nothing. In the audit log once | 404 `feedback.not_found` |
| `POST /feedback/{id}/delete` | `reports.handle` | 204; gone for good with its screenshot. The audit log keeps who and when, nothing of the text | 404 `feedback.not_found` |

`Appeal` = `{ id, subjectKind: listing | wanted_request | suspension, subjectId, userId, decisionReason, decisionAt, channel: app | email, createdAt, dueAt, overdue, status, closedAt }`.

`Case` = `{ id, subjectKind, subjectId, reportedUserId, status, urgent, overdue, openedAt, lastReportAt, reportCount, dueAt, closedAt, closedBy, outcome, note }`.

**Member reports** (through the gateway, route `core-reports`): `POST /reports/v1/listings/{id}` and `POST /reports/v1/wanted/{id}`, permission `reports.file` (role `user`), verified e-mail, `{ reason: scam | danger | wrong_information | already_rented | offensive | discriminatory | other, details? (≤ 500) }` → **202**, also when the person already reported it. Limits: `Admin:ReportsPerDay` (10) and `Admin:ReportWritesPerMinute` (5). Errors: 400 reason; 403 `report.email_unverified`, `report.own_content`, `report.account_restricted`; 404 `report.subject_not_found` (not visible, unless the person started a conversation about the ad or opened its contact details: then in any state while it is stored, K-162); 429 `report.daily_limit`; 422 `report.details_*`.

**Feedback from the website** (through the gateway, route `core-feedback`; no sign-in): `POST /feedback/v1`, `multipart/form-data` with `topic` (`problem`, `idea`, `other`), `text` (≤ 2,000), `email?`, `language` (`my`, `en`), `screenshot?` (JPEG, PNG or WebP, ≤ 8 MB; drawn anew without metadata, longest side 1,600) → 201 without a body. Limits: 3 a minute and 10 a day for one visitor; for everybody 100 a day and 30 screenshots a day (section `Feedback`). Errors: 413 `feedback.screenshot_too_large`; 415 `feedback.unsupported_type`; 422 `feedback.text_*`, `feedback.email_*`, `media.*`; 429 `feedback.daily_limit`, `feedback.screenshot_limit`; 503 `media.busy`.

**Errors inside the app** (through the gateway, route `core-feedback`; no sign-in, the app sends no token): `POST /feedback/v1/app-errors`, JSON up to 32 KB: `{ platform: android | ios, build, kind, page, trace }` → 204. `kind` is a code (`[a-z_]`, ≤ 40), `page` a pattern without IDs (`/search/listing/:id`), `trace` up to 8,000 characters in which every line must look like a line of a Dart stack trace; anything else is 422 `app_error.invalid`. The same error of the same app version is one row with a count. Section `AppErrors`: 10 a minute and 50 a day for one visitor, 200 new errors a day for everybody (more are dropped, still 204). Staff: `GET /admin/v1/app-errors`, permission `reports.view`, the last seen first, at most 50.

**Appeals by members** (ADR-0025; through the gateway, route `core-appeals`): `GET` and `POST /appeals/v1/listings/{id}` and `/appeals/v1/wanted/{id}`, permission `reports.file`, only for the owner of an ad a moderator removed. Body of `POST`: `{ explanation (≤ 1,000) }` → 201. Both answer `{ reason, removedAt, appealUntil, canAppeal, status, appealedAt, decidedAt }`; `status` is null without an appeal, and `removedAt` is null when the decision is not recorded. Errors: 403 `appeal.account_restricted`; 404 `appeal.subject_not_found`; 409 `appeal.already_made`, `appeal.window_closed`; 422 `appeal.explanation_*`. `MyWanted` has `removedAt` for a request a moderator removed (its state is `archived`).

**Events:** `messaging.report_filed` v1 (`reportId, conversationId, reporterId, reportedUserId, reason, createdAt`; never the evidence) on `messaging.events`, consumed by Admin (`AdminEvents:Queue`, retry `RetryDelaySeconds`, dead-letter after `MaxDeliveryAttempts`).

**Notices:** inbox kind `moderation_notice`, data `{ subjectKind: listing | wanted_request, listingId | requestId, decision: rejected | removed | restored | appeal_declined, reason }`; pushed regardless of alert preferences and outside the daily cap; quiet hours apply.

## 17. Retention and returning suspended people as built (Phase 21)

- No new endpoints. Account deletion (§9) erases ads instead of archiving them; reported ones stay until their case is erased (ADR-0019).
- Any changing request (not GET, HEAD or OPTIONS) can answer **503** `account.check_unavailable` with `Retry-After` when a new account cannot be checked at the identity provider. Retry later.
- `messaging.report_filed` v1 also carries `subjectKind` and `subjectId`.
- In admin responses the actor `00000000-0000-0000-0000-000000000001` (role `system`) is the platform itself; new audit action `retention.records_erased` (target: kind of record, details: count).

## 18. Data export and recent sign-in as built (Phase 21, ADR-0020)

Permission `profile.manage`; the account is always the token's subject.

| Route | Result | Errors |
|---|---|---|
| `GET /profile/v1/account-policy` | 200 `{ deletionGraceDays, deletionMaxDays, recentSignInMinutes }` | |
| `POST /profile/v1/me/export` | 200 `application/zip`, streamed, `no-store`: `README.txt`, `data.json`, `messages.json` (own messages), `photos/{id}.jpg` | 403 `auth.recent_sign_in_required`; 410 `profile.account_deleted`; 429 (`profile.export_busy` while another runs, or more than `ProfileRateLimits:ExportsPerDay` = 5); 503 `profile.export_unavailable` |

- **Recent sign-in** applies to the export and `POST /profile/v1/me/deletion`: the token's `auth_time` must be at most `RecentSignIn:MaxAgeMinutes` (5) old. Refreshing a token does not renew it; sign in with `prompt=login`.
- **Not in the export:** ads and requests the person deleted, statistics, and records kept for safety or legal reasons.
- A download that breaks off has no ZIP end record; treat it as failed.
- Configuration `Export`: `SearchApiBaseUrl` (required), `RequireHttps`, `SearchApiTimeoutSeconds`, `MaxConcurrent`, `MaxMinutes`, `SavedItemsKey` (the same value as Search.Api's `Search:CursorSigningKey`; for downloads by link, empty: without saved rooms and searches).
- Between the services only: `POST /internal/v1/saved-items` on Search.Api, `{ userId, until, signature }` → 200 `{ savedRooms, savedSearches }`, else 404. The gateway does not forward it.

### Link for suspended members (ADR-0032)

| Route | Permission | Result | Errors |
|---|---|---|---|
| `POST /admin/v1/users/find` | `users.view` | `{ email }` → 200 `{ userId }` for the exact address. Audited (`account.searched`) without it | 400 `admin.invalid_email`; 404 `admin.account_not_found`; 502 `admin.identity_provider_unavailable` |
| `POST /admin/v1/users/{id}/data-link` | `reports.handle` | 200 `{ expiresAt }`; the link goes to the account's address. Audited (`account.data_link_sent`) | 409 `data_link.not_suspended`, `.sent_recently`, `.no_address`; 502 `data_link.mail_failed`; 503 `data_link.not_set_up` |
| `POST /profile/v1/data-link/check` | none, `{ token }` | 200 `{ expiresAt, deletionScheduledFor }` | 404 `data_link.invalid` (also for the next three) |
| `POST /profile/v1/data-link/export` | none, `{ token }` | 200 ZIP as above | 429 `data_link.download_limit`, `profile.export_busy`; 503 |
| `POST /profile/v1/data-link/deletion`, `/deletion/cancel` | none, `{ token }` | 200 as `check` | 409 `profile.no_deletion_pending`, `profile.deletion_in_progress` |

## 19. AI help with a room ad's text as built (Phase 18, ADR-0027)

Permission `listing.manage`; answers are `no-store`.

| Route | Result | Errors |
|---|---|---|
| `GET /ai/v1/status` | 200 `{ available, remainingToday, requestsPerDay }` | |
| `POST /ai/v1/listing-text` | `{ task: write \| translate \| improve, target?: my \| en, data }`; `target` for `translate` only, `data` as in a draft → 200 `{ titleMy, titleEn, descriptionMy, descriptionEn, remainingToday }`, null for a text not asked for. Nothing is saved | 400 `ai.validation_failed`; 422 `ai.not_enough_answers`, `ai.text_missing`, `ai.contact_details`; 429 `ai.daily_limit`; 502 `ai.no_answer`, `ai.answer_unusable`; 503 `ai.unavailable`, `ai.budget_used`, `ai.busy` |

- It can take up to `Ai:TimeoutSeconds` (90); clients wait longer than that. A new question of the wizard is sent to the provider only after it is added to `ListingFacts`.
