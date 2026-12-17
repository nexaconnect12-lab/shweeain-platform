# Domain and Integration Events

Status: **Approved by owner 2026-12-16 (Phase 01).** Transport: ADR-0005 (transactional outbox → RabbitMQ).

## 1. Two kinds of event

| Kind | Scope | Delivery |
|---|---|---|
| **Domain event** | Inside one module, same transaction (e.g. update a projection inside `listing`) | In-process dispatcher before commit |
| **Integration event** | Across contexts | Written to `<schema>.outbox` in the same transaction, relayed to RabbitMQ, at-least-once |

Only integration events are listed below. They are a **public contract**: versioned, backward-compatible within a major version, documented here and covered by contract tests from Phase 07.

## 2. Envelope

```json
{
  "eventId": "uuid v7",
  "eventType": "listing.published",
  "eventVersion": 1,
  "occurredAt": "2026-12-16T14:05:00Z",
  "aggregateId": "uuid",
  "aggregateVersion": 7,
  "correlationId": "from the originating request",
  "causationId": "eventId or command id",
  "countryCode": "SG",
  "priority": "normal | visibility",
  "data": { }
}
```

Rules:
- `aggregateVersion` increases by 1 per committed change. Consumers ignore any event whose version is ≤ the version they have stored (idempotency and ordering).
- Payloads carry **state, not deltas** for anything search needs (an "event-carried state transfer"), so the indexer can rebuild a row from one event.
- No personal data beyond IDs in event payloads; contact details are never published.
- `priority = visibility` for events that hide a listing. They go to a separate queue with dedicated consumers (NFR-PERF-04).

## 3. Exchanges and queues

| Exchange (topic) | Routing key pattern | Consumers (queue) |
|---|---|---|
| `listing.events` | `listing.<event>` | `search.indexer`, `search.indexer.visibility`, `moderation.intake`, `notification.lifecycle` |
| `search.events` | `search.<event>` | `alert.matcher` |
| `location.events` | `location.<event>` | `search.indexer.location` (replica of areas, lines, stations and postal points; station and postal changes recompute listing distances and areas) |
| `moderation.events` | `moderation.<event>` | `search.indexer.visibility`, `listing.moderation` |
| `profile.events` | `profile.<event>` | `search.indexer`, `messaging` |
| `alert.events` | `alert.<event>` | `notification.dispatch` |
| `messaging.events` | `messaging.<event>` | `notification.dispatch` |

Every queue has a dead-letter queue `<queue>.dlq`. Retry: exponential backoff 1 s → 5 s → 30 s → 2 min → 10 min, then DLQ with an alert.

**As built (Phase 07):** the Core outbox relay (`ListingOutboxRelay`, settings `ListingOutbox:*`) publishes `listing.outbox` rows in `occurred_at` order to `listing.events` (topic, durable), routing key = event type, `MessageId` = event ID, persistent, `mandatory` with publisher confirms; a row is marked published only after the broker confirms (at least once). It locks rows with `FOR UPDATE SKIP LOCKED` and backs off exponentially when the broker is down; the listing commands are unaffected. Search.Indexer declares `search.indexer` (snapshot events) and `search.indexer.visibility` (`listing.paused`, `listing.marked_rented`, `listing.expired`, `listing.removed`), each with retry queues `<queue>.retry.<ms>ms` (message TTL, dead-lettered back to the queue) and `<queue>.dlq`. Retry delays come from `SearchIndexer:RetryDelaysMilliseconds` (default as above); headers `x-shweeain-retry` and `x-shweeain-error` (exception type or `postgres:<SQLSTATE>` only, never message text). Malformed or contract-violating messages and permanent database errors go straight to the DLQ; database or network outages are requeued without spending the retry budget. Not built yet: the DLQ alert and redrive tool, and a parking queue for a relay row the broker keeps refusing (K-37).

**As built (Phase 08):** the relay is now one shared component, `OutboxRelay<TContext>` in BuildingBlocks, used for `listing.outbox` (settings `ListingOutbox:*`) and `location.outbox` (settings `LocationOutbox:*`, exchange `location.events`); each batch runs inside the context's execution strategy (a retried batch is published again, which at-least-once allows). The Location importer writes one event per added or changed record in the same transaction as the import; `Core.Tools publish-location` writes events for every record (initial fill of a new Search database). Search.Indexer binds `search.indexer.location` (with its own retry queues and DLQ) to `location.events`.

## 4. Catalogue

### Listing (`listing.events`)

| Event | Raised when | Payload (main fields) | Priority |
|---|---|---|---|
| `listing.published` v1 | Draft/PendingReview → Active | Full search projection (`SearchListingSnapshot`) | normal |
| `listing.updated` v1 | Non-critical edit of an active listing | Full snapshot | normal |
| `listing.price_changed` v1 | Price, deposit, fees or basis changed | Full snapshot + previous price + `availabilityChanged` flag | normal |
| `listing.availability_changed` v1 | Availability date, occupancy or lease terms changed | Full snapshot | normal |
| `listing.availability_confirmed` v1 | Advertiser confirmed availability | Full snapshot, confirmedAt (it advances the version, so it must carry state — Phase 06 review) | normal |
| `listing.reposted` v1 | Repost | Full snapshot, repostedAt, repostCount | normal |
| `listing.paused` v1 | Active → Paused | listingId | **visibility** |
| `listing.resumed` v1 | Paused → Active | Full snapshot | normal |
| `listing.marked_rented` v1 | → Rented | listingId | **visibility** |
| `listing.expired` v1 | → Expired | listingId | **visibility** |
| `listing.removed` v1 | → Removed (moderation) | listingId, reasonCode | **visibility** |
| `listing.expiry_reminder_due` v1 | ExpiresAt − ReminderDays | listingId, advertiserId, expiresAt | normal |
| `listing.duplicate_suspected` v1 | Duplicate check hit | listingId, candidateIds, score | normal |
| `property.updated` v1 | Location or property attributes changed | propertyId, affected listingIds, new snapshot fields. **Not emitted yet** (no property edit command, K-31); when it is, each live listing also gets a `listing.updated` with its own version, because property versions cannot be ordered against listing versions | normal |

