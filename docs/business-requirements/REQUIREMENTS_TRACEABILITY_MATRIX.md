# Requirements Traceability Matrix

Status key: `Proposed` (documented only) · `Designed` (Phase 01 design draft exists) · `Implemented` · `Tested` · `Accepted`.
**As of 2026-12-17:** Phase 05 implemented the location master data (rows marked below); everything else is design only. Requirements with an approved Phase 01 design are `Designed` (Phase 01 approved by the owner 2026-12-16). Scenario numbers refer to the 25 mandatory search scenarios in the master instructions §34 (not yet stored in the repository, D-01).

| Req | Summary | Phase | Design doc | Tests (planned) | Status |
|---|---|---|---|---|---|
| FR-SRCH-01 | Location search | 07–08 | SEARCH_FILTER_SPECIFICATION §3.1, §6.2 | Scenarios 22, 23; `SearchLocationTests` (areas with descendants, postal code, point, OR, viewport AND) | Implemented in API (Phase 08); UI Phase 10 |
| FR-SRCH-02 | Multi-MRT selection | 08 | MRT_SEARCH_DESIGN §1, §5, §8 | Scenarios 2, 3, 4; station and line filters, autocomplete and line list tests | Implemented in API (Phase 08); picker UI Phase 10 |
| FR-SRCH-03 | MRT distance options | 08 | SEARCH_FILTER_SPECIFICATION §3.1; MRT_SEARCH_DESIGN §2, §8 | Scenario 22; inclusive boundary at exactly `maxDistanceM`; validation cases | Implemented (straight-line, `straightLine: true` in results) |
| FR-SRCH-04 | OR, dedup, nearest station | 08 | MRT_SEARCH_DESIGN §3, §4, §7, §8 | Scenarios 4, 5; interchange once, nearer station shown, station moved, nearest_mrt paging | Implemented |
| FR-SRCH-05 | Price and financial filters | 07 | SEARCH_FILTER_SPECIFICATION §3.2, §6.1 | Scenarios 1, 10, 20; SearchReadModelTests (filters, boundaries) | Implemented (Phase 07, approved 2026-12-17) |
| FR-SRCH-06 | Room type filters | 07 | SEARCH_FILTER_SPECIFICATION §3.3, §6.1 (any room) | Scenario 8; SearchReadModelTests | Implemented (Phase 07, approved 2026-12-17) |
| FR-SRCH-07 | Occupancy filters | 07 | SEARCH_FILTER_SPECIFICATION §3.4 | Scenarios 6, 7; SearchReadModelTests | Implemented (Phase 07, approved 2026-12-17) |
| FR-SRCH-08 | Cooking and house rules | 07 | SEARCH_FILTER_SPECIFICATION §3.5 | Scenarios 9, 13; SearchReadModelTests | Implemented (Phase 07, approved 2026-12-17) |
| FR-SRCH-09 | Availability | 07 | SEARCH_FILTER_SPECIFICATION §3.6, §6.1 | Scenario 11; SearchReadModelTests | Implemented (Phase 07, approved 2026-12-17; open Q-1) |
| FR-SRCH-10 | Amenities (AND) | 07 | SEARCH_FILTER_SPECIFICATION §3.7 | Scenario 12; SearchReadModelTests | Implemented (Phase 07, approved 2026-12-17; K-38) |
| FR-SRCH-11 | Advertiser filters | 07, 12 | SEARCH_FILTER_SPECIFICATION §3.8 | SearchReadModelTests (filters work; data from Profile in Phase 12, K-38) | Partly implemented (Phase 07) |
| FR-SRCH-12 | Sorting | 07–09 | SEARCH_FILTER_SPECIFICATION §5; SEARCH_RANKING §4 as built | Scenario 21; pagination theory for 9 sorts; unknown-last and best-match tests | Implemented, `nearest_mrt` since Phase 08 (missing last, then distance); golden ordering test `SearchRankingTests` and the `base_score` decision in Phase 09 (query-time score kept); offline relevance evaluation Phase 24 |
| FR-SRCH-13 | Count, state, pagination | 07–10 | SEARCH_FILTER_SPECIFICATION §6; API_DESIGN §8 | Scenario 21; keyset pages never skip or repeat; count equals search | Implemented in API (Phase 07); client state Phase 10 |
| FR-SRCH-14 | List and map | 08, 10 | SEARCH_FILTER_SPECIFICATION §3.1 (viewport), §6.2 | Scenario 23; viewport AND tests | Viewport filter implemented (Phase 08); map UI Phase 10; map pins need an approximate point (K-42) |
| FR-SRCH-15 | No silent relaxation | 10 | SEARCH_FILTER_SPECIFICATION §1 G-7, §7 | TBD | Designed |
| FR-SRCH-16 | Recent, popular, share | 10, 17 | — | TBD | Proposed |
| FR-SRCH-17 | Saved searches and alerts | 16 | DOMAIN_MODEL §6; DATABASE_DESIGN §5; DOMAIN_EVENTS | Scenario 19 | Designed |
| FR-LST-01…13 | Listing creation and lifecycle | 06, 13, 14 | DOMAIN_MODEL §1 (state machine, INV-01…11) | Scenarios 14–18; Phase 06: `ShweEain.Listing.Tests` (INV-01…09, INV-11, state machine), `ShweEain.Core.IntegrationTests/ListingTests.cs` (INV-02, INV-04…07 on PostGIS, concurrency), `ListingApiTests.cs` (FR-LST-13: 404/410) | **Domain, lifecycle and public detail implemented (Phase 06)**; wizard, media and write endpoints in 13–14; INV-10 by absence (K-30) |
| FR-WNT-01…02, FR-RMT-01 | Wanted and roommate | 15 | DOMAIN_MODEL §5 | TBD | Designed (outline) |
| FR-ACC-01 | Keycloak OIDC + PKCE sign-in | 11 | ADR-0004; SECURITY_ARCHITECTURE §1–2 | `KeycloakTests` (real Keycloak 26.7 with the checked-in realm: code + PKCE, PKCE enforced, audience, roles, `sub`); `AuthenticationTests` (token type, audience, issuer, expiry, key, `sub`, forged roles) | Implemented (backend, Phase 11); app screens Phase 19 |
| FR-ACC-02 | Google and Apple sign-in | 11 | infrastructure/docker/README.md | — | Google present but disabled; Apple not available in stock Keycloak (K-49) |
| FR-ACC-03 | Roles and permissions; admin MFA | 11, 20 | SECURITY_ARCHITECTURE §2 | `AuthenticationTests` (role → permission, missing role 403) | Implemented for `user` → `profile.manage` (Phase 11); admin roles and MFA Phase 20 |
| FR-ACC-04 | Advertiser capability, contact verification, declarations | 12 | DOMAIN_MODEL §4 | TBD | Designed. Blocks (BR-09 safety) built in Phase 11: `ProfileApiTests`, `ProfileSearchTests` (search filter through RabbitMQ) |
| FR-ACC-05 | Account deletion (app stores) and suspension | 11, 23 | API_DESIGN §9; ADR-0011 | `ProfileApiTests` (pause at request, cancel, grace period, listings archived and drafts deleted, Keycloak user deleted, 410 afterwards, retry after a Keycloak failure), `KeycloakTests` (admin client deletes and signs out), `AccountClosureTests`, `ProfileServiceTests` | Deletion implemented (Phase 11); suspension Phase 20; retention of remaining data Phase 23 (K-51) |
| FR-ACC-06 | Settings: language, appearance, notifications, privacy | 11 | API_DESIGN §9 | `ProfileApiTests` (PATCH, strict fields), `DisplayNameTests`, `UserProfileTests` | Implemented (backend, Phase 11); app screens Phase 19 |
| FR-MSG-01…03 | Messaging | 17 | BOUNDED_CONTEXTS; API_DESIGN §6 | TBD | Proposed |
| FR-NTF-01 | Push notifications | 16 | DOMAIN_EVENTS §3 | Scenario 19 | Proposed |
| FR-SHR-01 | Sharing and deep links | 17, 19 | THREAT_MODEL T-16 | TBD | Proposed |
| FR-TEN-01…03 | Tenant experience | 10, 12, 16 | MOBILE_SCREEN_SPECIFICATIONS (Phase 04/10) | Widget tests | Proposed |
| FR-AI-01…02 | AI assistant | 18 | THREAT_MODEL T-13 | TBD | Proposed |
| FR-WEB-01…03 | Website and SEO | 19 | SECURITY_ARCHITECTURE §1 (BFF) | E2E | Proposed |
| FR-ADM-01…04 | Admin | 05, 20 | DOMAIN_MODEL §2–3, §7; SECURITY_ARCHITECTURE §6 | E2E; master-data import: `DatasetImportTests` | Master-data import implemented and tested (Phase 05); admin portal editing: Designed (Phase 20) |
| FR-I18N-01…02 | Localisation | 04, 05 | DOMAIN_MODEL §1 (LocalizedText); API_DESIGN §3 | Scenario 25; `LocalizedNameTests` | Location names en/my with English fallback implemented and tested (Phase 05); mobile UI strings en/my with parity, placeholder, Unicode and glyph tests (Phase 04, `apps/mobile/test/l10n`); Myanmar copy awaits native-speaker review (D-20) |
| NFR-PERF-01…07 | Performance and consistency | 09 | SEARCH_PERFORMANCE_PLAN §7; DOMAIN_EVENTS §5, §7 | k6 `search-load.js`; PHASE_09_SEARCH_BENCHMARK; `SearchOperationsTests`; `Concurrent_searches_never_share_a_connection` | Search, count and autocomplete **measured locally** at 100k listings (p95 60 / 43 / 2.5 ms, K-44); two worst cases above budget (K-48); sync latency metric built, not load-tested; alerts Phase 16 |
| NFR-SEC-01…02, NFR-PRV-01 | Security and privacy | 21 | SECURITY_ARCHITECTURE; THREAT_MODEL | Security review | Designed |
| NFR-OBS-01 | Traces, metrics, logs with correlation IDs | 03 | DEPLOYMENT_ARCHITECTURE §6; `ShweEain.BuildingBlocks.Hosting` | Correlation-ID and gateway forwarding tests (pass); OTLP export to the local collector verified in the 2026-12-17 smoke test (traces and logs from gateway, Core.Api, Search.Api) | Implemented and tested |
| NFR-DR-01, NFR-AVL-01 | Recovery, availability | 21 | DEPLOYMENT_ARCHITECTURE §5 | Restore drill | Designed |
| NFR-ACC-01 | Accessibility (mobile) | 04 | DESIGN_SYSTEM §1–2 | `design_tokens_test` (contrast pairs), `app_shell_test` (tap-target, label and contrast guidelines in my/en × light/dark; 200 % text) | Mobile foundation implemented and tested (Phase 04); screen-reader and device audits with real screens |
| NFR-I18N-01 | Myanmar rendering without clipping | 04 | DESIGN_SYSTEM §3 | Golden images (my/en, light/dark, 200 %), iOS dialog style test | Implemented (Phase 04); goldens made on Windows only, iOS not built (K-03) |
| Other NFR-* | See NON_FUNCTIONAL_REQUIREMENTS | 21 | — | — | Proposed |
