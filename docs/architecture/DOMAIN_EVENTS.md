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
| `listing.events` | `listing.<event>` | `search.indexer`, `search.indexer.visibility`, `moderation.intake`, `notification.dispatch` (`listing.expiry_reminder_due`, Phase 16) |
| `search.events` | `search.<event>` | none yet (the Phase 16 matcher reads `alert.listing_candidate` instead, §6) |
| `wanted.events` | `wanted.<event>` | `search.indexer` (Phase 16: `wanted.request_published` / `withdrawn` keep `search.wanted_request`) |
| `location.events` | `location.<event>` | `search.indexer.location` (replica of areas, lines, stations and postal points; station and postal changes recompute listing distances and areas) |
| `moderation.events` | `moderation.<event>` | `search.indexer.visibility`, `listing.moderation` |
| `profile.events` | `profile.<event>` | `search.indexer.profile` (block lists and account deletions, Phase 11). Messaging reads blocks through a port instead (Phase 17) |
| `alert.events` | `alert.<event>` | `notification.dispatch` |
| `messaging.events` | `messaging.<event>` | `notification.dispatch` (built Phase 17: routing key `messaging.message_received`) |

Every queue has a dead-letter queue `<queue>.dlq`. Retry: exponential backoff 1 s → 5 s → 30 s → 2 min → 10 min, then DLQ with an alert.

**As built (Phase 07):** the Core outbox relay (`ListingOutboxRelay`, settings `ListingOutbox:*`) publishes `listing.outbox` rows in `occurred_at` order to `listing.events` (topic, durable), routing key = event type, `MessageId` = event ID, persistent, `mandatory` with publisher confirms; a row is marked published only after the broker confirms (at least once). It locks rows with `FOR UPDATE SKIP LOCKED` and backs off exponentially when the broker is down; the listing commands are unaffected. Search.Indexer declares `search.indexer` (snapshot events) and `search.indexer.visibility` (`listing.paused`, `listing.marked_rented`, `listing.expired`, `listing.removed`), each with retry queues `<queue>.retry.<ms>ms` (message TTL, dead-lettered back to the queue) and `<queue>.dlq`. The notification and report consumers of Core.Api name their one retry queue the same way, so a changed delay gets a new queue (K-186). Retry delays come from `SearchIndexer:RetryDelaysMilliseconds` (default as above); headers `x-shweeain-retry` and `x-shweeain-error` (exception type or `postgres:<SQLSTATE>` only, never message text). Malformed or contract-violating messages and permanent database errors go straight to the DLQ; database or network outages are requeued without spending the retry budget. Not built yet: the DLQ alert and redrive tool, and a parking queue for a relay row the broker keeps refusing (K-37).

**As built (Phase 08):** the relay is now one shared component, `OutboxRelay<TContext>` in BuildingBlocks, used for `listing.outbox` (settings `ListingOutbox:*`) and `location.outbox` (settings `LocationOutbox:*`, exchange `location.events`); each batch runs inside the context's execution strategy (a retried batch is published again, which at-least-once allows). The Location importer writes one event per added or changed record in the same transaction as the import; `Core.Tools publish-location` writes events for every record (initial fill of a new Search database). Search.Indexer binds `search.indexer.location` (with its own retry queues and DLQ) to `location.events`.

**As built (Phase 11):** `profile.outbox` uses the shared relay (settings `ProfileOutbox:*`, exchange `profile.events`). `aggregateId` = user ID; `aggregateVersion` = the profile's blocks version, which grows with every block change, and `account_deleted` takes the next version, so it is always the newest event of the user. Search.Indexer binds `search.indexer.profile` (own retry queues and DLQ; covered by the redrive tool and the DLQ monitor) and keeps `search.user_block` plus `search.user_block_state` (last version, deletion tombstone): a snapshot replaces the user's rows only when its version is newer; after `account_deleted` every later event of that user is stale. Snapshots with more than 5000 entries, a self block or a mismatched user are refused to the DLQ. `Core.Tools publish-profile-blocks` writes a new snapshot for every profile (rebuild of the replica).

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
| `listing.held_for_review` v1 | A live listing's edit is flagged and the listing moves to PendingReview (Phase 14, ADR-0014). Not raised when the listing was paused (already hidden) | listingId | **visibility** |
| `listing.snapshot_republished` v1 | Reconciliation or rebuild (Phase 09) re-sends an active listing's current state; **no state change**, same `aggregateVersion` as the last event | Full snapshot | normal |
| `listing.hidden_republished` v1 | Reconciliation or rebuild re-sends that a listing is not active (paused, rented, expired, removed, archived, under review, rejected); same `aggregateVersion` | listingId | **visibility** |
| `listing.availability_check_due` v1 (2026-12-30) | The advertiser is asked whether the room is still available (`step: ask`), or the ad was paused because they did not answer (`step: paused`, together with `listing.paused`). Delivered as an `expiry_reminder` notification with `step`; Search ignores it | listingId, advertiserId, step | normal |
| `listing.expiry_reminder_due` v1 | ExpiresAt − `Listing:ExpiryReminderDays`, once per validity (built in Phase 14 by the maintenance worker; delivered as push in Phase 16; Search ignores it) | listingId, advertiserId, expiresAt | normal |
| `listing.duplicate_suspected` v1 | Duplicate check hit | listingId, candidateIds, score | normal |
| `property.updated` v1 | Location or property attributes changed | propertyId, affected listingIds, new snapshot fields. **Not emitted yet** (no property edit command, K-31); when it is, each live listing also gets a `listing.updated` with its own version, because property versions cannot be ordered against listing versions | normal |

