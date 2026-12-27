# Deployment Architecture

Status: **Approved by owner 2026-12-16 (Phase 01).** Nothing here creates infrastructure or incurs cost; production hosting needs owner approval (D-16, D-17, CLAUDE.md §4).

## 1. Environments

| Env | Purpose | Hosting | Data |
|---|---|---|---|
| `local` | Development | Docker Compose on the developer machine (Docker 29.6 + WSL2 verified 2026-12-16) | Synthetic seed |
| `ci` | Automated tests | GitHub Actions runners, Testcontainers | Synthetic, per run |
| `staging` | Release candidate, mobile beta backend | Same shape as prod, smaller | Synthetic + test accounts |
| `prod` | Live | Singapore region (D-16) | Real |

Configuration per environment through environment variables and the secret store. Domains, bundle IDs, OIDC URLs and lifecycle values are configuration, never code.

## 2. Local (Phase 03)

`infrastructure/docker/docker-compose.yml`:

| Container | Image (pinned version in Phase 03) | Ports (host) |
|---|---|---|
| postgres | `postgis/postgis` (current supported PostgreSQL major) | 5432 |
| redis | `redis` | 6379 |
| rabbitmq | `rabbitmq:management` | 5672, 15672 |
| keycloak | `quay.io/keycloak/keycloak` + realm import (no secrets) | 8080 |
| storage | `chrislusf/seaweedfs` (S3-compatible; local and tests only) | 8333 |
| otel-collector, grafana-lgtm | Observability stack | 4317, 3000 |
| mailpit | Local email capture | 8025 |

.NET services run from the IDE or `dotnet run` against these, or as containers with a compose profile `apps`.

## 3. Production — initial footprint (proposal, cost-aware)

Option A (recommended start, lowest cost): **one or two Linux VMs in Singapore** running containers with Docker Compose, plus **managed PostgreSQL** (backups, PITR) and **managed object storage + CDN**. Keycloak and RabbitMQ as containers with volumes and nightly backups.

Option B (when load or availability requires): container platform (managed container apps or Kubernetes), managed Redis, managed message broker. Kubernetes stays out of scope until measurements justify it (agreement §10).

```mermaid
flowchart LR
  U[Users] --> CDN[CDN + WAF]
  CDN --> LB[TLS load balancer]
  LB --> GW[Gateway]
  GW --> CORE[Core.Api] & SRCH[Search.Api] & MSG[Messaging.Api]
  GW --> KC[Keycloak]
  CORE --> PG[(Managed PostgreSQL)]
  SRCH --> PG
  CORE --> MQ[(RabbitMQ)] --> IDX[Search.Indexer] & WRK[Workers]
  SRCH --> RD[(Redis)]
  CORE --> S3[(Object storage)] --> CDN
  WRK --> PUSH[FCM / APNs / Email]
```

**Beta server (ADR-0028, proposed):** one VM with everything on it, `infrastructure/server`. Not the shape for production.

## 4. Build and release

- One container image per deployable unit; images built and scanned in CI, tagged by commit SHA, promoted (not rebuilt) from staging to prod.
- Database migrations run as a separate, explicit release step, reviewed before apply; backward-compatible (expand → migrate → contract) so the old version keeps running during deploy.
- Mobile: Android builds on GitHub runners; iOS needs macOS runners or a Mac (D-18, K-03).
- Production deploys require manual approval in the GitHub environment.

## 5. Availability and recovery

- Target 99.9 % subject to budget (D-17). Single-VM option A realistically supports ~99.5 %; reaching 99.9 % needs at least two app hosts and a managed DB with failover — cost to be presented before Phase 23.
- RPO ≤ 24 h, RTO ≤ 4 h (NFR-DR-01, decided 2026-12-24). Backup, restore and drills: `docs/operations/DISASTER_RECOVERY.md` (ADR-0021). The search read model comes back with the database and can also be rebuilt.
- Health checks (`/health/live`, `/health/ready`) on every service; readiness includes DB and broker.

## 6. Observability

OpenTelemetry SDK in every service → collector → metrics, traces and logs backend (Grafana stack locally; managed or self-hosted in prod, decided with hosting). Key dashboards: search latency, index lag, visibility lag, alert latency, error rates, queue depth, DLQ size.
