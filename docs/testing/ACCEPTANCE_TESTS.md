# Acceptance Tests

Status: **written in Phase 21 (2026-12-25)**. One row per thing a person must be able to do. "Automatic" tests run in CI on
every change; "by hand" is what no automatic test covers and must be done before launch.

Whole journeys (`JourneyTests`) go through the real gateway, Core.Api, Search.Api, Search.Indexer, PostgreSQL and RabbitMQ.
Only Keycloak and the photo store are replaced there; both have their own tests (`KeycloakTests`, `MediaStorageTests`).

## Member journeys

| # | Accepted when | Automatic | By hand |
|---|---|---|---|
| A-01 | A person registers and signs in, in Myanmar or English | `KeycloakTests`; app `auth_test` | Real phone; e-mail through the real provider |
| A-02 | An advertiser posts an ad with photos; the first ad waits for a moderator and is invisible until then | `JourneyTests`, `DraftApiTests`; app `post_test` | Real phone camera and gallery |
| A-03 | An approved ad appears in search with its photo within seconds, never with the unit number | `JourneyTests`, `SearchPipelineTests` | |
| A-04 | Rooms are found by station, line, price, room and house rules; unknown values never count as "no" or zero | `SearchReadModelTests`, `SearchLocationTests`, `SearchApiTests`; app `search_screens_test` | |
| A-05 | Results are never repeated or skipped while paging, and the count is right | `SearchReadModelTests`, `SearchLocationTests` | |
| A-06 | A saved search alerts once for a new fitting ad | `JourneyTests`, `SavedApiTests`, `NotificationTests`; app `saved_test` | Push on a real phone (K-122) |
| A-07 | A saved room that is gone stays in the list as unavailable | `JourneyTests`, `SavedApiTests`; app `saved_test` | |
| A-08 | Tenant and advertiser chat; blocking stops both sides | `JourneyTests`, `MessagingApiTests`; app `messaging_test` | Two real phones |
| A-09 | A room request reaches advertisers with a fitting ad | `JourneyTests`, `WantedApiTests`; app `wanted_test` | |
| A-10 | An advertiser edits, pauses, resumes, marks as rented, reposts and deletes an ad | `MyListingApiTests`; app `my_ads_test` | |
| A-11 | A person downloads their data and deletes their account | `AdminApiTests` (export), `ProfileApiTests`; app `account_data_test` | Done on the emulator 2026-12-24 |
| A-12 | Every app screen works in both languages, light and dark, with double text size | app `accessibility_test`, golden tests | Screen reader on a real phone (K-179) |

## Website

| # | Accepted when | Automatic | By hand |
|---|---|---|---|
| A-20 | Visitors search and open ads without signing in, in both languages, on phone and desktop | Playwright `pages.spec`, `layout.spec` | |
| A-21 | Search engines are kept out until launch and get the right pages afterwards | Playwright `seo.spec`; `SearchApiTests` (sitemap) | Search console after launch |

## Moderation

| # | Accepted when | Automatic | By hand |
|---|---|---|---|
| A-30 | Only staff with a second factor reach the portal and the admin API; the gateway never serves it | `AdminApiTests`, `KeycloakTests`, `JourneyTests`; portal `auth.spec` | |
| A-31 | A report reaches the queue; a removed ad leaves search and its owner learns the reason | `JourneyTests`, `AdminApiTests`; portal `flow.spec` | |
| A-32 | A suspension hides the person's ads and stops them; lifting it lets them continue | `JourneyTests`, `AdminApiTests` | |
| A-33 | Every staff decision is in the audit log and changes to the log are found | `AdminApiTests` | |

## Across everything

| # | Accepted when | Automatic | By hand |
|---|---|---|---|
| A-40 | Errors never show internal details; logs never hold passwords, tokens, unit numbers or message texts | `ErrorResponseTests`, `JourneyTests` | |
| A-41 | At least 80 % of the lines in Domain and Search projects are tested (NFR-MNT-01) | `scripts/coverage.mjs` in `ci-dotnet` | |
| A-42 | A backup restores to the same data | CI `restore-drill` | On the real server (K-180) |
| A-43 | Speed targets are met | | `run-search-bench.ps1`; again on the real server (K-184) |
| A-44 | An admin adds, corrects and closes a station; search follows; the audit log shows old and new values; others can only look | `AdminApiTests` (master data), portal `master-data.spec.ts` | Done by the owner 2026-12-25 with a station name (local system) |
| A-45 | A dataset import does not silently undo a staff correction | `AdminApiTests` (master data) | |
| A-46 | An advertiser ticks amenities or skips them; seekers see them on the ad in their language and find the ad with the filter; unticked is never shown as "no" | app `amenities_test`, `DraftApiTests`, `ListingApiTests`; website `pages.spec.ts` | Once on a device against the real services |
| A-47 | An admin changes the ad rules; new ads follow them, ads online keep their end date, review cannot be turned off, the audit log shows old and new values; other staff do not see the page | `AdminApiTests` (settings), portal `settings.spec.ts` | Once in the portal against the real services |
| A-48 | Searches are counted per day and place without the person; an admin sees them with ads and reports, numbers below 10 stay hidden, and other staff do not see the page | `SearchStatisticsTests`, `AdminApiTests` (statistics), portal `statistics.spec.ts` | Once in the portal against the real services |
| A-49 | The owner of a removed ad asks once within 30 days; a different moderator accepts (the ad comes back hidden) or declines, and the owner is told; an appeal by e-mail is recorded and lifts the suspension when another administrator accepts it | `AppealTests`, `AdminApiTests` (appeals), `KeycloakTests` (address on the sign-in page), portal `appeals.spec.ts`, app `appeals_test.dart` | Once with two staff accounts and one member against the real services |
| A-50 | A moderator ticks several waiting ads, confirms one reason, and all are rejected; every advertiser is told; an ad that cannot be rejected is reported and does not stop the others | `AdminApiTests` (bulk), portal `bulk.spec.ts`, `bulk.test.ts` | Once in the portal with a few test ads |
| A-51 | Somebody looking for a room ticks up to 10 amenities they would like; owners see them on the request in their language; rooms that do not state them still match | `WantedAdTests`, `WantedEventsTests`, `WantedApiTests`, app `wanted_test`, portal `bulk.spec.ts` | Done once 2026-12-25 on the Android emulator against the local services, in English |
| A-52 | People choose regions and towns in the room search and in a Room Wanted ad (at most 5); a room matches near a chosen station or in a chosen area | `WantedMatcherTests`, `WantedEventsTests`, `WantedApiTests`, `SearchApiTests`, app `search_screens_test`, `search_data_test`, `wanted_test`, portal `bulk.spec.ts` | Once in the app against the real services |
| A-53 | An advertiser lets AI write, translate or improve the text of a room ad, checks it and takes it over or not; phone, name and address are never sent; daily limit and monthly budget hold; without AI the template works | `ShweEain.Ai.Tests`, `AdminApiTests.Ai`, `settings.spec.ts`, `post_test.dart` | Automated: passed. Tried 2026-12-25 on the emulator with sample texts; the real service is not tried |

## The 25 mandatory search scenarios

The requirements matrix names the scenario numbers per requirement. The scenarios themselves (master instructions §34) are
not in the repository, so nobody can check yet that each of the 25 is covered word for word. **Owner action (D-01):** save
the master instructions; then each scenario gets a row here.

## Not covered by any automatic test

- The app against the real services: its tests use a fake server. The API contract is tested on both sides, not together (K-185).
- iPhone (K-03) and real Android phones (K-16).
