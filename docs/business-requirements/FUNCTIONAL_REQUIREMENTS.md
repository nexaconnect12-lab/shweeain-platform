# Functional Requirements

Status: **Draft v1.0.** IDs are stable and referenced by the RTM. Detailed acceptance criteria are written per phase in `docs/testing/ACCEPTANCE_TESTS.md`.

## FR-SRCH — Search and Discovery
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-SRCH-01 | Location search: area, district, postal code, building, current location (with permission), map viewport, radius | BR-01 | 07–08 |
| FR-SRCH-02 | Multiple MRT/LRT station selection across lines (autocomplete by name or code, grouped by line, line colours, whole-line selection, interchanges, chips) | BR-01 | 08 |
| FR-SRCH-03 | MRT distance options 250 m to 2 km, or any. Straight-line distance, labelled as such | BR-01 | 08 |
| FR-SRCH-04 | OR across stations and lines, deduplicated results, nearest matching station and distance shown | BR-01 | 08 |
| FR-SRCH-05 | Price filters with a pricing basis (per person, per bed, per room, per property), deposit, agent fee, utilities, recurring and upfront charges, estimated move-in cost, flagged when incomplete | BR-01 | 07 |
| FR-SRCH-06 | Room type, rental arrangement, bathroom, property type, furnishing, bed type filters | BR-01 | 07 |
| FR-SRCH-07 | Occupancy filters: max permitted, current occupants, available spaces, group size, max sharing | BR-01 | 07 |
| FR-SRCH-08 | Cooking and house-rule filters with an explicit unknown state | BR-01 | 07 |
| FR-SRCH-09 | Availability filters: immediate, from date, date range, flexible, duration, recently confirmed | BR-01 | 07 |
| FR-SRCH-10 | Amenity filters (AND), amenities as master data | BR-01 | 07 |
| FR-SRCH-11 | Advertiser filters: owner, authorised tenant, agent, verified contact, has photos, no agent fee, hide viewed or blocked | BR-01, BR-09 | 07, 12 |
| FR-SRCH-12 | Sorting: best match, price ascending and descending, lowest initial payment, nearest MRT, latest, recently updated, earliest availability, fewest occupants, recently confirmed | BR-01 | 09 |
| FR-SRCH-13 | Live result count, reset and remove filters, persistent state, stable pagination or infinite scroll | BR-01 | 09–10 |
| FR-SRCH-14 | List and map views with clustering | BR-01 | 08, 10 |
| FR-SRCH-15 | Empty-result suggestions that never silently relax required filters | BR-01 | 10 |
| FR-SRCH-16 | Recent and popular searches, search sharing | BR-01, BR-12 | 10, 17 |
| FR-SRCH-17 | Saved searches (named, several per user) with instant or daily alerts, deduplicated, with history | BR-11 | 16 |

## FR-LST — Listings
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-LST-01 | Guided creation wizard (23 steps, progressive disclosure) | BR-02 | 13 |
| FR-LST-02 | Draft autosave and resume | BR-02 | 13 |
| FR-LST-03 | Postal-code lookup and automatic nearby-MRT calculation | BR-02 | 05, 13 |
| FR-LST-04 | Photo upload, compression, EXIF stripping, reorder, cover photo | BR-02 | 13 |
| FR-LST-05 | Template-based bilingual description generator | BR-02, BR-13 | 13, 18 |
| FR-LST-06 | Preview, advertiser declarations, publish | BR-02, BR-16 | 13 |
| FR-LST-07 | Lifecycle states and configurable expiry and reminders | BR-05 | 06, 14 |
| FR-LST-08 | My Advertisements: edit, pause, resume, mark rented, update price or availability, archive, delete per retention, share, stats | BR-03 | 14 |
| FR-LST-09 | Repost with confirmation, cooldown, duplicate prevention, history | BR-03, BR-05 | 14 |
| FR-LST-10 | Revision and publication history | BR-05 | 14 |
| FR-LST-11 | Duplicate-ad detection | BR-05 | 13–14 |
| FR-LST-12 | Unit number hidden publicly by default | BR-16 | 13 |
| FR-LST-13 | Occupancy validated against regulatory rule data | BR-16 | 06 |

