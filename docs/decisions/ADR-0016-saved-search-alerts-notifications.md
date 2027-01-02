# ADR-0016 Saved rooms, saved searches and alerts in the Search service; notifications in a Core module; push behind a switch
Status: Accepted · 2026-12-20 (owner approved Phase 16)

**Context:** Phase 16 adds synced favourites (FR-TEN-01), named saved searches with instant or daily alerts that are deduplicated and kept as history (FR-SRCH-17), and push notifications with preferences, history and localisation (FR-NTF-01, BR-11). The agreement sets a target of an alert within 60 s of publication, and makes saved searches and basic alerts free (OBJ-4) and sign-in only. Phase 15 left request matching in Core, scanning the newest 500 requests in memory (K-114), until alerts existed.

The owner answered the scope questions on 2026-12-20:
- full scope: saved rooms, saved searches with alerts, an in-app notification inbox with preferences, device registration for push, and the expiry reminder (Phase 14) delivered as a notification;
- push is built behind a switch with a Firebase Cloud Messaging (FCM) adapter, off by default, until the owner creates a Firebase project; no account or cost is created by Claude;
- each saved search is instant or daily, with a configurable daily cap per user and quiet hours (default 22:00–08:00 Singapore time: pushes wait, the inbox still updates);
- request matching moves to Search, and advertisers are alerted when a new Room Wanted request fits one of their live listings.

**Decision:**
- **Saved Search & Alerts runs in the Search service, with tables in schema `alert`.**
  - DOMAIN_EVENTS §6 requires alert matching to run through the same SQL predicate builder as the Search API, against the read model. Hosting the context anywhere else would mean a second implementation of the filter rules or a cross-service call per match.
  - Search.Api serves the saved rooms and saved searches endpoints (sign-in required); Search.Indexer runs the matcher. The `alert` schema (created in `01-init.sh` from the start) keeps the context's tables apart from the read model; the Search role is granted it by migration.
  - The planned Workers host is not built; the matcher moves there if it ever needs its own scaling.
- **Saved rooms** (`alert.saved_listing`): at most `Alerts:MaxSavedListings` (500) per person. Only a live listing can be saved. A saved listing that is no longer live stays in the list, shown as unavailable, until the person removes it or `Alerts:UnavailableRetentionDays` (90) pass.
- **Saved searches** (`alert.saved_search`): a name (1–60 characters, screened for invisible characters), a SearchFilter v1 checked by the same validator as search, a frequency (`instant` or `daily`) and an alerts on/off switch; at most `Alerts:MaxSavedSearches` (10) per person. The postal-code point is resolved when the search is saved, so matching needs no lookup.
- **Matching.**
  - When the indexer makes a listing visible (a new row in the read model: published, reposted, resumed or approved), it adds the listing to `alert.listing_candidate` in the same transaction.
  - The matcher (`AlertMatcher`, in Search.Indexer) takes candidates in batches. For each batch it checks the saved searches with alerts on, pre-filtered by country, pricing basis and maximum price, in chunks of `Alerts:MatchChunkSize` (50) filters per SQL statement. Each filter runs as `<the search WHERE clause> AND listing_id = ANY(:batch)`, with the owner as viewer. Blocks apply both ways: an advertiser the owner blocked, or one who blocked the owner, never alerts them.
  - The owner's own listings never alert them.
  - **Deduplication:** one alert per saved search and listing, ever (`alert.alert_delivery`, unique). A repost or a listing shown again after a pause does not alert the same search twice. This is stricter than the "offer version" in DOMAIN_MODEL §6, which would re-alert on every repost.
  - Each match writes `alert.matched` v1 to `alert.outbox` in the same transaction as the delivery row. A relay publishes it to the `alert.events` exchange.
- **Room Wanted matching moves to Search.**
  - The Wanted module now has an outbox (`wanted.outbox` → `wanted.events`). `wanted.request_published` v1 carries the request's ID, owner, country, expiry and its criteria as a SearchFilter v1. It is written whenever an active request is posted, edited, resumed, reposted or approved; Search queues the request for advertiser alerts when it becomes active and again when its filter or publication time changes. `wanted.request_withdrawn` v1 is written whenever a request stops being active.
  - The indexer keeps `search.wanted_request`, version-checked like listings.
  - `GET /search/v1/listings/{listingId}/wanted-matches` lists the IDs of the requests that fit one of the caller's own live listings: the active requests' filters run against that listing in chunks, newest first, returning at most `Alerts:WantedMatchLimit` (50) and checking at most `Alerts:WantedMatchMaxScan` (2000) requests, with its own per-user limit `Alerts:WantedMatchesPerMinute` (10). The app then loads the requests from `GET /wanted/v1/requests/batch?ids=` (at most 50 IDs). Core keeps one renderer for requests; `GET /wanted/v1/requests/matching` is removed (closes the scan-limit part of K-114).
  - A newly published request adds `alert.wanted_candidate`. The matcher runs the request's filter as a search, excluding the requester's own listings, listings of advertisers the requester blocked and advertisers who blocked the requester. It then alerts each advertiser with a live listing that fits (their newest fitting listing, at most `Alerts:WantedMaxListings` advertisers), once per request and advertiser (`alert.wanted_alert`, unique).
