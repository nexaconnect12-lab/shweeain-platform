# Bounded Contexts

Status: **Approved by owner 2026-12-16 (Phase 01).** Builds on `SYSTEM_ARCHITECTURE.md` and ADR-0002.

## 1. Context map

```mermaid
flowchart LR
  ID[Identity<br/>Keycloak — generic]
  PRF[User Profile]
  LOC[Location & Transit]
  REF[Reference Data<br/>amenities, rules, config]
  LST[Listing<br/>Property · Room · Offer]
  MED[Media]
  MOD[Moderation & Trust]
  WNT[Room Wanted & Roommate]
  SRCH[Search & Discovery]
  SAV[Saved Search & Alerts]
  MSG[Messaging]
  NTF[Notification]
  AI[AI Assistant]
  ADM[Administration]

  ID -- "sub (conformist)" --> PRF
  LOC -- "station/area IDs (published language)" --> LST
  REF -- "amenity IDs, rule lookup (OHS)" --> LST
  MED -- "media IDs" --> LST
  LST == "integration events (outbox)" ==> SRCH
  LST == events ==> SAV
  LST == events ==> MOD
  MOD == "ListingModerated, AdvertiserSuspended" ==> LST
  MOD == events ==> SRCH
  LOC == "TransitStationChanged" ==> SRCH
  SAV == "AlertMatched" ==> NTF
  MSG == "MessageReceived" ==> NTF
  WNT -. "read-only query API" .-> SRCH
  AI -. "anti-corruption layer" .-> LST
  ADM -. "command APIs" .-> LOC & REF & MOD
```

Solid double arrows are asynchronous integration events. Dotted arrows are synchronous API calls. No context reads another context's tables.

## 2. Contexts

| Context | Type | Responsibility | Owns (schema) | Host (ADR-0002) |
|---|---|---|---|---|
| **Search & Discovery** | **Core** (top priority) | Read model, filters, MRT and geo search, ranking, count, autocomplete | `search` | Search.Api, Search.Indexer |
| **Listing** | Core | Property, Room, Rental Offer aggregates; lifecycle; repost; duplicate prevention; occupancy validation | `listing` | Core.Api |
| **Saved Search & Alerts** | Core | Saved filters, reverse matching, alert deduplication | `alert` | Workers |
| **Room Wanted & Roommate** | Supporting | Wanted requests, roommate ads, matching | `wanted` | Core.Api |
| **Location & Transit** | Supporting | Countries, areas, postal lookup, transit lines and stations, interchanges | `location` | Core.Api |
| **Reference Data** | Supporting | Amenities, house-rule catalogue, regulatory rules (ADR-0008), lifecycle configuration | `reference` | Core.Api |
| **User Profile** | Supporting | Profile, advertiser capability, declarations, contact verification, preferences, blocks | `profile` | Core.Api |
| **Media** | Supporting | Upload, EXIF stripping, variants, storage keys | `media` | Core.Api |
| **Moderation & Trust** | Supporting | Reports, review queue, risk scores, suspensions, verification badges | `moderation` | Core.Api |
| **Messaging** | Supporting | Ad-linked conversations, read state, blocking enforcement | `messaging` | Messaging.Api |
| **Notification** | Generic | Push, email, in-app; templates; preferences; delivery log | `notification` | Messaging.Api, Workers |
| **AI Assistant** | Generic | Description generation and translation behind a provider abstraction | `ai` (requests, cost) | Core.Api (module `ShweEain.Ai`, ADR-0027) |
| **Administration** | Generic | Audit log, admin views, feature flags | `admin` | Core.Api |
| **Identity** | Generic (bought) | Credentials, sessions, MFA, social login | Keycloak database | Keycloak |

## 3. Ubiquitous language (key terms)

| Term | Meaning |
|---|---|
| **Property** | A physical place (HDB flat, condo unit, landed house) at an address. Holds property type, flat type, size band and location |
| **Room** | A physical space inside a property (master, common, studio…). It is **not** a rental arrangement |
| **Rental Offer** | What is advertised: an arrangement (whole room, shared room, bed space, entire property) over one or more rooms, with price, pricing basis, occupancy and terms. It is the unit of search |
| **Listing / Advertisement** | The published wrapper around one offer: title, description, photos, contact, lifecycle state. Exactly one listing per offer |
| **Pricing basis** | `per_person`, `per_bed`, `per_room`, `per_property`. Every price has one |
| **Unknown** | A field value the advertiser did not provide. Distinct from `none`, `no` or `0` |
| **Repost** | Re-publishing an existing listing after confirming price and availability. Keeps identity; never creates a second active listing |
| **Availability confirmation** | The advertiser confirming the offer is still available. Drives freshness |
| **Advertiser** | A user with advertiser capability, of type owner, authorised tenant or agent |
| **Badge** | A label that names exactly what was verified (contact, identity, ownership) |

## 4. Rules for crossing boundaries

1. Each module has its own schema and its own EF Core `DbContext`. Cross-schema joins and foreign keys are forbidden, enforced by architecture tests (NetArchTest) from Phase 02.
2. A module refers to another context's entities by ID only (`station_id`, `media_id`, `user_id` = Keycloak `sub`).
3. Data needed by another context travels as versioned integration events (`DOMAIN_EVENTS.md`) through the transactional outbox (ADR-0005), or through a published query API.
4. Search never calls Listing at query time. It has everything it needs in its read model.
5. Reference data used for validation (amenities, rules) is read through a module API with an in-process cache, never by direct table access.
6. A module may call another module of the same service through a **port** it defines itself, implemented by an adapter in the composition root (ADR-0011, Phase 11: Profile's `IListingAdvertiserLookup` and `IAccountClosureParticipant`, implemented in Core.Api over `ListingService`). The module itself references no other module (architecture test).
