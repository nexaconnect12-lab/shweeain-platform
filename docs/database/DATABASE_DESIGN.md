# Database Design

Status: **Approved by owner 2026-12-16 (Phase 01).** Engine: PostgreSQL (current supported major with a matching PostGIS image, pinned in Phase 03) + PostGIS + pg_trgm (ADR-0003). Migrations: EF Core per module, reviewed before apply. Owner: Database Engineer agent (from Phase 02).

## 1. Conventions

| Topic | Rule |
|---|---|
| Naming | `snake_case` tables and columns; singular table names; schema per bounded context |
| Keys | `uuid` (v7, time-ordered) for aggregates; `int`/`smallint` identity for master data |
| Time | `timestamptz` stored in UTC; displayed in `Asia/Singapore` (country configuration) |
| Money | `numeric(12,2)` + `char(3)` currency; never `float` |
| Unknown | Enum value `unknown` or a separate `*_status` enum column. Never a default of 0 or false for advertiser-provided facts |
| Enums | PostgreSQL `text` + `CHECK` constraint (easier to migrate than native enums) |
| Concurrency | `version bigint` on every aggregate root; optimistic concurrency in EF Core |
| Auditing | `created_at`, `created_by`, `updated_at`, `updated_by` on aggregate roots |
| Soft delete | Only where retention rules need it (`deleted_at`); hard delete after the retention period by a job |
| Cross-schema | **No foreign keys or joins across schemas.** IDs only |
| Text | UTF-8; Myanmar text normalised to Unicode NFC before storage |
| Roles (Phase 03) | Schemas and tables owned by `shweeain_owner` (NOLOGIN). Migrations run as `shweeain_migrator` (member of the owner). Each service host logs in with its own role (`shweeain_core`, `shweeain_search`, …) (Phase 21: Search.Indexer `shweeain_search`, Search.Api the read-only `shweeain_search_api`, `02-search-api-role.sh`) that has data access (SELECT/INSERT/UPDATE/DELETE) only on the schemas of the modules it hosts, through default privileges, and no DDL. Insert-only grants for `admin.audit_log` come with its migration. Created by `infrastructure/database/init/01-init.sh`. **Phase 05:** `shweeain_core` is read-only on `location` (migration `LineConstraintsAndReadOnlyRuntime` revokes writes, including on `__ef_migrations_history` and `import_run`); write grants return per table with admin master-data editing (Phase 20). **Phase 06:** read-only on `reference` as well; on `listing` no writes to the migrations history, and the publication and repost history is append-only |

## 2. Schemas

| Schema | Context | Main tables |
|---|---|---|
| `location` | Location & Transit | `country`, `area`, `transit_line`, `transit_station`, `transit_station_line`, `postal_lookup`, `address_lookup_day` (migration `AddressLookupDay`: number of addresses asked for at OneMap per country and day, used in SQL only, no postal codes or members; `asked_by_searchers` counts those asked for by searches, migration `AddressLookupsBySearchers`), `import_run` (dataset version + SHA-256 per import). Station code and sequence are unique per line through DEFERRABLE constraints, so a dataset version can swap or shift them. Implemented in Phase 05 |
| `reference` | Reference Data | `amenity`, `amenity_category`, `regulatory_rule`, `lifecycle_settings`, `feature_flag`. **Phase 06:** `amenity_category`, `amenity`, `regulatory_rule` and `import_run` implemented (versioned seed import like Location); `shweeain_core` is read-only. Lifecycle settings come from configuration (`Listing` section) instead of a table for now; `feature_flag` not built. **Phase 15:** `lifestyle_option` (dataset v2) |
| `profile` | User Profile | `user_profile`, `advertiser_profile`, `contact_channel`, `declaration_acceptance`, `user_block` |
| `listing` | Listing | `property`, `room`, `listing`, `rental_offer`, `offer_room`, `offer_amenity`, `listing_media`, `listing_publication`, `listing_repost`, `listing_history`, `listing_daily_stat`, `listing_draft`, `outbox`, `inbox`. **Phase 06:** all but `offer_room`, `offer_amenity` (array columns instead, see §3 notes), `listing_media` (Phase 10) and `inbox` (no consumers yet) |
| `media` | Media | `media_asset`, `media_variant` |
| `search` | Search (read model) | `room_listing_index`, `listing_station_distance`, `transit_station`, `transit_station_line`, `user_block`, `user_viewed`, `inbox`, `index_state`, `score_generation`, `search_daily_stat` (ADR-0024), `outbox` (for `search.listing_indexed`) |
| `alert` | Saved Search & Alerts | `saved_search`, `alert_delivery`, `inbox` |
| `wanted` | Room Wanted & Roommate | `wanted_ad` (all four kinds in one table, ADR-0015). **Phase 15:** built; no `outbox` yet (no consumers until Phase 16 alerts) |
| `moderation` | Moderation & Trust | `report`, `moderation_case`, `moderation_decision`, `verification_record`, `outbox` |
| `messaging` | Messaging | `conversation`, `conversation_participant`, `message`, `outbox` |
| `notification` | Notification | `device_token`, `notification`, `notification_preference`, `template` |
| `admin` | Administration | `audit_log`, `ad_rules`, `ai_settings` (append-only) |
| `ai` | AI help (Phase 18) | `request`: member, task, model, status, tokens, cost, times; never the text |

## 3. Listing schema (write side, abridged)