- **Notifications are a Core module (schema `notification`).**
  - BOUNDED_CONTEXTS places Notification in Messaging.Api, which arrives with messaging in Phase 17. Until then, Core.Api hosts it behind the module rules of ADR-0011: no reference to other modules, ports in Core.Api.
  - A RabbitMQ consumer in Core.Api takes `alert.matched` (from `alert.events`) and `listing.expiry_reminder_due` (from `listing.events`). It retries with backoff, then sends the message to a dead-letter queue. Idempotency uses the source event ID, which is unique per notification.
  - The inbox (`notification.notification`) keeps structured data: kind, IDs, the saved search's name. The app renders the text in the reader's language. Items are deleted after `Notifications:RetentionDays` (90), and an account deletion removes them all.
  - **Preferences** (`notification.preference`): push on or off, and a switch each for saved-search alerts, room request alerts and expiry reminders. Everything is on until changed. The inbox always records; preferences govern only push.
  - **Devices** (`notification.device`): an FCM registration token per app install, with platform and language. A person has at most `Notifications:MaxDevicesPerUser` (10) devices; registering an 11th drops the one seen longest ago. A token the push service reports as unregistered is deleted. The API to unregister on sign-out exists; the app calls it once it has a real token (K-122). Account deletion stops pushes first and then removes all devices and inbox items.
- **Push delivery.**
  - A dispatcher sends pending pushes in the device's language (English or Myanmar templates). It claims due rows in one short transaction, sends with no transaction open, and settles in a second one; a claim older than `Notifications:PushClaimLeaseSeconds` (1800) is settled as failed, never sent again. A push shows a generic title and the public listing title, never the saved search's name (lock screen).
  - **Amended 2026-12-29** (owner's wish): a push also carries what the public sees of the ad: price with its basis, nearest MRT, title and the website's preview picture; the digest names the first three rooms. Read when it is sent (port `INotificationListingDirectory`, no transaction open), so price and picture are current. An ad that is not online has no price, station or picture, and its title goes to its advertiser only. If the ad cannot be read, the push goes out without details.
  - FCM answers delete a device only when FCM names the token (`UNREGISTERED`, or `INVALID_ARGUMENT` about the token); any other error is a failed push.
    - Quiet hours (`Notifications:QuietHoursStart` / `End`, `Notifications:TimeZone`) postpone a push to the end of the quiet period.
    - The daily cap (`Notifications:MaxPushesPerDay`, 10) skips further pushes that day; the inbox keeps them.
    - Daily saved searches are sent as one digest push a day at `Notifications:DigestTime` (19:00). The cap counts pushes by their push ID, which the rows of one digest share.
  - `Push:Enabled` is false by default. While it is off, nothing is sent and pushes are marked `off`.
  - The FCM adapter uses the HTTP v1 API with a service-account key file whose path comes from configuration. The key is a secret, never committed. FCM delivers to iOS through APNs once the owner adds an APNs key in Firebase. The app has a registration point; the Firebase SDK and its config files are added when the project exists (K-122).

- **Amendment 2026-12-26 (Phase 22):** the app has the Firebase SDK and registers by **Firebase installation ID**, sent as `fid`; FCM's registration tokens are deprecated. `notification.device.token` holds that ID. Automatic registration is off: Google is contacted only after sign-in and permission. The ID survives a sign-out, so the app ends the registration at sign-out, and at the next start when that failed.

**Consequences:**
- Alerts reach the inbox now. Push needs the owner's Firebase project and a device test.
- The 60 s alert target depends on the matcher's poll interval (`Alerts:PollIntervalMilliseconds`, 2000) and the number of saved searches. Matching cost grows with saved searches × new listings; no benchmark has been run yet (K-121).
- Search now hosts a second context, and its role reaches two schemas. Wanted and Search are coupled only by events.
- Notification moves to Messaging.Api in Phase 17 if that service is built as planned. Its tables and events stay the same.
