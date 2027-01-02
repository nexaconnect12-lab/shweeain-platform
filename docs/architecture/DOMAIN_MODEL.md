# Domain Model

Status: **Approved by owner 2026-12-16 (Phase 01).** Terms are defined in `BOUNDED_CONTEXTS.md` §3. Implementation: Phase 06 (Listing), 05 (Location), 15 (Wanted), 12 (Profile).

Conventions: aggregates are the unit of consistency and of the outbox event. Value objects are immutable. Every "unknown-capable" attribute is modelled as an explicit enum with `Unknown`, or as `Known<T>` (`Unknown | Value(T)`), never as a nullable that code may coerce to zero or false.

## 1. Listing context

```mermaid
classDiagram
  class Property {
    PropertyId
    AdvertiserId
    PropertyType  HDB|Condo|Apartment|Landed|ShopHouse|Other
    FlatType  1R..5R|Exec|Jumbo|NotApplicable|Unknown
    FloorAreaSqm  Known~decimal~
    Address  (postal, block, street, building, unit*)
    GeoPoint  approximate public point
    OwnerStaying  Yes|No|Unknown
    OtherOccupants  Known~int~
  }
  class Room {
    RoomId
    RoomType  Master|Common|Junior|Study|Studio|Utility|Other
    BathroomType  Attached|Shared|Unknown
    BedType  Single|SuperSingle|Queen|King|Bunk|None|Unknown
    Furnishing  Full|Partial|None|Unknown
    MaxOccupancy  Known~int~
  }
  class RentalOffer {
    OfferId
    Arrangement  WholeRoom|SharedRoom|BedSpace|EntireProperty
    Price  Money + PricingBasis + PricePeriod
    Deposit  Required(amount|months)|None|Unknown
    AgentFee  Required(amount)|None|Unknown
    Utilities  Included|Separate(amount?)|Unknown
    Occupancy  max, current, available
    Terms  availableFrom, minLeaseMonths, maxLeaseMonths
    HouseRules  cooking, smoking, visitors, pets, for gender (male, female, both), couples, air-con use…
    AmenityIds
  }
  class Listing {
    ListingId
    State
    Title, Description  (my, en)
    MediaIds ordered, cover
    ContactPreferences
    PublishedAt, ExpiresAt, AvailabilityConfirmedAt, AvailabilityAskedAt
    Version
  }
  Property "1" *-- "1..*" Room
  RentalOffer "1" --> "1..*" Room : covers
  Listing "1" --> "1" RentalOffer
```

### Aggregates and boundaries

| Aggregate | Root | Contains | Why this boundary |
|---|---|---|---|
| `Property` | Property | Rooms | Rooms cannot exist without a property; occupancy totals are checked per property |
| `Listing` | Listing | RentalOffer (as an entity), PublicationHistory, RepostHistory | The offer and its publication state change together; one transaction per publish, repost, price change |

`Listing` holds `PropertyId` and `RoomId`s by reference. Changing a property's details (e.g. MRT-relevant postal code) raises `PropertyUpdated`, and the listing's search projection is refreshed by the indexer.

### Value objects

| VO | Rules |
|---|---|
| `Money(amount, currency)` | `amount ≥ 0`, two decimals, ISO 4217 currency from country configuration |
| `Price(money, basis, period)` | Basis and period are mandatory. `per_bed` only with `BedSpace`; `per_property` only with `EntireProperty`. Period is `monthly` only in the MVP (other values rejected); the field exists so data and API are explicit and ready for other markets |
| `Known<T>` | `Unknown` or a value. Comparisons against `Unknown` are false for both positive and negative filters |
| `DepositTerms` | `Required(amount?, months?)` — at least one of amount or months; `None`; `Unknown` |
| `Occupancy(max, current)` | Both `Known<int>`. If both known: `0 ≤ current ≤ max`, and `available = max − current`, otherwise `available` is Unknown |
| `LeaseTerms(availableFrom, minMonths?, maxMonths?)` | `min ≤ max` when both known |
| `GeoPoint` | WGS84. The public point is the building or block, never the unit |
| `LocalizedText(my?, en?)` | At least one language. Myanmar text must be Unicode (ADR-0009); Zawgyi input is not detected or converted (D-12) |

### Listing lifecycle (state machine)

```mermaid
stateDiagram-v2
  [*] --> Draft
  Draft --> [*] : delete
  Draft --> PendingReview : submit (risk score ≥ threshold)
  Draft --> Active : submit (auto-publish, D-11)
  PendingReview --> Active : approve
  PendingReview --> Rejected : reject
  Rejected --> Draft : edit
  Active --> Paused : pause
  Paused --> Active : resume
  Active --> Paused : no answer whether still available (7 days)
  Active --> Rented : mark rented
  Paused --> Rented : mark rented
  Active --> Expired : validity elapsed
  Paused --> Expired : validity elapsed
  Expired --> Active : repost
  Rented --> Active : repost
  Active --> Active : repost (after cooldown)
  Expired --> Archived
  Rented --> Archived
  Paused --> Archived
  Rejected --> Archived
  Active --> Removed : moderation
  Paused --> Removed : moderation
  Removed --> [*]
  Archived --> [*]
```

