# Local infrastructure

Docker Compose stack for development (Phase 03, `docs/architecture/DEPLOYMENT_ARCHITECTURE.md` §2). Local only; nothing here is for production.

## Start

```powershell
cd infrastructure/docker
Copy-Item .env.example .env      # then replace every CHANGE_ME in .env with a different random value
pwsh ../../scripts/check-env.ps1  # refuses placeholders, short or reused passwords (prints names only)
docker compose up -d
docker compose ps                # wait until postgres, redis, rabbitmq, keycloak are "healthy"
```

Optional object storage (needed from Phase 13): `docker compose --profile storage up -d`.

## Services and ports (host side, all bound to 127.0.0.1)

| Service | Port (default) | Notes |
|---|---|---|
| PostgreSQL 17 + PostGIS 3.5 | 55432 | Database `shweeain`; schemas owned by `shweeain_owner` (no login); logins `shweeain_migrator` (migrations), `shweeain_core` and `shweeain_search` (data access to their own schemas only, no DDL); one schema per bounded context; extensions postgis, pg_trgm, btree_gist, pgcrypto (`../database/init/01-init.sh`, runs only when the volume is first created) |
| Redis 7 | 56379 | Password required |
| RabbitMQ 4 | 55672 (AMQP), 55673 (management UI) | Virtual host `shweeain` |
| Keycloak 26.7 | 58080 | Realm `shweeain` imported from `../keycloak/shweeain-realm.json` (mobile client with PKCE, roles, brute-force protection). Web and admin clients are added in Phases 11 and 20 |
| OpenTelemetry collector | 54317 (gRPC), 54318 (HTTP) | Prints received telemetry (`docker compose logs otel-collector`) |
| MinIO (profile `storage`) | 59000, 59001 | See open decision D-21 |

Ports differ from the defaults (5432, 8080, …) so this stack can run next to other projects. Change them in `.env`.

## Run the .NET services against the stack

Passwords are never stored in `appsettings*.json`. Set them once with user-secrets (values from your `.env`). RabbitMQ still uses the broker administrator account locally until per-service users arrive (K-18):

```powershell
cd src/Services/Core/ShweEain.Core.Api
dotnet user-secrets set "Postgres:Password" "<POSTGRES_CORE_PASSWORD>"
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>"
cd ../../Search/ShweEain.Search.Api
dotnet user-secrets set "Postgres:Password" "<POSTGRES_SEARCH_PASSWORD>"
dotnet user-secrets set "Redis:Password" "<REDIS_PASSWORD>"
```

Then run the gateway (port 5100), Core.Api (5101) and Search.Api (5102) with `dotnet run` and check `http://localhost:5101/health/ready` and `http://localhost:5102/health/ready`. To send telemetry, set `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:54317`.

## Reset

`docker compose down` stops the stack and keeps data. The init script and the Keycloak realm import run only on first start, so changes to them reach an existing stack only after a reset. Removing the volumes (`docker compose down -v`) **deletes all local data** and re-runs the init script on the next start.
