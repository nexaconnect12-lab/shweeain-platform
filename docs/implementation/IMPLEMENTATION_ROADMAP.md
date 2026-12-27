# Implementation Roadmap

Phases follow master instructions section 33. Each phase needs owner approval to **start** and must meet the Definition of Done to **finish**.

| Phase | Name | Key outputs | Depends on | Status |
|---|---|---|---|---|
| 00 | Project Agreement and Brand | Agreement, competitor matrix, requirements, RTM, proposals | — | **Approved 2026-12-16** |
| 01 | Architecture and Technical Design | Bounded contexts, domain model, DB, search, security, API standards, deployment, ADRs accepted | 00 | **Approved 2026-12-16** |
| 02 | Repository and Claude Code Foundation | Git init, branch, `.claude/agents`, conventions, scripts, CI skeleton | 01 | **Approved 2026-12-16** |
| 03 | Infrastructure Foundation | Docker Compose: Postgres+PostGIS, Redis, RabbitMQ, Keycloak, MinIO, YARP, health, OTel | 02 | **Approved 2026-12-17** |
| 04 | Mobile Design System | Flutter app shell, tokens, typography (Myanmar), components, l10n, themes, tab bar | 02 | **Approved 2026-12-18** |
| 05 | Country, Location and MRT Master Data | Country, currency, location, postal lookup, MRT/LRT import, interchanges | 03 | **Approved 2026-12-17** |
| 06 | Property, Room and Listing Domain | Aggregates, invariants, occupancy and pricing, lifecycle, synthetic data | 05 | **Approved 2026-12-17** |
| 07 | Core Search Engine | Read model, search API, filters, pagination, tests | 06 | **Approved 2026-12-17** |
| 08 | Advanced MRT and Geospatial Search | Multi-MRT, radius, nearest station, dedup, map viewport | 07 | **Approved 2026-12-17** |
| 09 | Search Ranking and Performance | Ranking, sorting, count, autocomplete, cache, sync, reconciliation, load test | 08 | **Approved 2026-12-18** |
| 10 | Tenant Mobile Search Experience | Explore, MRT picker, filters, results, map, detail | 04, 09 | **Approved 2026-12-19** (map deferred, K-66) |
| 11 | Authentication and User Profiles | Keycloak integration, profiles, settings | 03 | **Approved 2026-12-18** |
| 12 | Advertiser Onboarding | Capability, contact verification, declarations, profile | 11 | Approved by owner 2026-12-20 |
| 13 | Advertisement Creation and Media | Wizard, drafts, media, preview, publish | 12, 06 | **Approved 2026-12-20** (CI not run, K-08; device run K-100) |
| 14 | Advertisement Management and Reposting | My Ads, lifecycle actions, repost, stats | 13 | **Approved 2026-12-20** (CI not run, K-08; local-stack and device run K-100) |
| 15 | Room Wanted and Roommate | Requests, roommate ads, matching | 14 | **Approved 2026-12-20** (CI not run, K-08; local-stack and device run K-100) |
| 16 | Saved Rooms and Search Alerts | Favourites, saved searches, push alerts | 09, 11 | **Approved 2026-12-20** (push off until Firebase, K-122; CI not run, K-08; local-stack and device run K-100) |
| 17 | Messaging and Social Sharing | Chat, blocking, contacts, share, deep links | 11 | **Approved 2026-12-21** (CI not run, K-08; local-stack and device run K-100; hub through the gateway and backplane K-131; app links off K-132) |
| 18 | AI Advertisement Assistant | Templates, AI provider, translation, controls | 13 | **Approved 2026-12-25** (off until the owner adds a key; real service not tried, K-193) |
| 19 | Public Website and SEO | Next.js site, MRT pages, sitemap | 09 | **Approved 2026-12-20** (noindex until go-live, K-85, K-89; CI not run, K-08) |
| 20 | Administration and Moderation | Admin portal, moderation, master data, audit | 14 | **Approved 2026-12-21** (trust-and-safety scope; configuration and analytics came as follow-ups, K-144; **master data editing approved 2026-12-25**; CI not run, K-08) |
| 21 | Security, Localisation and Quality | Security review, l10n, accessibility, E2E, performance, DR test | all | **Security hardening approved 2026-12-24** (owner scope). **Privacy and retention approved 2026-12-24.** **Data export and account deletion in the app approved 2026-12-24.** **Myanmar sign-in and e-mails approved 2026-12-24.** **Accessibility approved 2026-12-24.** **Disaster recovery approved 2026-12-24.** **Performance approved 2026-12-25.** **Quality approved 2026-12-25.** |
| 22 | Mobile Beta | Signing, devices, TestFlight, Play testing | 21 | In progress (Android part) |
| 23 | Production Release | Infrastructure, domains, store submission (approval gated) | 22 | Not started |
| 24 | Growth and Operations | Monitoring, relevance, retention | 23 | Not started |
| 25 | Advanced and Future Modules | Commute, NL search, monetisation, community modules | approval | Not started |

**Recommended parallelisation once Phase 02 is done:** 03 (infrastructure) runs alongside 04 (design system). The critical path is 05 → 06 → 07 → 08 → 09 → 10.
**Suggested first MVP milestone ("Search Alpha"):** Phases 03, 05, 06, 07, 08 plus a minimal Phase 10, with synthetic listings. This proves the core differentiator early.
