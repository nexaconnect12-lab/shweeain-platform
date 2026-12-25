# System Architecture — Proposal (Phase 00)

Status: **Accepted (Phase 00 approval, 2026-12-16).** Detailed design: `BOUNDED_CONTEXTS.md`, `DOMAIN_MODEL.md`, `DOMAIN_EVENTS.md`, `DEPLOYMENT_ARCHITECTURE.md`, `../database/DATABASE_DESIGN.md`, `../api/API_DESIGN.md`, `../security/`.

## 1. Style

A **modular, incremental service architecture**: Domain-Driven Design with Clean Architecture inside each service. We start with a few deployable units that each host clearly separated bounded-context modules, and extract a module into its own service only when scaling, ownership or release cadence justifies it (ADR-0002).

## 2. Context diagram

```mermaid
flowchart TB
  subgraph Clients
    MOB[Flutter app iOS/Android]
    WEB[Next.js public website]
    ADM[React admin portal]
  end
  MOB & WEB & ADM --> GW[YARP API Gateway<br/>auth, rate limit, routing, correlation IDs]
  GW --> KC[(Keycloak realm: shweeain)]
  GW --> CORE[Core API host<br/>UserProfile · Listing · Location · Media · Moderation · RoomWanted/Roommate]
  GW --> SRCH[Search API<br/>read model]
  GW --> MSG[Messaging + Notification<br/>SignalR hub]
  CORE --> AI[AI module in Core.Api]
  CORE -- outbox --> MQ[(RabbitMQ)]
  MQ --> IDX[Search Indexer worker]
  MQ --> NTFW[Notification + Alert worker]
  MQ --> JOBS[Lifecycle worker<br/>expiry, reminders]
  IDX --> SDB[(PostgreSQL+PostGIS<br/>search schema)]
  SRCH --> SDB
  SRCH --> RED[(Redis)]
  CORE --> CDB[(PostgreSQL<br/>schema per context)]
  CORE --> S3[(S3-compatible object storage)]
  NTFW --> PUSH[FCM / APNs / Email]
  AI --> LLM[[AI provider via abstraction]]
```

## 3. Initial deployable units (proposed)

| Unit | Bounded contexts hosted | Why separate |
|---|---|---|
| `Gateway` | — | Single entry point, auth, rate limiting |
| `Core.Api` | User Profile, Property & Room, Listing Management, Location & Transportation, Media, Moderation & Trust, Room Wanted, Roommate, Administration | Transactional write side. Modules keep separate schemas and do not query each other's tables |
| `Search.Api` + `Search.Indexer` | Search & Discovery | Highest priority. Different read and scale profile. Its own optimised read model |
| `Messaging.Api` | Messaging, Notification | Real-time (SignalR) connection profile |
| `Workers` | Lifecycle jobs, alert matching | Background throughput |
| `AI.Api` | AI Assistant | Not built: a module in Core.Api (ADR-0027). Can be split off when load asks for it |
| Analytics | Events into the analytics schema first. A separate service later | Deferred |
| Monetization | Feature flags only | Future |

Each module has its own PostgreSQL schema (`listing`, `location`, `profile`, `media`, `moderation`, `search`, `messaging`, `notification`, …), and cross-module data flows only through APIs or integration events. Physical databases can be split later without code changes to domain logic.

## 4. Key cross-cutting decisions

- **Listing Management** is the source of truth. **Search** is an eventually consistent projection fed by a transactional outbox, idempotent consumers, retries, a dead-letter queue, versioned events and reconciliation and rebuild jobs.
- **Availability safety:** status changes that hide a listing (rented, paused, removed, suspended) are applied to the search index with priority. The search API also re-checks a `visibility_version` / status hint stored in Redis to keep the stale-visibility window under 5 s (ADR-0005).
- **Configuration and master data** (countries, currencies, transit, amenities, regulatory rules, lifecycle parameters) live in the database and are managed from the admin portal.
- **Identity:** Keycloak owns credentials. Business databases store only the subject ID (`sub`) and profile data.
- **Observability:** OpenTelemetry traces, metrics and logs with a correlation ID from gateway to worker.

## 5. Environments

`local` (Docker Compose) → `dev` → `staging` → `prod`. Configuration comes from environment variables and secret stores. No domains or credentials are hardcoded. Production hosting is undecided (D-17).