```sql
CREATE TABLE listing.property (
  id uuid PRIMARY KEY,
  advertiser_id uuid NOT NULL,                 -- Keycloak sub
  country_code char(2) NOT NULL,
  property_type text NOT NULL,                 -- hdb|condo|apartment|landed|shophouse|other
  flat_type text NOT NULL DEFAULT 'unknown',
  floor_area_sqm numeric(7,2) NULL,            -- NULL = unknown (explicit, never 0)
  postal_code text NOT NULL,
  block text, street text, building text,
  unit_number_enc bytea NULL,                  -- encrypted; never projected publicly (INV-10)
  public_point geography(Point,4326) NOT NULL, -- block/building level
  area_id int NULL,
  owner_staying text NOT NULL DEFAULT 'unknown' CHECK (owner_staying IN ('yes','no','unknown')),
  other_occupants smallint NULL,               -- not-advertised residents incl. owner household; NULL = unknown
  version bigint NOT NULL, created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL
);

CREATE TABLE listing.listing (
  id uuid PRIMARY KEY,
  property_id uuid NOT NULL REFERENCES listing.property(id),
  advertiser_id uuid NOT NULL,
  offer_key text NOT NULL,                     -- hash(property_id, sorted room_ids, arrangement); see INV-02
  state text NOT NULL CHECK (state IN ('draft','pending_review','active','paused','rented','expired','archived','rejected','removed')),
  title_my text, title_en text, description_my text, description_en text,
  published_at timestamptz, expires_at timestamptz,
  reposted_at timestamptz, repost_count int NOT NULL DEFAULT 0,
  availability_confirmed_at timestamptz,
  availability_asked_at timestamptz,           -- the open question "still available?"; migration AvailabilityCheck
  version bigint NOT NULL, created_at timestamptz NOT NULL, updated_at timestamptz NOT NULL
);

CREATE TABLE listing.rental_offer (
  listing_id uuid PRIMARY KEY REFERENCES listing.listing(id),
  arrangement text NOT NULL,                   -- whole_room|shared_room|bed_space|entire_property
  price_amount numeric(12,2) NOT NULL, currency char(3) NOT NULL,
  price_basis text NOT NULL,                   -- per_person|per_bed|per_room|per_property
  price_period text NOT NULL DEFAULT 'monthly' CHECK (price_period IN ('monthly')),  -- MVP: monthly only
  deposit_status text NOT NULL DEFAULT 'unknown', deposit_amount numeric(12,2), deposit_months numeric(4,1),
  agent_fee_status text NOT NULL DEFAULT 'unknown', agent_fee_amount numeric(12,2),
  utilities_status text NOT NULL DEFAULT 'unknown', utilities_amount numeric(12,2),
  max_occupancy smallint, current_occupants smallint,
  available_from date NOT NULL, min_lease_months smallint, max_lease_months smallint,
  cooking_policy text NOT NULL DEFAULT 'unknown',
  smoking_policy text NOT NULL DEFAULT 'unknown',
  visitor_policy text NOT NULL DEFAULT 'unknown',
  pet_policy text NOT NULL DEFAULT 'unknown',
  for_gender varchar(30) NOT NULL DEFAULT 'unknown',   -- male, female, both (migration OfferForGender)
  couples varchar(30) NOT NULL DEFAULT 'unknown',      -- yes, no (migration OfferMoreDetails)
  aircon varchar(30) NOT NULL DEFAULT 'unknown',       -- any_time, limited_hours (same)
  floor_level varchar(30) NOT NULL DEFAULT 'unknown',  -- low, middle, high (same)
  CHECK (current_occupants IS NULL OR max_occupancy IS NULL OR current_occupants <= max_occupancy)
);

-- INV-02: one live listing per rental offer (offer_key defined in DOMAIN_MODEL INV-02).
CREATE UNIQUE INDEX ux_listing_one_live_per_offer
  ON listing.listing (offer_key) WHERE state IN ('pending_review','active','paused');

CREATE TABLE listing.outbox (
  id uuid PRIMARY KEY, event_type text NOT NULL, event_version int NOT NULL,
  aggregate_id uuid NOT NULL, aggregate_version bigint NOT NULL,
  priority text NOT NULL, payload jsonb NOT NULL,
  occurred_at timestamptz NOT NULL, published_at timestamptz NULL
);
CREATE INDEX ix_outbox_unpublished ON listing.outbox (occurred_at) WHERE published_at IS NULL;
```

### Phase 06 implementation notes (migration `InitialListing`)

| Topic | As built | Why |
|---|---|---|
| Offer rooms and amenities | `rental_offer.room_ids uuid[]` (at least one) and `amenity_ids int[]` instead of `offer_room` / `offer_amenity` | An offer covers one room or the whole property, and amenities are a small set read with the offer. Arrays keep the offer in one row; Search gets them in the event snapshot. Revisit if a query needs per-room rows or a GIN index |
| Unit number | Not stored (no `unit_number_enc`) | INV-10; collected with the wizard (Phase 13) together with its encryption key handling |
| Unknown values | `NULL` for unknown counts, areas and amounts; `*_status` columns for deposit, agent fee and utilities; `unknown` enum values for owner staying, flat type, bathroom, bed, furnishing and house rules | Conventions §1 |
| Price basis | CHECK `ck_rental_offer_basis_arrangement`: `per_bed` only for `bed_space`, `per_property` only for `entire_property` | DOMAIN_MODEL.md, Price |
| INV-02 | Partial unique index `ux_listing_live_offer_key` on `offer_key` (SHA-256 of property, sorted rooms, arrangement) where `state IN ('pending_review','active','paused')`. The service checks first and maps a violation to `listing.offer_already_live` | Race-free even if two submits pass the check |
| INV-06 | The property row is locked (`SELECT … FOR UPDATE`) before the occupancy sum is read on submit, resume, repost and live edits | Serialises publishes of one property (integration test with two concurrent submits) |
| Concurrency | `version bigint` on `property` and `listing`, incremented once per committed change; stale writes fail with `listing.concurrent_change` | Conventions §1 |
| Audit columns | `created_at` / `updated_at` only; `created_by` / `updated_by` wait for authenticated callers (Phase 11) | No identity yet |
| Outbox | `listing.outbox`: event type and version, aggregate ID and version, priority `normal`/`visibility`, `payload jsonb` envelope, `published_at`, `attempts`. Written in the command's transaction; the relay is Phase 07 | ADR-0005 |
| Runtime role | `shweeain_core` keeps DML on `listing` but cannot write `__ef_migrations_history`, cannot update or delete `listing_publication` / `listing_repost` (append-only history) and cannot truncate | Least privilege |

## 4. Search schema (read model)

Column list: `SEARCH_ENGINE_DESIGN.md` §2, finalised here.