### Invariants (enforced in the aggregate; each has a unit test in Phase 06)

| ID | Invariant |
|---|---|
| INV-01 | A listing can be published only with: arrangement, price with basis and period, location, at least one room, availability date, contact preference, and the advertiser declarations accepted |
| INV-02 | At most one listing in state `Active`, `Paused` or `PendingReview` per rental offer. Offer identity is `offer_key = hash(property_id, sorted room_ids, arrangement)`. Bed spaces in one room are one offer: a single bed-space listing per room carries all its spaces in `available_spaces` |
| INV-03 | Repost requires explicit confirmation of current price and availability in the same command, keeps `ListingId`, and appends to repost history |
| INV-04 | Repost of an `Active` listing is rejected while `now < lastRepostedAt + RepostCooldown` (configuration, default 24 h) |
| INV-05 | `ExpiresAt` = the later of `PublishedAt (or RepostedAt) + ValidityPeriod` (30 days) and the move-in date + `DaysAfterMoveIn` (7), but never later than `PublishedAt (or RepostedAt) + MaxValidityDays` (90); all configuration. A new move-in date moves it; ads published before 2026-12-30 keep theirs until edited or reposted. Room requests follow the same rule |
| INV-06 | Occupancy caps apply to the **whole property**, not to one offer. On publish, resume and repost, the `PropertyOccupancyPolicy` domain service sums `max_occupancy` across all the property's live offers (including the one being published) plus `Property.OtherOccupants` (people living there who are not advertised, including the owner household when `OwnerStaying = Yes`). If the total exceeds the regulatory rule in force for the country, property type and size band (ADR-0008), publishing is **blocked** with an explanation. If an offer's `max_occupancy` is unknown, or no approved rule applies, publishing proceeds and the listing is flagged for review. The check runs inside the publish transaction with a lock on the property row, so two concurrent publishes cannot both pass |
| INV-07 | Every HDB listing (all arrangements) must satisfy the minimum lease from rule data (`min_lease_months`, currently 6, C-01). HDB room rental (arrangement ≠ EntireProperty) must say whether the owner lives there; yes and no both pass (owner, 2026-12-30, K-212). Other HDB eligibility rules are added as rule data after legal review (C-01, D-19) |
| INV-08 | Only `Draft` and `Rejected` listings are edited freely. Editing an `Active` listing's price, availability or occupancy raises a specific event; other edits raise `ListingUpdated` |
| INV-09 | An advertiser of type Agent must have a CEA registration number on the profile before publishing (C-05) |
| INV-10 | The unit number is stored but never part of the public projection unless the advertiser opts in |
| INV-11 | A listing of a suspended advertiser cannot be published, resumed or reposted |

### Duplicate prevention (FR-LST-11)

Within the advertiser: blocked by INV-02. Across advertisers: a `DuplicateCandidate` check on publish compares postal code + unit hash + room type + price band + perceptual image hashes (Phase 13). A hit does not block; it raises `DuplicateSuspected` for moderation.

## 2. Location & Transit context

| Entity | Key fields |
|---|---|
| `Country` | code, currency, time zone, default languages, address format, active flag |
| `Area` (hierarchical) | id, country, parent, type (region / planning area / district), names (`my`, `en`), boundary polygon (optional) |
| `TransitLine` | id, country, code (`NSL`), transport type (`mrt`, `lrt`, …), colour, names |
| `TransitStation` | id, country, names, location point, opened_on, closed_on |
| `StationLine` | station, line, station code on that line (`NS24`), sequence. An interchange has several rows |
| `PostalLookup` | postal code → block, street, building, point (from the licensed source, D-08) |

## 3. Reference Data context

| Entity | Notes |
|---|---|
| `Amenity` | id, category, names, icon key, active flag, sort order |
| `RegulatoryRule` | country, property type, flat type / size band, rule kind (`max_occupancy`, `min_lease_months`…), value, effective_from, effective_to, source URL, reviewed_on, legal_review_status. Only `approved` rules are enforced |
| `LifecycleSettings` | validity days, reminder days, repost cooldown, confirmation interval, draft retention — per country, versioned |

## 4. User Profile context

| Aggregate | Key fields and rules |
|---|---|
| `UserProfile` | user_id (= Keycloak `sub`), display name, preferred language, appearance, notification preferences |
| `AdvertiserProfile` | user_id, advertiser type (owner, authorised tenant, agent), CEA number (agent), declarations (versioned text + accepted_at), contact channels with per-channel consent and verification state |
| `Block` | blocker, blocked user. Enforced in messaging and search (blocked advertisers hidden) |

No NRIC is collected (C-07).

## 5. Room Wanted & Roommate context

Built in Phase 15 as the Wanted module (ADR-0015). The planned `RoomWantedRequest` and `RoommateAd` became one aggregate, because all kinds share the lifecycle, the text screen and the privacy rules.

