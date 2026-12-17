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

Passwords are never stored in `appsettings*.json`. The services read them from user-secrets. Copy them from your `.env` with one command (prints key names only, never values):

```powershell
pwsh ./scripts/check-user-secrets.ps1 -Fix   # from the repository root; without -Fix it only compares
```

Setting them by hand also works, but use single quotes (PowerShell expands `$` inside double quotes) and `--project`:
`dotnet user-secrets set 'Postgres:Password' 'value' --project src/Services/Core/ShweEain.Core.Api`.
Keys: Core.Api `Postgres:Password` (= `POSTGRES_CORE_PASSWORD`), `RabbitMq:Password`; Search.Api `Postgres:Password` (= `POSTGRES_SEARCH_PASSWORD`), `Redis:Password`; Core tools `Postgres:Password` (= `POSTGRES_MIGRATOR_PASSWORD`); Search.Indexer (own store) `Postgres:Password` (= `POSTGRES_SEARCH_PASSWORD`) and `RabbitMq:Password`. RabbitMQ still uses the broker administrator account locally until per-service users arrive (K-18).

If `/health/ready` reports authentication failures although the secrets match `.env`, the containers were created with older `.env` values: database users keep the passwords from the first start.

Before the first run, create the schema and load the synthetic master data (`data/seed/location/README.md`):

```powershell
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- migrate
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- import-location data/seed/location/synthetic-location-v2.json
```

`migrate` also creates the `search` schema (Phase 07). To feed the search read model, run Core.Api (its outbox relays publish listing and location events to RabbitMQ) and the indexer. Location master data reaches Search through the location events of each import (Phase 08); an import only publishes the records it added or changed. A database whose location data was imported before Phase 08, and any new or reset `search` schema, needs events for every record once:

```powershell
dotnet run --project src/Services/Core/ShweEain.Core.Tools -- publish-location
```

Then start the indexer:

```powershell
dotnet run --project src/Services/Search/ShweEain.Search.Indexer
```

Then run the gateway (port 5110; 5100 is often taken by other local projects), Core.Api (5101) and Search.Api (5102) with `dotnet run` and check `http://localhost:5101/health/ready` and `http://localhost:5102/health/ready`. To send telemetry, set `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:54317`.

## Reset

`docker compose down` stops the stack and keeps data. The init script and the Keycloak realm import run only on first start, so changes to them reach an existing stack only after a reset. Removing the volumes (`docker compose down -v`) **deletes all local data** and re-runs the init script on the next start.
