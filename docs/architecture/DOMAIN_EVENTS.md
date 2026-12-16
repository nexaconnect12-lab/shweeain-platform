# Domain and Integration Events

Status: **Phase 01 draft, 2026-12-16 — awaiting owner review.** Transport: ADR-0005 (transactional outbox → RabbitMQ).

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
| `listing.events` | `listing.<event>` | `search.indexer`, `search.indexer.visibility`, `alert.matcher`, `moderation.intake`, `notification.lifecycle` |
| `location.events` | `location.<event>` | `search.indexer` (station changes trigger distance recompute) |
| `moderation.events` | `moderation.<event>` | `search.indexer.visibility`, `listing.moderation` |
| `profile.events` | `profile.<event>` | `search.indexer`, `messaging` |
| `alert.events` | `alert.<event>` | `notification.dispatch` |
| `messaging.events` | `messaging.<event>` | `notification.dispatch` |

Every queue has a dead-letter queue `<queue>.dlq`. Retry: exponential backoff 1 s → 5 s → 30 s → 2 min → 10 min, then DLQ with an alert.

## 4. Catalogue

### Listing (`listing.events`)

| Event | Raised when | Payload (main fields) | Priority |
|---|---|---|---|
| `listing.published` v1 | Draft/PendingReview → Active | Full search projection (`SearchListingSnapshot`) | normal |
| `listing.updated` v1 | Non-critical edit of an active listing | Full snapshot | normal |
| `listing.price_changed` v1 | Price, deposit, fees or basis changed | Full snapshot + previous price | normal |
| `listing.availability_changed` v1 | Availability date, occupancy or lease terms changed | Full snapshot | normal |
| `listing.availability_confirmed` v1 | Advertiser confirmed availability | listingId, confirmedAt | normal |
| `listing.reposted` v1 | Repost | Full snapshot, repostedAt, repostCount | normal |
| `listing.paused` v1 | Active → Paused | listingId | **visibility** |
| `listing.resumed` v1 | Paused → Active | Full snapshot | normal |
| `listing.marked_rented` v1 | → Rented | listingId | **visibility** |
| `listing.expired` v1 | → Expired | listingId | **visibility** |
| `listing.removed` v1 | → Removed (moderation) | listingId, reasonCode | **visibility** |
| `listing.expiry_reminder_due` v1 | ExpiresAt − ReminderDays | listingId, advertiserId, expiresAt | normal |
| `listing.duplicate_suspected` v1 | Duplicate check hit | listingId, candidateIds, score | normal |
| `property.updated` v1 | Location or property attributes changed | propertyId, affected listingIds, new snapshot fields | normal |

`SearchListingSnapshot` mirrors the `search.room_listing_index` columns (`DATABASE_DESIGN.md` §4), minus derived distance rows, which the indexer computes.

### Other contexts

| Event | Producer | Payload | Priority |
|---|---|---|---|
| `moderation.listing_moderated` v1 | Moderation | listingId, decision, reasonCode | visibility (if hiding) |
| `moderation.advertiser_suspended` v1 | Moderation | advertiserId, until | **visibility** |
| `moderation.advertiser_reinstated` v1 | Moderation | advertiserId | normal |
| `profile.verification_changed` v1 | Profile | userId, kinds verified | normal |
| `profile.advertiser_type_changed` v1 | Profile | userId, type | normal |
| `location.transit_station_changed` v1 | Location | stationId, point, lines, opened_on, closed_on | normal |
| `alert.matched` v1 | Alerts | savedSearchId, userId, listingId, frequency | normal |
| `messaging.message_received` v1 | Messaging | conversationId, recipientId (no message body) | normal |
| `wanted.request_published` v1 | Wanted | requestId, filter | normal |

## 5. Consumer obligations

1. **Idempotent:** store `(consumer, eventId)` in `<schema>.inbox` in the same transaction as the effect; skip duplicates.
2. **Version-aware:** skip events with `aggregateVersion` ≤ stored version.
3. **Visibility first:** a `visibility` event deletes or hides the index row even if earlier normal events are still queued.
4. **Unknown event types and versions:** log and acknowledge, never crash. A new major version runs side by side until consumers move.
5. **Observability:** every consume emits lag (`now − occurredAt`) as the `shweeain_event_lag_seconds` histogram, labelled by consumer.

## 6. Reconciliation

A nightly job (Workers) compares `listing.listing(id, version, state)` with `search.room_listing_index(listing_id, aggregate_version, status)` through a Listing query API, and republishes snapshots for any mismatch. A manual `rebuild-search-index` command recreates the read model from scratch (Phase 09).