`SearchListingSnapshot` mirrors the `search.room_listing_index` columns (`DATABASE_DESIGN.md` §4), minus derived distance rows, which the indexer computes.

**As built in Phase 06** (`ShweEain.Listing.Application/Snapshots.cs`, written to `listing.outbox`; the relay is Phase 07):

- Snapshot events have `data = { snapshot, extras }` (`extras` is null or holds the event-specific fields above); visibility events have `data = { listingId, reasonCode }`. Enum values are snake_case; unknown is `null`.
- One event per commit: a change of price and availability together is one `listing.price_changed` with `availabilityChanged = true`, so no two events share an `aggregateVersion`.
- Snapshot events are raised only for **active** listings. Edits while paused or under review raise nothing; `listing.resumed` and `listing.published` (approval) carry the then-current state.
- The snapshot holds the block postal code and the property's other occupants. It does not yet hold `area_id` (the postal lookup has no area link, K-32) or Profile/Media-owned fields (advertiser type, verification, photos), which the indexer joins from their own events and defaults to unknown / 0 until they arrive.

**As built in Phase 14** (ADR-0014):
- Advertiser edits (`PUT /listings/v1/my-listings/{id}`) raise `listing.updated`, `listing.price_changed` or `listing.availability_changed` with the full snapshot, as before. A flagged edit replaces that event with `listing.held_for_review`, so a commit still raises one event.
- Approval of a listing that was published before, and resubmission with review mode `None`, raise `listing.published`, recorded as a `reinstated` publication that keeps the original `expiresAt`.
- Search binds `listing.held_for_review` to its visibility queue. It ignores `listing.expiry_reminder_due` like any unknown type.


Location events (Phase 08) use `aggregateId` = `area:{id}`, `line:{CC}:{code}`, `station:{id}` or `postal:{CC}:{code}` and `aggregateVersion` = the import run ID (import runs are serialised by an advisory lock, so versions only grow). The indexer applies an event only when its version is newer than the stored one. Deletions are not emitted: the importer never deletes master data (stations close through `closedOn`).

### Other contexts