`SearchListingSnapshot` mirrors the `search.room_listing_index` columns (`DATABASE_DESIGN.md` §4), minus derived distance rows, which the indexer computes.

**As built in Phase 06** (`ShweEain.Listing.Application/Snapshots.cs`, written to `listing.outbox`; the relay is Phase 07):

- Snapshot events have `data = { snapshot, extras }` (`extras` is null or holds the event-specific fields above); visibility events have `data = { listingId, reasonCode }`. Enum values are snake_case; unknown is `null`.
- One event per commit: a change of price and availability together is one `listing.price_changed` with `availabilityChanged = true`, so no two events share an `aggregateVersion`.
- Snapshot events are raised only for **active** listings. Edits while paused or under review raise nothing; `listing.resumed` and `listing.published` (approval) carry the then-current state.
- The snapshot holds the block postal code and the property's other occupants. It does not yet hold `area_id` (the postal lookup has no area link, K-32) or Profile/Media-owned fields (advertiser type, verification, photos), which the indexer joins from their own events and defaults to unknown / 0 until they arrive.

Location events (Phase 08) use `aggregateId` = `area:{id}`, `line:{CC}:{code}`, `station:{id}` or `postal:{CC}:{code}` and `aggregateVersion` = the import run ID (import runs are serialised by an advisory lock, so versions only grow). The indexer applies an event only when its version is newer than the stored one. Deletions are not emitted: the importer never deletes master data (stations close through `closedOn`).

### Other contexts

| Event | Producer | Payload | Priority |
|---|---|---|---|
| `moderation.listing_moderated` v1 | Moderation | listingId, decision, reasonCode | visibility (if hiding) |
| `moderation.advertiser_suspended` v1 | Moderation | advertiserId, until | **visibility** |
| `moderation.advertiser_reinstated` v1 | Moderation | advertiserId | normal |
| `search.listing_indexed` v1 | Search.Indexer | listingId, aggregateVersion, trigger (`published`, `reposted`, `updated`…) — raised after the index row is committed, through `search.outbox` | normal |
| `profile.user_blocked` v1 | Profile | userId, blockedUserId | normal |
| `profile.user_unblocked` v1 | Profile | userId, blockedUserId | normal |
| `profile.verification_changed` v1 | Profile | userId, kinds verified | normal |
| `profile.advertiser_type_changed` v1 | Profile | userId, type | normal |
| `location.area_changed` v1 | Location | areaId, key, type, parentId, name {en, my} | normal |
| `location.transit_line_changed` v1 | Location | lineId, code, transportType, colour, name, sortOrder | normal |
| `location.transit_station_changed` v1 | Location | stationId, key, name, point, openedOn, closedOn, lines [{lineCode, stationCode, sequence}] | normal |
| `location.postal_address_changed` v1 | Location | postalCode, point, areaId — **never** street, block or building | normal |
| `alert.matched` v1 | Alerts | savedSearchId, userId, listingId, frequency | normal |
| `messaging.message_received` v1 | Messaging | conversationId, recipientId (no message body) | normal |
| `wanted.request_published` v1 | Wanted | requestId, filter | normal |

## 5. Consumer obligations

1. **Idempotent:** store `(consumer, eventId)` in `<schema>.inbox` in the same transaction as the effect; skip duplicates.
2. **Version-aware:** skip events with `aggregateVersion` ≤ stored version.
3. **Visibility first:** a `visibility` event deletes or hides the index row even if earlier normal events are still queued.
4. **Unknown event types and versions:** log and acknowledge, never crash. A new major version runs side by side until consumers move.
5. **Observability:** every consume emits lag (`now − occurredAt`) as the `shweeain_event_lag_seconds` histogram, labelled by consumer.

**As built (Phase 07, Search.Indexer):** obligations 1 and 2 are met together by `search.index_state`: the version is checked under a row lock in the same transaction as the effect, so a redelivered event is a no-op (no separate `inbox` table; event IDs are not stored). Unknown event types and an `eventVersion` other than 1 are acknowledged and ignored (logged). The snapshot is validated against the published enum sets, ranges and the envelope's listing ID and country before it is written. Obligation 5 (lag histogram) is not built yet; Phase 09 adds it with reconciliation and rebuild.

## 6. Saved-search alert matching

The alert matcher consumes `search.listing_indexed` (trigger `published` or `reposted`), **not** the listing events directly. It then runs each candidate saved search through the **same SQL predicate builder** as the Search API, restricted to `room_listing_index WHERE listing_id = :id`. This gives one implementation of the filter rules (`SEARCH_FILTER_SPECIFICATION.md`), tested once, and guarantees the listing is already searchable when the alert is sent. Candidate saved searches are pre-selected cheaply (country, price basis, station overlap) before the predicate check. Target: alert within 60 s of publish (NFR-PERF-05).

## 7. Reconciliation

A nightly job (Workers) compares `listing.listing(id, version, state)` with `search.room_listing_index(listing_id, aggregate_version, status)` through a Listing query API, and republishes snapshots for any mismatch. A manual `rebuild-search-index` command recreates the read model from scratch (Phase 09).