## FR-WNT / FR-RMT — Room Wanted and Roommate
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-WNT-01 | Structured Room Wanted requests | BR-10 | 15 |
| FR-WNT-02 | Advertisers can discover matching requests | BR-10 | 15 |
| FR-RMT-01 | Roommate ads (wanted, existing tenant seeking, group) with privacy controls | BR-10 | 15 |

## FR-ACC — Identity and accounts
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-ACC-01 | Keycloak OIDC with PKCE: register, verify email or phone, login, logout, reset, refresh | BR-07 | 11 |
| FR-ACC-02 | Google sign-in. Apple sign-in where required | BR-07 | 11 |
| FR-ACC-03 | Role- and permission-based authorisation. Admin MFA | BR-09 | 11, 20 |
| FR-ACC-04 | Advertiser capability, contact verification, declarations | BR-09 | 12 |
| FR-ACC-05 | Account suspension and deletion (app store requirement) | BR-16 | 11, 23 |
| FR-ACC-06 | Settings: language, appearance, privacy, notifications | BR-08 | 11 |
| FR-ACC-07 | Terms of use accepted before the first post, upload or message | BR-16 | 22 |

## FR-MSG / FR-NTF / FR-SHR
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-MSG-01 | Ad-linked real-time conversations, unread counts, history | BR-09 | 17 |
| FR-MSG-02 | Block and report, spam and rate limits | BR-09 | 17 |
| FR-MSG-03 | Consent-based external contact (phone, WhatsApp, Messenger, Telegram, Viber) | BR-09 | 12, 17 |
| FR-NTF-01 | Push notifications (FCM, APNs), preferences, history, localisation | BR-11 | 16 |
| FR-SHR-01 | Share sheet, Facebook, WhatsApp, Telegram, Viber, QR, share cards, universal and app links | BR-12 | 17, 19 |

## FR-TEN — Tenant experience
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-TEN-01 | Favourites (synced), recently viewed | BR-01 | 10, 16 |
| FR-TEN-02 | Listing detail shows all required fields (agreement section 11) | BR-01 | 10 |
| FR-TEN-03 | Advertiser profile | BR-09 | 12 |

## FR-AI — AI assistant
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-AI-01 | Title and description generation, `my`↔`en` translation, readability improvement, field suggestions | BR-13 | 18 |
| FR-AI-02 | Advertiser review is mandatory. No invented facts. Provider abstraction, quotas, cost limits, fallback | BR-13 | 18 |

## FR-WEB — Public website
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-WEB-01 | Responsive public search and listing pages, SEO metadata, sitemap | BR-12 | 19 |
| FR-WEB-02 | MRT landing pages | BR-12 | 19 |
| FR-WEB-03 | Private and removed content is not indexed | BR-16 | 19 |

## FR-ADM — Administration
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-ADM-01 | Users, advertisers, listings, moderation queue, reports, scam investigation, suspensions | BR-09, BR-14 | 20 |
| FR-ADM-02 | Master data: countries, currencies, locations, MRT lines and stations, amenities, room types, house rules, regulatory rules | BR-14, BR-15 | 05, 20 |
| FR-ADM-03 | Configuration: lifecycle, repost, notification templates, AI, feature flags | BR-14, BR-17 | 20 |
| FR-ADM-04 | Business and search analytics, tamper-resistant audit logs, support requests | BR-14 | 20 |

## FR-I18N
| ID | Requirement | BR | Phase |
|---|---|---|---|
| FR-I18N-01 | `my` (Unicode) and `en` for UI, validation messages, notifications, emails, dates, currency and numbers | BR-08 | 04+ |
| FR-I18N-02 | Configurable country, currency, time zone, address format, transport types, regulations, units | BR-15 | 05 |