| Event | Producer | Payload | Priority |
|---|---|---|---|
| `moderation.listing_moderated` v1 | Moderation | listingId, decision, reasonCode | visibility (if hiding) |
| `moderation.advertiser_suspended` v1 | Moderation | advertiserId, until | **visibility** |
| `moderation.advertiser_reinstated` v1 | Moderation | advertiserId | normal |
| `search.listing_indexed` v1 | Search.Indexer | listingId, aggregateVersion, trigger (`published`, `reposted`, `updated`…) — raised after the index row is committed, through `search.outbox` | normal |
| `profile.blocks_changed` v1 | Profile | userId, blockedUserIds (the **whole** list, a snapshot, sorted; replaces the planned `user_blocked` / `user_unblocked` pair) | normal |
| `profile.account_deleted` v1 | Profile | userId — consumers delete what they hold for the user; the relay never parks it | normal |
| `profile.verification_changed` v1 | Profile | userId, kinds verified | normal |
| `profile.advertiser_changed` v1 (built Phase 12; replaces the planned `advertiser_type_changed`) | Profile | userId, advertiserType, contactVerified, verifiedChannels (kinds of confirmed contact tenants can see, named like a listing's contact channels; since 2026-12-29, K-79; events without it earn no badge) — written only when one of them changes; shares the user's profile version counter; the republisher sends a snapshot. Search keeps it in `search.advertiser` | normal |
| `location.area_changed` v1 | Location | areaId, key, type, parentId, name {en, my} | normal |
| `location.transit_line_changed` v1 | Location | lineId, code, transportType, colour, name, sortOrder | normal |
| `location.transit_station_changed` v1 | Location | stationId, key, name, point, openedOn, closedOn, lines [{lineCode, stationCode, sequence}] | normal |
| `location.postal_address_changed` v1 | Location | postalCode, point, areaId — **never** street, block or building | normal |
| `alert.matched` v1 (built Phase 16) | Search.Indexer (Saved Search & Alerts, `alert.outbox`) | kind (`saved_search` or `wanted_request`), userId (the person to notify), listingId, frequency (`instant`/`daily`); for `saved_search` also savedSearchId, savedSearchName, titleEn, titleMy; for `wanted_request` also requestId. Aggregate = the saved search or the request. Core's Notification consumer records one inbox item per event ID | normal |
| `messaging.message_received` v1 (built Phase 17) | Messaging (`messaging.outbox`) | conversationId, recipientId, subjectKind (`listing` or `wanted_request`), subjectId — never the text or the sender. Written only for the first message the recipient has not read since they last read the conversation, and again when the last one is at least `Messaging:NotifyAgainAfterMinutes` (15) old, so a burst gives one push. Core's Notification consumer records it as kind `message_received` (push only, not in the inbox) | normal |
| `wanted.request_published` v1 (built Phase 16) | Wanted (`wanted.outbox`) | requestId, ownerId, countryCode, publishedAt, expiresAt, filter (SearchFilter v1; null for an existing tenant's ad, which never matches). Written whenever an active request is posted, edited, resumed, reposted or approved; aggregateVersion = the ad's version | normal |
| `wanted.request_withdrawn` v1 (built Phase 16) | Wanted | requestId — the request stopped being active (paused, found, expired, archived, rejected, deleted, account deleted) | normal |

## 5. Consumer obligations

1. **Idempotent:** store `(consumer, eventId)` in `<schema>.inbox` in the same transaction as the effect; skip duplicates.
2. **Version-aware:** skip events with `aggregateVersion` ≤ stored version.
3. **Visibility first:** a `visibility` event deletes or hides the index row even if earlier normal events are still queued.
4. **Unknown event types and versions:** log and acknowledge, never crash. A new major version runs side by side until consumers move.
5. **Observability:** every consume emits lag (`now − occurredAt`) as the `shweeain_event_lag_seconds` histogram, labelled by consumer.

**As built (Phase 07, Search.Indexer):** obligations 1 and 2 are met together by `search.index_state`: the version is checked under a row lock in the same transaction as the effect, so a redelivered event is a no-op (no separate `inbox` table; event IDs are not stored). Unknown event types and an `eventVersion` other than 1 are acknowledged and ignored (logged). The snapshot is validated against the published enum sets, ranges and the envelope's listing ID and country before it is written. Obligation 5 (lag histogram) is not built yet; Phase 09 adds it with reconciliation and rebuild.

**As built (Phase 09):** the outbox relay adds the header `x-shweeain-occurred-at` (the event's `occurredAt` in Unix milliseconds) to every message. Search.Indexer records `shweeain.event.lag` (seconds, exported as `shweeain_event_lag_seconds`, label `queue`) for each **applied** message — stale and ignored ones are not lag; label `replay=true` for `*_republished` events and redriven messages (header `x-shweeain-redriven`), which the index-sync objective (p95 < 5 s) leaves out — falling back to the AMQP timestamp (whole seconds) when the header is missing; clock skew that makes the lag negative records 0. It also counts messages by queue and outcome (`shweeain.search.indexer.processed`) and polls each dead-letter queue's depth (`shweeain.search.indexer.dlq`, every `SearchIndexer:DeadLetterCheckSeconds`, error log when it grows; a failing check is logged and retried, never stops the indexer). Operators move dead-lettered messages back with `Search.Indexer redrive <queue> [max]` after fixing the cause: the retry and error headers are stripped, each message is publisher-confirmed before it leaves the DLQ.

**Relay parking (Phase 09, K-37):** a row the broker refuses (returned as unroutable or nacked) counts an attempt; after `<Outbox>:MaxAttempts` (default 20) it is parked — skipped, so later rows go out — and counted by the gauge `shweeain.outbox.parked` with an error log. Broker or network outages never count as attempts, so an outage cannot park healthy rows. **Visibility rows are never parked** (`OutboxDefinition.NeverParkCondition`, `priority = 'visibility'` for the listing outbox): a hide must not be given up (THREAT_MODEL T-03), so a refused visibility row keeps being retried and blocks the rows behind it until the cause is fixed. Rows that counted attempts under the pre-Phase-09 relay (which also counted outages) may be parked on upgrade: run `outbox-unpark` once after deploying. `Core.Tools outbox-unpark listing|location` resets the attempts once the cause is fixed. A parked row breaks per-aggregate ordering only in the sense that later events of the same listing go out first; the indexer's version check keeps the newest state either way, and reconciliation repairs a gap.

## 6. Saved-search alert matching

The alert matcher consumes `search.listing_indexed` (trigger `published` or `reposted`), **not** the listing events directly. It then runs each candidate saved search through the **same SQL predicate builder** as the Search API, restricted to `room_listing_index WHERE listing_id = :id`. This gives one implementation of the filter rules (`SEARCH_FILTER_SPECIFICATION.md`), tested once, and guarantees the listing is already searchable when the alert is sent. Candidate saved searches are pre-selected cheaply (country, price basis, station overlap) before the predicate check. Target: alert within 60 s of publish (NFR-PERF-05).

**As built (Phase 16, ADR-0016):** the matcher does not consume `search.listing_indexed`. When the indexer adds a listing to the read model, it inserts `alert.listing_candidate` in the same transaction; a new request inserts `alert.wanted_candidate`. `AlertMatcher` in Search.Indexer polls every `Alerts:PollIntervalMilliseconds` (2000), takes `CandidateBatchSize` (100) candidates and runs the saved searches with alerts on (pre-filtered by country, price basis and maximum price in SQL, then by price and station distance in memory, `MatchPrefilter`) in chunks of `MatchChunkSize` (50) through the search SQL with `listing_id = ANY(:batch)` and the search owner as viewer, so blocks apply. Deduplication is one alert per saved search and listing (`alert.alert_delivery`) and per request and advertiser (`alert.wanted_alert`); each new delivery writes `alert.matched` to `alert.outbox` in the same transaction. Matching was measured in Phase 21 with 10,000 saved searches (`PHASE_21_PERFORMANCE.md`); the push itself was not.

## 7. Reconciliation

A nightly job (Workers) compares `listing.listing(id, version, state)` with `search.room_listing_index(listing_id, aggregate_version, status)` through a Listing query API, and republishes snapshots for any mismatch. A manual `rebuild-search-index` command recreates the read model from scratch (Phase 09).

**As built (Phase 09):** both are operator commands of `Core.Tools` (it runs as the migrator role and may read the Listing module and the search schema); scheduling the nightly run belongs to the deployment (Phase 21) or the Workers host.

- `reconcile-search [--fix]` walks `search.index_state` (with the version of each listing's `room_listing_index` row) and `listing.listing` (every state but draft) in ID windows: each window's index page is read **before** the source rows of the same ID range, so a listing published while it runs can only look "behind" (harmless), never like an orphan. Memory stays at one page per side. Decisions (`ReconciliationPlanner.Classify`):
  - **republish** — the index is behind: listing missing from the index (also a hidden one, so the index records its version as a tombstone and an older snapshot still queued somewhere can never show it), or indexed at an older version. `--fix` writes `listing.snapshot_republished` / `listing.hidden_republished` with the listing's current version to `listing.outbox` (100 listings per transaction; missing listings, drafts and active listings without their property are skipped and counted).
  - **rewind** — same version but a different state (visible vs hidden, or a missing or outdated read-model row), or the index **ahead** of the source (a forged or replayed event, THREAT_MODEL T-26; reported separately, exit code 4 without `--fix`). A republished event at the source version would be skipped as stale, so `--fix` first lowers `index_state.last_version` to `source version − 1` (never raises it), then republishes.
  - **orphans** — visible index rows with no source listing: `--fix` checks once more that the listing does not exist, then — only if the index state is still what was observed (row lock) — deletes the row and its distances and marks the listing hidden **at the same version** (no invented version, so a real later event still applies).
- `rebuild-search-index --confirm <database>@<host>` rewrites the read model **in place** — search keeps serving the current rows meanwhile: it resets the location replica versions to 0 and republishes every location record, rewinds and republishes **every non-draft listing** (snapshots for active ones, hidden events for the rest, which keeps their tombstones), and hides orphan rows. Every row and distance is rewritten as the indexer works through the events; it is safe to run again after an interruption.
- Both commands print their target and write an audit log line (`ShweEain.Core.Tools.Audit`: action, OS user, machine, target) before changing anything, as does `outbox-unpark`, until the admin audit log exists (Phase 20).- Only Search consumes the two `*_republished` events; they must never trigger saved-search alerts or advertiser notifications.
