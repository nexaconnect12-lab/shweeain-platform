# Proposed Repository Structure

Based on master instructions §29, with the changes from ADR-0002 (modular services). Folders are created **only in the phase that gives them content**.

```
shweeain-platform/
├── CLAUDE.md  AGENTS.md  README.md  .gitignore  .editorconfig  .gitattributes
├── .claude/ {agents/, rules/, skills/, settings.json}          # Phase 02
├── apps/
│   ├── mobile/            # Flutter (Phase 04)
│   ├── web/               # Next.js public site (Phase 19)
│   └── admin/             # React admin (Phase 20)
├── src/                   # .NET 10 solution ShweEain.sln
│   ├── Gateway/ShweEain.Gateway                         # YARP (03)
│   ├── BuildingBlocks/    # ShweEain.BuildingBlocks.{Domain,Application,Infrastructure,Messaging,Observability}
│   └── Services/
│       ├── Core/          # Core.Api host + modules (UserProfile, Listing, Location, Media, Moderation, RoomWanted)
│       │   └── Modules/<Context>/{Domain,Application,Infrastructure}
│       ├── Search/        # Search.Api + Search.Indexer + Search.Domain/Application/Infrastructure
│       ├── Messaging/     # Messaging + Notification (SignalR)
│       ├── Workers/       # lifecycle, alerts
│       └── AI/            # AI.Api (Phase 18)
├── infrastructure/
│   ├── docker/            # docker-compose.yml, compose.override, .env.example
│   ├── keycloak/          # realm-export (no secrets)
│   ├── database/          # init scripts, extensions (postgis, pg_trgm)
│   ├── messaging/         # RabbitMQ definitions
│   ├── monitoring/        # OTel collector, Grafana dashboards
│   └── scripts/
├── data/seed/             # synthetic listings generator, transit import (licensed data not committed if licence forbids)
├── docs/                  # as in §32
├── tests/                 # cross-service: architecture tests, contract, e2e, load (k6)
├── scripts/               # dev helpers (PowerShell + bash)
└── .github/workflows/     # ci-dotnet.yml, ci-mobile.yml, ci-web.yml, security-scan.yml
```

Per-service tests live next to the service (`src/Services/Search/tests/...`). The top-level `tests/` folder holds only cross-cutting suites.
Changes from §29: the `Listing, UserProfile, Location, Media, Moderation, RoomWanted` folders become modules of `Core` rather than separate services (ADR-0002). `Notification` is merged with `Messaging`. `Analytics` is deferred. Each can be extracted later without changing its domain code.
