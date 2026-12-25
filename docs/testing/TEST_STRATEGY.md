# Test Strategy — Outline (Phase 00)

| Level | Tooling (proposed) | Scope |
|---|---|---|
| Unit / domain invariants | xUnit, FluentAssertions | Aggregates, value objects, occupancy and pricing rules |
| Architecture | NetArchTest | Module boundaries (no cross-schema access) |
| Integration / DB / PostGIS | Testcontainers (postgis/postgis) | Repositories, migrations, geospatial queries |
| Search correctness | xUnit + fixed synthetic dataset | The 25 mandatory scenarios (§34) |
| API contract | OpenAPI diff + contract tests | Versioned endpoints |
| Event sync | Testcontainers RabbitMQ | Outbox, idempotency, DLQ, reconciliation |
| Whole journeys | `JourneyTests`: real gateway, services, broker and database | What ACCEPTANCE_TESTS promises, across services |
| Coverage | coverlet, `scripts/coverage.mjs` | At least 80 % of the lines in Domain and Search projects |
| Performance | k6 | NFR-PERF-* against 100k and 1M datasets |
| Mobile | flutter_test, golden tests (my/en, light/dark); integration_test not built (K-185) | Widgets, Myanmar rendering |
| Web E2E | Playwright | Website and admin flows |
| Accessibility | axe (web), Flutter semantics checks; every app screen is listed in `test/accessibility/screens.dart` | WCAG 2.2 AA |
| Recovery | `scripts/backup/drill.sh` (Docker, gpg) | A backup restores to the same tables, owners, permissions, row counts and photos (NFR-DR-01) |
| Security | Dependency, container and secret scanning, ZAP baseline | CI gates |

Test data is synthetic only. Detailed plans are written in Phase 01 and per phase.