| Aggregate | Key fields and rules |
|---|---|
| `WantedAd` | owner, market, kind (`room_wanted`, `roommate_wanted`, `existing_tenant_seeking`, `group_seeking`; fixed once posted), `WantedCriteria`, linked listing (existing tenant only, the owner's own live listing), `Lifestyle` (about me, I prefer), `WantedText` (my, en), contact channels (names only), review flags, version, publication, freshness, repost count, expiry |
| `WantedCriteria` (value object) | stations and lines, maximum distance, `Budget` (max, currency, basis), max deposit, room types, arrangements, property types, cooking, group size (≥ 2 for a group), max sharing, move-in date with flexible days, lease months. preferred amenities (a wish, never a condition). Unknown stays null. Regions and towns (areas) are an alternative to stations: near a station or in an area fits |
| `Lifestyle` (value object) | keys from `reference.lifestyle_option`: everyday habits only, never protected attributes (C-12) |

**Lifecycle:** `PendingReview → Active ⇄ Paused → Found | Expired → Archived`, plus Rejected.
- Posting goes to Active, or to PendingReview when the text is flagged (`Wanted:ReviewMode`).
- A flagged edit of an Active ad goes to PendingReview. On a hidden ad the flags are kept for the next resume or repost.
- An ad waiting for review cannot be edited.
- A repost confirms the move-in date and starts a new validity; the cooldown runs from the last publication or repost.
- Delete is soft and is refused while Active. Account deletion archives every ad (`Withdraw`).
- `AllowedCommands` lists what each state permits; the API and the app show only those.

**Matching** (`WantedMatcher`) uses the search filter definition (`SEARCH_FILTER_SPECIFICATION.md`) in reverse: a request's criteria are applied to a listing's facts. Unknown never matches a set filter, except that an unknown lease is no constraint (Q-1). The price must have the same basis and currency.

## 6. Saved Search & Alerts context

Built in Phase 16 in the Search service (schema `alert`, ADR-0016).

| Aggregate | Key fields |
|---|---|
| `SavedListing` | user_id, listing_id, saved_at, unavailable_since — at most `Alerts:MaxSavedListings` per person |
| `SavedSearch` | id, user_id, name (1–60), filter (versioned `SearchFilter` JSON, see the filter spec), frequency (`instant`, `daily`), alerts_enabled — at most `Alerts:MaxSavedSearches` per person |
| `AlertDelivery` | saved_search_id, listing_id, user_id, delivered_at — unique on (saved_search_id, listing_id): one alert per search and listing, ever (a repost does not alert again; replaces the planned offer version) |
| `WantedAlert` | request_id, advertiser_id, listing_id, delivered_at — unique on (request_id, advertiser_id) |

### 6.1 Notification context (Core module until Messaging.Api, ADR-0016)

| Aggregate | Key fields |
|---|---|
| `InboxNotification` | id, user_id, kind (`saved_search_match`, `wanted_match`, `expiry_reminder`, and `message_received` since Phase 17: recorded already read, never listed, outside the daily cap), source_event_id (unique), structured data, read_at, push status, due time, claim, push ID |
| `NotificationPreference` | user_id, push on/off, a switch per kind (including `messages`, Phase 17) — no row means all on; governs push only |
| `PushDevice` | token (unique), user_id, platform, language, last seen — at most 10 per person |

### 6.2 Messaging context (Core module, ADR-0017, Phase 17)

| Aggregate | Key fields |
|---|---|
| `Conversation` | id, subject (listing or Room Wanted request, by ID), starter, owner (never the same person), title snapshot, last message time and sequence, per-side read position, last-notified position and time, and hidden time. One per subject and starter. `Append` moves the sender's read position and says whether to notify; `MarkRead` never moves back; `Hide` lasts until the next message |
| `Message` | id, conversation, sequence, sender, text (`MessageText`: trimmed, NFC, 1–2000 characters, no control, format or separator characters except line feed, tab, ZWJ and ZWNJ), sent at |
| `ConversationReport` | reporter (a participant), reported user (the other one), conversation, optional message, reason (`spam`, `scam`, `harassment`, `danger`, `other`), details, copied evidence. Moderation comes with Phase 20 |
| `ContactReveal` | (user, listing) key, advertiser, revealed at — counts reveals for the daily limit; holds no contact value |

Policies: starting needs a subject that offers in-app chat and a verified email; blocks apply both ways to starting and sending; people closing their account cannot start or send; daily limits for new conversations and reveals.

## 7. Moderation & Trust context

| Aggregate | Key fields |
|---|---|
| `Report` | reporter, target (listing, user, message), reason, evidence, state, SLA due (D-15: 24 h for scam) |
| `ModerationCase` | subject, risk score, decisions (approve, reject, remove, suspend) with reason and moderator |
| `VerificationRecord` | user, kind (`contact`, `identity`, `ownership`), method, verified_at, expires_at. Badges are derived from these only |