```sql
CREATE TABLE search.room_listing_index (
  listing_id uuid PRIMARY KEY,
  aggregate_version bigint NOT NULL,
  advertiser_id uuid NOT NULL,
  country_code char(2) NOT NULL, currency char(3) NOT NULL,
  location geography(Point,4326) NOT NULL,
  area_id int, postal_district smallint,
  property_type text NOT NULL, flat_type text NOT NULL,
  room_types text[] NOT NULL,                  -- an offer may cover several rooms (e.g. entire property)
  arrangement text NOT NULL,
  bathroom_type text NOT NULL, furnishing text NOT NULL, bed_type text NOT NULL,
  price_amount numeric(12,2) NOT NULL, price_basis text NOT NULL, price_period text NOT NULL,
  deposit_status text NOT NULL, deposit_amount numeric(12,2),
  deposit_amount_derived boolean NOT NULL DEFAULT false,  -- true when amount = months × monthly price (R-04)
  agent_fee_status text NOT NULL, agent_fee_amount numeric(12,2),
  utilities_status text NOT NULL,
  est_monthly_total numeric(12,2), est_move_in_total numeric(12,2),
  cost_estimate_complete boolean NOT NULL,
  max_occupancy smallint, current_occupants smallint, available_spaces smallint,
  cooking_policy text NOT NULL, smoking_policy text NOT NULL,
  visitor_policy text NOT NULL, pet_policy text NOT NULL, owner_staying text NOT NULL,
  available_from date NOT NULL, min_lease_months smallint, max_lease_months smallint,
  amenity_ids int[] NOT NULL DEFAULT '{}',
  advertiser_type text NOT NULL,
  contact_verified boolean NOT NULL, identity_verified boolean NOT NULL,
  photo_count smallint NOT NULL,
  completeness_score real NOT NULL,
  base_score real NOT NULL,                    -- precomputed ranking part (SEARCH_RANKING §4), refreshed hourly
  base_score_at timestamptz NOT NULL,
  published_at timestamptz NOT NULL, updated_at timestamptz NOT NULL,
  availability_confirmed_at timestamptz, reposted_at timestamptz,
  title_my text, title_en text,
  search_text_en tsvector,
  search_text_trgm text,                       -- my + en titles/areas for trigram
  card jsonb NOT NULL                          -- pre-rendered result card (no contact data)
);
-- Only active, visible rows are stored: hidden listings are deleted, not flagged.
-- This makes "never show a hidden listing" a property of the table, not of every query.

CREATE INDEX ix_rli_location ON search.room_listing_index USING gist (location);
CREATE INDEX ix_rli_price ON search.room_listing_index (country_code, price_basis, price_amount, listing_id);
CREATE INDEX ix_rli_published ON search.room_listing_index (country_code, published_at DESC, listing_id);
CREATE INDEX ix_rli_base_score ON search.room_listing_index (country_code, base_score DESC, listing_id);
CREATE INDEX ix_rli_available ON search.room_listing_index (available_from);
CREATE INDEX ix_rli_amenities ON search.room_listing_index USING gin (amenity_ids);
CREATE INDEX ix_rli_trgm ON search.room_listing_index USING gin (search_text_trgm gin_trgm_ops);
CREATE INDEX ix_rli_fts ON search.room_listing_index USING gin (search_text_en);

CREATE TABLE search.listing_station_distance (
  listing_id uuid NOT NULL,
  station_id int NOT NULL,
  distance_m int NOT NULL,                     -- straight-line, rounded to metres
  PRIMARY KEY (station_id, distance_m, listing_id)
);
CREATE INDEX ix_lsd_listing ON search.listing_station_distance (listing_id);
-- Rows only for stations within the configured maximum (default 2 000 m).
-- Station → line mapping is replicated into search.transit_station_line from location events.

-- Per-user data search needs at query time (R-06). Search never calls Profile at query time.
CREATE TABLE search.user_block (               -- replicated from profile.blocks_changed snapshots (Phase 11)
  user_id uuid NOT NULL, blocked_advertiser_id uuid NOT NULL,
  PRIMARY KEY (user_id, blocked_advertiser_id)
);
CREATE TABLE search.user_viewed (              -- written by the listing-detail endpoint for signed-in users
  user_id uuid NOT NULL, listing_id uuid NOT NULL, viewed_at timestamptz NOT NULL,
  PRIMARY KEY (user_id, listing_id)
);
-- user_viewed: at most 500 rows per user (oldest dropped) and 90-day TTL, both configurable.
```

Design note — deleting instead of flagging: hidden listings are removed from `room_listing_index` (and their distance rows). The `aggregate_version` of the deletion is remembered in `search.index_state(listing_id, last_version, deleted)` so that a late, out-of-order `listing.updated` event cannot resurrect a hidden listing.

`search.score_generation(generation bigint, refreshed_at timestamptz)` is a single-row counter incremented by the hourly `base_score` refresh, in the same transaction (`SEARCH_RANKING.md` §4).

### Phase 07 implementation notes (migrations `InitialSearch`, `SearchTrigramExtension`)

As built, `search.room_listing_index` differs from the sketch above:

- **Not built yet:** `base_score` / `base_score_at` / `ix_rli_base_score` and `search.score_generation` (owner decision: best match is scored at query time against the cursor's `asOf`, SEARCH_RANKING §4 "as built"); `card` (the API builds the card from columns); `listing_station_distance` and `transit_station_line` (Phase 08); `user_block` and `user_viewed` (Phase 11, K-40).
- **Arrays instead of single values:** `room_types`, `bathroom_types`, `furnishings`, `bed_types` (owner decision: a room filter matches when **any** room of the offer matches), each with a GIN index for `room_types`.
- **Added:** `listed_at` (= max(published, reposted), used by "latest" and freshness), `expires_at` (rows past it never match, before the expiry job runs), `indexed_at`, `postal_code` (internal; never returned by the API), `identity_verified`; `completeness_score` is `double precision`; `area_id` and `postal_district` stay null until the postal → area link exists (K-32).
- **Indexes:** `ix_rli_listed (country_code, listed_at DESC, listing_id)` replaces `ix_rli_published`; added `ix_rli_expires`, GIN on `room_types`; `search_text_en` (tsvector) and `search_text_trgm` are stored generated columns.
- `search.index_state(listing_id, last_version, deleted, updated_at)` remembers the last applied version, also for deleted rows, so an old snapshot cannot bring back a hidden listing. The writer locks this row (`FOR UPDATE`) before every upsert or delete; that lock is the inbox (DOMAIN_EVENTS §5 "as built").
- CHECK constraints mirror the enum sets of SEARCH_FILTER_SPECIFICATION (never `unknown` where the snapshot cannot send it).
- Roles: `shweeain_search` reads and writes the search tables but cannot write the migrations history or truncate (revoked in `InitialSearch`). Search.Api and Search.Indexer share this role for now (K-35). **Phase 21:** Search.Api has its own read-only role `shweeain_search_api` (see "Phase 21 implementation notes"). `pg_trgm` and `postgis` are declared in the model; the database init script creates them, and the migration's `Down` never drops `pg_trgm`.
- Keyword matching works word by word (SEARCH_FILTER_SPECIFICATION §3.9): `plainto_tsquery` on `search_text_en`, the trigram operator `<<%` or, for Myanmar, `LIKE` on `search_text_trgm`, or the towns and stations with that name (threshold `Search:KeywordSimilarity` set per connection as `pg_trgm.strict_word_similarity_threshold`), so the GIN trigram index can serve it. Every search connection also carries `statement_timeout` (`Search:StatementTimeoutMilliseconds`).

### Phase 08 implementation notes (migrations `SearchLocationReplica`, `ListingStationDistanceOrderedIndex`; Location `LocationOutboxAndPostalArea`)

- **Location:** `postal_lookup.area_id` (FK to `area`, `ix_postal_lookup_area_id`), filled from the dataset's `areaKey` (dataset v2). `location.outbox` (same shape as `listing.outbox`; `aggregate_key` text instead of a UUID, `aggregate_version` = import run ID, filtered index on unpublished rows). `shweeain_core` stays read-only on `location` except a column grant `UPDATE (published_at, attempts)` on `location.outbox` for the relay.
- **Portal edits (ADR-0022, migrations `PortalEditing`):** `edited_at` on `location.area`, `transit_line`, `transit_station` and `reference.amenity`; the runtime role may insert these records, their import run and outbox rows, and update only the edited columns. `xmin` is the revision for conflicts (no column).
- **Address lookup (ADR-0029, migration `AreaBoundaryAndAddressLookup`):** `location.area.boundary geography(MultiPolygon, 4326)`, used in SQL only; the runtime role may insert into `postal_lookup`, not change or delete.
- **Search replica:** `area` (`area_id` PK, parent, type CHECK), `transit_line` (PK country + code), `transit_station` (GiST on `location`, opened/closed dates CHECK), `transit_station_line` (PK station + line code), `postal_point` (PK country + postal code; point and area only). Each keeps `last_version`; upserts apply only newer versions.
- `listing_station_distance (station_id, distance_m, listing_id)` PK as sketched, plus `ix_listing_station_distance_listing (listing_id, distance_m, station_id)` for the per-listing nearest lookup. Rows for every station of the same country within `SearchIndexer:StationDistanceMeters` + 0.5 m, rounded to whole metres; removed with the listing.
- `room_listing_index`: `area_id` now filled from `postal_point`; new `ix_rli_area_id`, `ix_rli_postal_code`.
- **Locking:** station and postal writers take `pg_advisory_xact_lock` (exclusive) on one key, listing writers `pg_advisory_xact_lock_shared` on it, so a listing written while a station moves always gets the station's committed position (one side sees the other's rows).

