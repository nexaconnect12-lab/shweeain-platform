# Phase 06 Review — Property, Room and Listing Domain

Date: 2026-12-17 · Reviewers: Code Reviewer, Security Reviewer and Search Architect agents (read-only) · Scope: the
uncommitted Phase 06 changes (Reference and Listing modules, `GET /listings/v1/listings/{id}`, Core.Tools
`import-reference` / `seed-listings`, migrations, seed data, tests).

Before fixes: build 0 warnings, 234/234 tests. After fixes: build 0 warnings (`-p:CI=true`), **248/248 tests**
(67 Listing/Reference unit, 79 Location unit, 61 integration against PostGIS, 12 architecture, 29 others), both
migrations in sync with the model (`has-pending-model-changes`), repository checks pass.

No critical or blocking findings. Code review: 4 major, 5 minor, 3 nits. Security review: 3 medium, 7 low. Search
review: 4 "must fix in Phase 06", 6 "document", 3 "later".

## Fixed in Phase 06

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Code 1 | Major | One commit could emit `price_changed` and `availability_changed` with the same `aggregateVersion`; version-aware consumers would drop the second | One event per commit: the most specific type, `availabilityChanged` flag on `price_changed`; a later snapshot event in the same commit replaces the earlier one | `Inv08_one_commit_raises_one_event_even_when_price_and_availability_change` |
| 2 | Code 2 | Major | Approval did not re-check standing or compliance (a suspended advertiser's listing could go live) | `Approve(property, PublishContext)` re-runs completeness, standing (INV-09, INV-11) and compliance with the property locked (INV-06) | `Approval_rechecks_standing_and_compliance` |
| 3 | Code 3 | Major | Retry-on-failure without a success check could repeat a committed write (duplicate property/draft) | No automatic retry for the Listing context; idempotency keys come with write endpoints (K-31) | — |
| 4 | Code 4, Search 1 (part) | Major | Snapshot had no postal code for the search index | `postalCode` (and `otherOccupants`, Search 11) added to the snapshot | `Publish_writes_listing_history_and_outbox_in_one_transaction` |
| 5 | Search 2 | Must fix | `availability_confirmed` advanced the version without carrying state | Carries the full snapshot plus `confirmedAt` | Integration (outbox) |
| 6 | Search 3 | Must fix | Payload shapes differed (`data` vs `data.snapshot`) | Snapshot events: `data = { snapshot, extras }`; visibility events `{ listingId, reasonCode }` (DOMAIN_EVENTS §4 "as built") | Integration (outbox) |
| 7 | Code 5, Search | Minor | Edits while paused or under review emitted snapshot events with a hidden state | Snapshot events only for active listings | `Edits_while_paused_raise_no_events` |
| 8 | Code 6 | Minor | One transaction for a whole expiry batch; one concurrent edit rolled all back | One unit of work per listing; a concurrent change is skipped until the next run | `Inv04_and_inv05_expiry_repost_and_cooldown_follow_configuration` |
| 9 | Code 7 | Minor | No foreign key `listing.property_id → property` | Migration `ListingPropertyForeignKey` (`RESTRICT`) | Migrations in sync |
| 10 | Code 8, Search 4 | Minor | `property.updated` path unused and versioned by the property | `IntegrationEvents.ForProperty` removed until a property edit command exists; rule recorded in DOMAIN_EVENTS (K-31) | — |
| 11 | Code 9 | Minor | Test gaps | Added: concurrent submits for one offer, history protection, draft deletion, moderator removal, approval re-check, invisible characters, reason codes, outbox postal code | 14 new tests |
| 12 | Code 11 | Nit | Unknown HDB minimum lease reported as "too short" | Separate `listing.min_lease_required` | `Inv07_hdb_minimum_lease_comes_from_rule_data` |
| 13 | Code 12 | Nit | `Resume` relied on the database for a non-null expiry | Domain guard | `Resume_after_expiry_is_refused` |
| 14 | Security M1 | Medium | Deleting a listing cascaded away the append-only publication/repost history | History foreign keys `RESTRICT` (edited in the unreleased `InitialListing` migration) | `Deleting_a_published_listing_cannot_cascade_away_its_history` |
| 15 | Security M3 | Medium | `seed-listings` ran against any database when `DOTNET_ENVIRONMENT` was unset | Also requires `Postgres:Host` to be localhost / 127.0.0.1 / ::1 | Manual (Core.Tools) |
| 16 | Security L1 | Low | Moderator commands (skip the owner check) sat on the advertiser-facing service | Moved to `ListingModerationService` | `Drafts_can_be_deleted_and_moderators_remove_with_a_reason_code` |
| 17 | Security L2 | Low | Public view wraps the snapshot with internal IDs | API test asserts no advertiser, property or room IDs in the body | `Active_listing_is_public_without_advertiser_or_moderation_data` |
| 18 | Security L3 | Low | Bidi overrides, zero-width space, BOM accepted in listing text | Rejected; ZWJ/ZWNJ kept for Myanmar (THREAT_MODEL T-25) | `Localized_text_rejects_invisible_and_bidi_characters` |
| 19 | Security L4 | Low | Free-text removal reason went into events | Reason code `^[a-z][a-z0-9_.]{1,59}$` | `Removal_reason_must_be_a_code` |
| 20 | Security L5 (part) | Low | Invalid amenity IDs were looked up before the count cap | Cap checked first | — |
| 21 | Architecture (self) | — | Listing used a Reference domain enum through the Reference API | `RegulatoryRuleKind` in the Reference API; architecture test forbids other modules' domain/infrastructure | `Listing_reaches_other_modules_only_through_their_application_layer` |

## Deferred (tracked)

| Finding | Tracked as |
|---|---|
| Security M2: exact home of single-dwelling properties is public | K-33 (owner decision), THREAT_MODEL T-23 |
| Search 1 (area_id/district), 6 (multi-room filters), 7 (cost completeness), 8 (expires_at in the read model), 10 (Profile/Media defaults) | K-32, DOMAIN_EVENTS §4 "as built" |
| Search 9: which price bases each arrangement allows beyond per_bed/per_property | K-32 note; owner decision with the wizard (Phase 13) |
| Security L5 (price sanity limits, availableFrom range), L6 (silent revoke skip), L7 (public GET in a tracked unit of work), Code 10 (partial seed rerun) | K-34 |
| Security L1 moderator principal, BOLA helper; idempotency keys | K-31, K-23 |
| Room removal guard (`RoomInUseAsync` unused) | K-31 (no property edit command yet) |
| Search 13: GIN index on `room_ids` | Later, when a query needs it |