### Phase 09 implementation notes (migration `IndexSetting`)

- `search.index_setting (name varchar(100) PK, value varchar(500), updated_at)`: settings the indexer recorded about how it built the read model. First row: `station_distance_meters`, the radius `listing_station_distance` was built with (K-41); Search.Api readiness compares its configured maximum distance with it. Writable by `shweeain_search` through the schema's default privileges (THREAT_MODEL T-29, K-35).
- The radius adjustment runs in short transactions under the **shared** derived-location lock (batched `DELETE … WHERE ctid IN (… LIMIT 20000)` when shrinking, one `INSERT … ON CONFLICT DO NOTHING` per station when growing), so listing hides are never queued behind it.
- Reconciliation reads `index_state` LEFT JOIN `room_listing_index` (to see a missing or outdated row) by keyset on `listing_id`, and `listing.listing` by `id > after AND id <= through` in the same window; both use their primary keys. A repair "rewind" is `INSERT … ON CONFLICT DO UPDATE SET last_version = LEAST(last_version, v − 1)`: it never raises a recorded version.
- No `base_score` column: see SEARCH_RANKING §4 and the Phase 09 performance report for the decision.

### Phase 11 implementation notes (Profile migration `InitialProfile`; Search migration `UserBlocks`)

- `profile.user_profile (user_id uuid PK = Keycloak sub, display_name varchar(400) NULL, language, appearance, notify_saved_search_alerts, notify_messages, notify_listing_reminders, marketing_consent_at NULL, terms_version > 0 and terms_accepted_at (both or neither; migration `ProfileTerms`, ADR-0031), blocks_version bigint ≥ 0, deletion_requested_at, deletion_scheduled_for, deletion_started_at, deletion_listings_hidden_at, deletion_attempts ≥ 0, deletion_retry_at, created_at, updated_at)`. `deletion_listings_hidden_at` null means hiding the listings failed and the worker retries it; `deletion_attempts` / `deletion_retry_at` back failing deletions off (check interval doubled per failure, at most 24 h) so they never hold up other due accounts. Checks: language and appearance values; requested and scheduled are both set or both null; started needs scheduled. Partial index `ix_user_profile_deletion_due (deletion_scheduled_for) WHERE deletion_scheduled_for IS NOT NULL` for the deletion worker. Writes lock the row (`SELECT … FOR UPDATE`, a separate statement because EF Core's `FromSql` ignores complex-property column names); there is no version column.
- `profile.user_block (id PK, user_id, blocked_user_id, source_listing_id, created_at)`, unique `(user_id, blocked_user_id)`, check `user_id <> blocked_user_id`. `source_listing_id` is what the API returns instead of the advertiser's account ID.
- `profile.data_link (user_id PK → user_profile, cascade; token_hash unique, created_at, expires_at, downloads)`: a suspended member's link to their data (ADR-0032); only the SHA-256 of the secret.
- `profile.deleted_account (user_id PK, requested_at, deleted_at)`: the only row kept after a deletion; it stops a still-valid token from creating the profile again (410). No e-mail or name.
- `profile.outbox`: same shape as `listing.outbox`; the relay never parks `profile.account_deleted` rows.
- Privileges: the migration revokes `shweeain_core`'s write access to `profile.__ef_migrations_history` and `UPDATE`/`DELETE` on `deleted_account` (insert only), and `TRUNCATE` on the schema (tested).
- `search.user_block (user_id, blocked_advertiser_id)` PK as above, and `search.user_block_state (user_id PK, last_version bigint ≥ 0, deleted bool)`: the last applied profile event per user; `deleted` is the tombstone that makes every later event of the user stale. A new or restored search database gets the block lists back with `Core.Tools publish-profile-blocks` (a fresh snapshot per profile with a new version). The search query adds `NOT EXISTS (SELECT 1 FROM search.user_block b WHERE b.user_id = :viewer AND b.blocked_advertiser_id = r.advertiser_id)` only for signed-in callers (primary-key lookup).
- Not built: `search.user_viewed` (K-40).

### Phase 12 implementation notes (Profile migrations `AdvertiserOnboarding`, `AdvertiserSendLimits`; Search `AdvertiserReplica`, `SearchTruncatePrivileges`)

- `profile.advertiser_profile (user_id PK, advertiser_type, cea_number varchar(12) NULL, declarations_version NULL, declarations_accepted_at NULL, email_verified_at NULL, code_send_count ≥ 0, code_send_window_started_at NULL, created_at, updated_at)`. Checks: type values; `(advertiser_type = 'agent') = (cea_number IS NOT NULL)`; version and acceptance time both set or both null; a send count needs a window start. The per-advertiser send count lives here so that removing a contact does not reset it.
- `profile.contact_channel (id PK, user_id, kind, value, show_on_listings, verified_at, code_hash, code_salt, code_expires_at, code_attempts, code_sent_at, send_count, send_window_started_at, created_at, updated_at)`, unique `(user_id, kind, value)`. Only a salted SHA-256 of the current code is kept (no pepper yet, K-78); hash, salt and expiry are set together.
- `profile.declaration_acceptance (user_id, version, accepted_at)` PK on all three: the record of what each advertiser agreed to. The declaration texts are versioned data embedded in Profile.Infrastructure (`Declarations/advertiser-declarations.json`), not a table.
- Account deletion removes all three tables' rows for the user in the purge transaction.
- `search.advertiser (user_id PK, advertiser_type ∈ unknown/owner/authorised_tenant/agent, contact_verified, last_version ≥ 0, updated_at)`: a replica fed by `profile.advertiser_changed`, with its own last version (the profile counter is shared with block events, but each replica compares only its own). The indexer inserts an `unknown` placeholder when it indexes a listing first, except for accounts with a deletion tombstone. Advertiser changes rewrite `room_listing_index.advertiser_type` / `contact_verified` by `advertiser_id`. `publish-profile-blocks` also republishes advertiser snapshots.
- Privileges: TRUNCATE revoked again on both schemas, because tables created after the initial migrations inherit default privileges.

### Phase 13 implementation notes (Listing migration `WizardDraftsAndPhotos`; Media `InitialMedia`; Search `ListingCoverPhoto`)

- `listing.listing_draft (id PK, advertiser_id, version int (concurrency token), data jsonb, unit_number_enc bytea NULL, photo_ids uuid[], created_at, updated_at)`.
  - Check: the size of `data` is limited to twice the 32 KB API limit, to allow for re-serialisation.
  - Indexes: `(advertiser_id, updated_at)` for the list, `updated_at` for the retention purge, and GIN on `photo_ids` for the photo usage check.
  - `data` never contains the unit number.
  - `photo_ids` holds only the draft owner's own photos (T-62); `data.photoIds` keeps what the client sent.
  - Drafts are deleted after `Listing:DraftRetentionDays` without a save, and on account deletion.
- `listing.property.unit_number_enc bytea NULL`: the unit number, encrypted with ASP.NET Data Protection (purpose `ShweEain.Listing.UnitNumber.v1`, keys in `DataProtection:KeysPath`). It is never in a public response, event or the search index (FR-LST-12, K-30).
- `listing.listing.photo_ids uuid[] NOT NULL DEFAULT '{}'`: the photos in display order (the first is the cover), at most 30 in the domain, with a GIN index.
  - The snapshot in `listing.published` / `listing.updated` events carries `photoIds`.
  - There is no foreign key to the media schema (separate modules, ADR-0011). Usage is checked through ports instead.
- `media.media_asset (id PK, owner_id, content_hash char(64) hex, original_bytes > 0, created_at)` with indexes on owner, content hash (duplicate check, FR-LST-11) and created_at (clean-up).
- `media.media_variant (asset_id FK → media_asset, name ∈ thumb/medium/large, width, height, bytes > 0, storage_key)` with PK `(asset_id, name)`. Files are in object storage under `photos/{id}/{variant}.jpg`.
  - The row is written after the files. If writing the row fails, the files are deleted again.
  - Deleting a photo removes the row first, then the files (best effort; an orphaned file carries no metadata).
- `search.room_listing_index.cover_photo_id uuid NULL`. `photo_count` is now the number of photos in the snapshot.
- `search.room_listing_index.photo_ids uuid[] NOT NULL DEFAULT '{}'` (Phase 22, migration `ListingPhotoIds`): all photos in display order, for swiping on result cards. The migration grants the column to `shweeain_search_api`. Older rows stay empty until `rebuild-search-index`.
- `search.room_listing_index.couples varchar(10) NOT NULL DEFAULT 'unknown'` (Phase 22, migration `OfferCouples`): `unknown`, `yes` or `no`, for the filter only. Granted to `shweeain_search_api`. Older rows stay `unknown` until `rebuild-search-index`.
- `search.room_listing_index.for_gender varchar(30) NOT NULL DEFAULT 'unknown'` (Phase 22, migration `OfferGender`): `unknown`, `male`, `female` or `both`, for the filter and the label on cards. Granted to `shweeain_search_api`. Older rows stay `unknown` until `rebuild-search-index`.
- `search.room_listing_index.contact_channels text[]` and `search.advertiser.verified_channels text[]`, both `NOT NULL DEFAULT '{}'` (Phase 22, migration `ContactChannels`, K-79): a listing is `contact_verified` when the two overlap. The migration sets every old `contact_verified` to false, because it meant a confirmed e-mail address. Older rows get their channels with the listing's next event or `rebuild-search-index`, advertisers with `publish-profile-blocks`. `shweeain_search_api` does not read the new columns.
- Privileges: the runtime role `shweeain_core` cannot TRUNCATE `listing.listing_draft` or any media table, and cannot write `media.__ef_migrations_history`.

### Phase 14 implementation notes (Listing migration `ListingManagement`)

- `listing.listing.deleted_at timestamptz NULL`: soft delete by the advertiser (ADR-0014). The listing is Archived and left out of My Ads; the purge after retention is not built (K-107).
- `listing.listing.expiry_reminder_at timestamptz NULL`: when the expiry reminder event was raised for the current validity. It is cleared on publish and repost.
- `listing.listing_history (id PK, listing_id FK → listing, at, action, state_after, changes text[] DEFAULT '{}', price_amount numeric(12,2) NULL, seq bigint GENERATED ALWAYS AS IDENTITY)`:
  - Checks: `action` is a known action, `state_after` is a known state, and `cardinality(changes) <= 10`.
  - Index `(listing_id, at)`. Reads order by `at` desc, then `seq` desc, because one command can add entries with the same timestamp.
  - No free text, no actor and no personal data.
  - Append-only: the runtime role `shweeain_core` cannot UPDATE, DELETE or TRUNCATE it (tested).
- `listing.listing.contact_channels` always contains `in_app_chat` (rule in the domain; migration `ChatAlwaysOffered` added it to older ads, 2026-12-29, K-211). The same for `wanted.wanted_ad.contact_channels` (migration `WantedChatAlwaysOffered`).
- `listing.listing.number bigint` (migration `ListingNumber`): identity from 100001, unique; the number people name an ad by. Existing ads got theirs with the migration.
- `listing.listing_daily_stat (listing_id, day date, views int ≥ 0, shares int ≥ 0)`:
  - PK `(listing_id, day)`, index on `day` for the retention purge.
  - Written by an `INSERT … ON CONFLICT DO UPDATE` upsert of buffered counts, which saturates at the integer maximum (`LEAST(views::bigint + EXCLUDED.views, 2147483647)`).
  - Holds counts only: no viewer, IP address or device.
  - Rows older than `Listing:StatsRetentionDays` are deleted. `shweeain_core` cannot TRUNCATE it.
- `ck_listing_publication_kind` now allows `reinstated` (an approval or resubmission that keeps the expiry).
- A transaction-scoped advisory lock per advertiser (`pg_advisory_xact_lock(1401, hash(advertiser))`) serialises draft creation and publishing (K-103).
- Publishing reuses the advertiser's property at the same home: same postal code, the same decrypted unit number (or none on both) and the same property details. The draft's rooms are matched, in order, to that property's rooms with the same details, and only rooms not there yet are added. The same room keeps its ID, so its offer key is the same and `ix_listing_live_offer` refuses a second live ad for it; the occupancy check adds up rooms across ads of one home (K-97).

### Phase 15 implementation notes (Wanted migration `InitialWanted`; Reference `LifestyleOptions`)

- `reference.lifestyle_option (id identity PK, key unique, name_en, name_my NULL, sort_order >= 0, is_active)`: everyday habits for roommate ads, imported from `data/seed/reference/reference-v2.json` (10 items). No protected attribute is in the dataset (C-12). Myanmar names wait for review (D-20). `shweeain_core` is read-only.
- `wanted.wanted_ad`: one row per request, whatever the kind (ADR-0015).
  - Columns: identity, owner and market (`id`, `owner_id`, `country_code`, `kind`, `state`, `version` as a concurrency token).
  - Criteria as flat columns: `station_ids int[]`, `line_codes text[]`, `area_ids int[]`, `max_distance_m`, `budget_max`, `budget_currency`, `budget_basis`, `max_deposit`, `room_types`, `arrangements`, `property_types`, `cooking` (`text[]`), `group_size`, `max_sharing`, `move_in date`, `flexible_days`, `lease_months`, `preferred_amenity_ids int[]` (a wish, not used for matching).
  - `linked_listing_id` (existing tenant), `about_me` and `looking_for` (`text[]` of lifestyle keys), `description_my`, `description_en`, `contact_channels`, `review_flags`.
  - Times: `created_at`, `updated_at`, `published_at`, `fresh_at` (publication or repost, the browse order), `reposted_at`, `repost_count`, `expires_at`, `found_at`, `deleted_at` (soft delete).
  - Checks: known `kind`, `state` and `budget_basis`; a budget needs a currency, a basis and a move-in date; an existing tenant's row has a linked listing and no budget, and no other kind has a linked listing; group size 1–8; at least one description; bounded array sizes; `version >= 1`.
  - Indexes: `ix_wanted_ad_live (country_code, fresh_at, id) WHERE state = 'active' AND deleted_at IS NULL` for the browse keyset; GIN on `station_ids`; `ix_wanted_ad_expiry (expires_at) WHERE state = 'active'`; `ix_wanted_ad_review (updated_at) WHERE state = 'pending_review' AND deleted_at IS NULL`; `owner_id`.
  - No name, contact value or free-text preference is stored; the owner ID is never returned to other users.
- Migration history is kept in `wanted.__ef_migrations_history`. The migration revokes TRUNCATE on the table and writes to the history table from `shweeain_core` (tested).
- A transaction-scoped advisory lock per owner (`pg_advisory_xact_lock(1501, hash(owner))`) serialises posting, so `Wanted:MaxOpenAds` cannot be raced.

### Phase 21 implementation notes (Search migrations `PublicPointGrid`, `SearchApiRole`)

- **Approximate public point (K-33/K-42, owner decision 2026-12-21).** `room_listing_index.location` holds the centre of a fixed grid cell (`SearchIndexer:PublicPointCellMeters`, default 150 m), never the building point; `listing_station_distance` is computed from it. The Listing module (`listing.property.public_point`) keeps the exact point for the advertiser; it is in no public API response. Migration `PublicPointGrid` snaps the rows indexed before (150 m, the same float8 arithmetic as `PublicPointGrid.Snap`), deletes and recomputes all station distances (radius from `index_setting.station_distance_meters`, else 2 000 m) and records `index_setting.public_point_cell_meters = 150`, in one transaction; running the SQL twice changes nothing (tested). An indexer configured with another size re-snaps the stored points in 1 000-row batches under the shared derived-location lock (rows whose `aggregate_version` changed meanwhile are left to the writer) and records the new size; `rebuild-search-index` recomputes the cells from the exact points. `Down` only removes the setting (the exact points come back through the rebuild).
- **`shweeain_search_api` (K-35, THREAT_MODEL T-29).** Created by `infrastructure/database/init/02-search-api-role.sh` (idempotent; runs at first volume creation after `01-init.sh`, and by hand once for an existing volume). Rights: `USAGE` on `search` and `alert`; `SELECT` on every `search` table, now and later (default privileges), except `__ef_migrations_history`; it writes only `search_daily_stat` there (ADR-0024); on `alert` only `saved_listing` (SELECT, INSERT, DELETE), `saved_search` (SELECT, INSERT, UPDATE, DELETE), `alert_delivery` and `outbox` (SELECT, DELETE: removing a saved search drops its unsent alerts). No default privileges in `alert`: a new alert table needs an explicit grant in its migration. Migration `SearchApiRole` applies the same grants when the role exists. `shweeain_search` (Search.Indexer) keeps read-write.
- Because Search.Api can no longer insert or row-lock `search.user_block_state`, saves and account deletions are serialised by a transaction-scoped advisory lock per user (`pg_advisory_xact_lock(0x53555752, hashtext(user_id))`, `UserWriteLock`): Search.Api takes it before a limited save and then reads the tombstone; the indexer takes it before it applies `profile.account_deleted`.

## 5. Alert and notification schemas (built in Phase 16)

ADR-0016. Search migration `SavedSearchAlerts`; Notification migration `NotificationInbox`. The planned `offer_version` deduplication was replaced by one alert per saved search and listing, ever.

**Schema `alert`** (owned by the Search service; `shweeain_search` gets DML by migration):
- `saved_listing (user_id, listing_id) PK, saved_at, unavailable_since NULL`; indexes on `(user_id, saved_at)` and `listing_id`. `unavailable_since` is set when the listing leaves the read model, cleared when it returns, and rows are deleted `Alerts:UnavailableRetentionDays` after it.
- `saved_search (id PK, user_id, name varchar(200), filter jsonb, country_code, price_basis, price_max, postal_latitude, postal_longitude, frequency, alerts_enabled, created_at, updated_at)`: the filter as SearchFilter v1 JSON, plus the columns the matcher pre-filters on. Indexes on `user_id` and a partial index `WHERE alerts_enabled`.
- `listing_candidate (listing_id PK, enqueued_at)`, `wanted_candidate (request_id PK, enqueued_at)`: work queues, written in the same transaction as the read-model change and deleted once matched.
- `alert_delivery (saved_search_id, listing_id) PK, user_id, delivered_at` and `wanted_alert (request_id, advertiser_id) PK, listing_id, delivered_at`: deduplication and history.
- `outbox` (`alert.matched` v1), shaped like the other outboxes (ADR-0005), with a partial index on unpublished rows.
- Account deletion (`UserBlockWriter.DeleteUserAsync`) removes the person's saved listings, saved searches, deliveries, request alerts and the unpublished outbox rows addressed to them.

**`search.wanted_request`** (read model replica of active Room Wanted requests): `request_id PK, owner_id, country_code, filter jsonb NULL, price_basis, price_max, published_at, expires_at, active, last_version, updated_at`; partial index `WHERE active` and an index on `owner_id`. Updated from `wanted.request_published` / `wanted.request_withdrawn`, version-checked. The owner ID stays inside Search and is never returned.

**Schema `notification`** (Core; `shweeain_core` gets DML by migration):
- `notification (id PK, user_id, kind, source_event_id unique, data jsonb, created_at, read_at NULL, push_status, push_due_at, pushed_at NULL, push_claimed_at NULL, push_id NULL)`. A sent row has both `pushed_at` and `push_id` (check); the rows of one digest share a `push_id`. Migration `NotificationPushClaims` adds the claim, the push ID and `ix_notification_user_pushed (user_id, pushed_at) WHERE push_status = 'sent'` for the daily cap. Indexes: `(user_id, created_at, id)` for the inbox keyset, `(user_id) WHERE read_at IS NULL` for the count, `push_due_at WHERE push_status IN ('pending', 'digest')` for the dispatcher (claimed by an `UPDATE … RETURNING` over `FOR UPDATE SKIP LOCKED` that sets `push_claimed_at`; sending happens after that transaction commits), and `created_at` for the retention clean-up. Recording is `INSERT … ON CONFLICT (source_event_id) DO NOTHING`, so a redelivered event adds nothing.
- `preference (user_id PK, push_enabled, saved_search_alerts, wanted_alerts, expiry_reminders, updated_at)`; no row means everything on.
- `device (id PK, user_id, token unique, platform, language, created_at, last_seen_at)`; index on `user_id`. A token belongs to one account: registering it again moves it.
- Check constraints cover every enum column. Account closure removes all three tables' rows for the person.

**Wanted outbox** (Wanted migration `WantedOutbox`): `wanted.outbox` for `wanted.request_published` / `wanted.request_withdrawn` v1.

## 5a. Messaging schema (built in Phase 17)

ADR-0017. Messaging migration `MessagingConversations`; `shweeain_core` gets DML by migration. Notification migration `NotificationMessages` adds `preference.messages` (default true) and the `message_received` kind. Migration `MessageTextInPushes` (2026-12-31) adds `preference.message_text` (default true).

**Schema `messaging`** (Core):
- `conversation (id PK, subject_kind, subject_id, starter_id, owner_id, title_en, title_my, created_at, last_message_at, last_seq, starter_read_seq, owner_read_seq, starter_notified_seq, owner_notified_seq, starter_notified_at NULL, owner_notified_at NULL, starter_hidden_at NULL, owner_hidden_at NULL, starter_pinned_at NULL, owner_pinned_at NULL)`: unique `(subject_kind, subject_id, starter_id)`; checks for the kind, `starter_id <> owner_id` and every position between 0 and `last_seq`. Indexes `(starter_id, last_message_at DESC, id DESC)` and the same for `owner_id` (list keyset), and `(starter_id, created_at)` (daily limit). Sends lock the row (`FOR UPDATE`); starts and reveals take a per-user advisory lock (class 1701).
- `message (id PK, conversation_id FK → conversation ON DELETE CASCADE, seq, sender_id, body, sent_at, reply_to_seq NULL, sender_reaction NULL, recipient_reaction NULL, hidden_for_sender, hidden_for_recipient, edited_body NULL, edited_at NULL, edit_count, deleted_at NULL, sender_starred_at NULL, recipient_starred_at NULL)`: unique `(conversation_id, seq)`, `seq >= 1`, body 1–10000 characters (the service limit is lower), `reply_to_seq` below `seq`, reactions from a fixed list. `body` is what was sent first; `edited_body` is what people see. `shweeain_core` may update only the reactions, the hidden flags, the edit and delete columns and the stars (migrations `MessageActions`, `MessageEditing`, `ChatPinsAndStars`), never `body`. Partial index `ix_message_starred (conversation_id)` for messages with a star.
- `message_edit (message_id FK → message ON DELETE CASCADE, number) PK, body, edited_at`: the text of every edit; `shweeain_core` may only add and read.
- `report (id PK, conversation_id, message_id NULL, reporter_id, reported_user_id, reason, details NULL, evidence, created_at)`: no foreign key, so a report outlives the conversation; indexes on the reporter and `(reported_user_id, created_at)`.
- `contact_reveal (user_id, listing_id) PK, advertiser_id, revealed_at`: for the daily limit (index `(user_id, revealed_at)`); never holds contact values.
- `outbox` (`messaging.message_received` v1), like the other outboxes.
- Account deletion removes the person's conversations (with every message, for both sides), the reveals they made or that name them as advertiser, and unpublished outbox rows. Reports stay with their case; the reports the person made lose their reporter ID (ADR-0019).

## 5b. Administration schema (built in Phase 20)

ADR-0018. Admin migration `AdminInitial`; Profile `ProfileSuspension` adds `profile.user_profile.suspended_at`; Notification `NotificationModerationNotice` adds the `moderation_notice` kind.

**Schema `admin`** (Core). `shweeain_core` gets USAGE, SELECT and INSERT on every table and UPDATE on `report_case`, `user_report`, `suspension` and `appeal` (granted in the migration); no DELETE (except the feedback tables) or TRUNCATE anywhere, and no access to `__ef_migrations_history`.
- `report_case (id PK, subject_kind, subject_id, reported_user_id, status, priority, opened_at, last_report_at, report_count, due_at, closed_at NULL, closed_by NULL, outcome NULL, note NULL)`: one open case per `(subject_kind, subject_id, reported_user_id)` (partial unique index); checks for the kinds, `priority IN (0, 1)` and that closed fields match the status. Index `(status, priority, opened_at, id)` for the queue keyset, and `(reported_user_id, opened_at)`.
- `user_report (id PK, case_id, subject_kind, subject_id, reporter_id NULL, reported_user_id, reason, details NULL, source_report_id NULL, created_at)`: `source_report_id` (Messaging's report) is set exactly for conversation reports and unique; indexes for the reporter's daily count and per-subject duplicates. `reporter_id` is cleared when the reporter's account is deleted.
- `suspension (id PK, user_id, reason, note NULL, suspended_by, suspended_at, lifted_by NULL, lifted_at NULL, lift_note NULL)`: one active (`lifted_at IS NULL`) per user.
- `audit_log (sequence PK, occurred_at, actor_id, actor_roles, action, target_kind, target_id, reason NULL, details NULL, correlation_id NULL, previous_hash, hash UNIQUE)`: append-only. Row triggers refuse UPDATE and DELETE and a statement trigger refuses TRUNCATE (function `admin.audit_log_is_append_only()`), on top of the missing grants. Each `hash` is the SHA-256 of `previous_hash` and the entry's canonical JSON; the first entry follows 64 zeros. Indexes `(actor_id, sequence)` and `(target_id, sequence)`.
- Advisory locks: class 1801 (per reporter or account, keyed by its ID) and 1802 (the single audit head).
- Retention: §6. Migrations `AdminRetention` and `AdminCaseAbout` add columns, two tables and the erase functions.

## 6. Data retention (Phase 21, ADR-0019; PDPA review C-06 pending)

The final deletion of an account waits for an open urgent case against the person, through `profile.user_profile.deletion_retry_at`, at most 30 days after the request (ADR-0020).

One job in Core.Api (`Retention` section, hourly) erases what is past its period. Periods are owner decisions of 2026-12-24.

| Data | Retention | Setting |
|---|---|---|
| Drafts untouched | 180 days | `Listing` options |
| Listings and room requests the person deleted | 90 days | `DeletedAdDays` |
| Rented, expired, rejected, removed listings; found, expired, rejected requests | 1 year without change | `EndedAdDays` |
| Ads of a deleted account | Erased with the account | none |
| Any of these with a report case about it, or about a chat on it | Until the case is erased | none |
| Conversations with their messages | 1 year after the last message; at once when either person deletes the account | `ConversationDays` |
| Contact reveals | 1 year | `ContactRevealDays` |
| Report cases, their reports and the copied message text | 2 years after closing (minimum 1 year) | `ClosedCaseDays` |
| Appeals | 2 years after closing (minimum 1 year); the explanation is erased with the account | `ClosedAppealDays` |
| Feedback from the website, with its screenshot | 180 days after it was sent, done or not | `FeedbackDays` |
| Errors inside the app | 90 days after the error was last seen | `AppErrorDays` |
| Suspensions | 2 years after lifting or account deletion (minimum 1 year) | `SuspensionDays` |
| Code of a suspended person's e-mail address | 2 years | `BlockedIdentity:RetentionDays` |
| Published outbox rows | 7 days | `PublishedRetentionDays` |
| AI help records | 90 days; the member is removed when the account is deleted | `AiRequestDays` |
| Photos of erased or archived listings | 72 hours (Media clean-up), unless a case holds the listing | `Media` options |
| Audit log | 7 years (proposed), append-only; nothing erases it yet (K-163) | none |

Migrations:
- `ListingErasure`: `listing.listing.owner_deleted_at` and `listing.erase_ended_listings(uuid[], timestamptz)`.
- `WantedOwnerDeleted`: `wanted.wanted_ad.owner_deleted_at`.
- `MessagingRetention` (two indexes) and `MessagingReportSubject`: `messaging.report` gets `subject_kind`, `subject_id`, `title_en`, `title_my`; `reporter_id` may be null, and the runtime role may update only that column.
- `AdminRetention`: `suspension.account_deleted_at`; tables `blocked_identity (email_hash PK, reason, created_at, expires_at)` and `screened_account (user_id PK, screened_at)`; functions `admin.erase_closed_cases` and `admin.erase_ended_suspensions`.
- `AdRules` (ADR-0023): `ad_rules (id identity PK, changed_by, changed_at, listing_validity_days, listing_repost_hours, listing_reminder_days, listing_review, listing_review_first, listing_max_drafts, listing_max_photos, wanted_validity_days, wanted_repost_hours, wanted_review, wanted_max_open_ads, listing_days_after_move_in, listing_max_validity_days, listing_check_days, listing_answer_days, wanted_days_after_move_in, wanted_max_validity_days)` (the last six since `AdRuleDays`, with the configured values as defaults); the newest row applies. CHECK constraints for the ranges and for review (`flagged` or `all`). The runtime role has SELECT and INSERT only.
- `AiSettings` (ADR-0027): `ai_settings`, versions as in `ad_rules`; SELECT and INSERT only. `AiRequests` (schema `ai`): `request`. The migrator may not create schemas, so `init/03-ai-schema.sh` creates `ai` once.
- `SearchDailyStat` (ADR-0024, schema `search`): `search_daily_stat (day, country_code, kind, place, searches)`, PK on the first four; kinds `total`, `no_result` (empty place), `station`, `line`, `area`. No person, text or time of day. Written, read and deleted by Search.Api's role; Search.Indexer's role has no rights on it. Rows older than the current and the 12 previous months are deleted.
- `AdminAppeals` (ADR-0025): `appeal (id PK, subject_kind, subject_id, user_id, decision_reason, decision_by, decision_at, channel, recorded_by, explanation, created_at, due_at, status, closed_at, closed_by, note)`; one per decision (`ux_appeal_decision`), and `ck_appeal_decider` refuses a decision by the person who made the first one. Function `admin.erase_closed_appeals` never erases an appeal closed less than 365 days ago.
- `Feedback`: `feedback (id PK, topic, text, email, language, has_screenshot, created_at, status new|done, done_by, done_at)` and `feedback_screenshot (feedback_id PK/FK cascade, jpeg)`. The picture is in the database, not in object storage, so that both go together. No link to an account. `shweeain_core` may read, add and delete both, and update only `status`, `done_by`, `done_at`.
- `StaffNotices` (K-219): `staff_notice (kind, item_id PK, notified_at, reminded_at, gone_at)`, what staff were told by e-mail. No person and no text; a row goes a day after the item stopped waiting.
- `AppErrors` (2027-01-02): `app_error (id PK, fingerprint unique, platform, build, kind, page, trace, count, first_seen, last_seen)`, one row per error and app version. No account, no address, no message of the error. The runtime role may change only `count` and `last_seen`.
- `WantedAreas`: `wanted.wanted_ad.area_ids`, empty for existing requests, at most 20 (`ck_wanted_ad_sets`).
- `WantedPreferredAmenities`: `wanted.wanted_ad.preferred_amenity_ids`, empty for existing requests, at most 20 (`ck_wanted_ad_sets`).
- `WantedRemovedAt`: `wanted.wanted_ad.removed_at`, set when a moderator removes a request. `ListingRestored`: the history action `restored`.
- `AdminCaseAbout`: `report_case.about_kind` and `about_id`, the ad a reported chat was about.

The erase functions run with the owner's rights, have a fixed search path and are executable by `shweeain_core` only (limits: K-161).

## 7. Operations

- Extensions: `postgis`, `pg_trgm`, `btree_gist`, `pgcrypto`.
- Backups: a daily encrypted dump of both databases, kept 14 days (`scripts/backup`, ADR-0021), plus continuous backup where the hosting offers it. Restore drill at each release.
- `search` is rebuildable from the source and need not be in point-in-time recovery scope, except `search_daily_stat`: the search counts exist only there. The daily dump contains them.
- Connection pooling: Npgsql pooling per service; PgBouncer when there are several hosts.
