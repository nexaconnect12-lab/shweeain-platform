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
| PostgreSQL 17 + PostGIS 3.6 | 55432 | Database `shweeain`; schemas owned by `shweeain_owner` (no login); logins `shweeain_migrator` (migrations), `shweeain_core`, `shweeain_search` (Search.Indexer) and the read-only `shweeain_search_api` (Search.Api, `../database/init/02-search-api-role.sh`, K-35) (data access to their own schemas only, no DDL); one schema per bounded context; extensions postgis, pg_trgm, btree_gist, pgcrypto (`../database/init/01-init.sh`, runs only when the volume is first created) |
| Redis 7 | 56379 | Password required |
| RabbitMQ 4 | 55672 (AMQP), 55673 (management UI) | Virtual host `shweeain`. `../rabbitmq/setup-users.sh` creates `shweeain_core` and `shweeain_search_indexer` on every start; `RABBITMQ_USER` is the administrator, for the management UI only. When upgrading, it replaces the old retry queues once they are empty |
| Keycloak 26.8 | 58080 | Realm `shweeain` imported from `../keycloak/shweeain-realm.json`: mobile client (PKCE, `shweeain-api` audience), `shweeain-account-admin` service account (Phase 11: deletes users, ends sessions), roles, brute-force protection, Google sign-in present but disabled. Web and admin clients come in Phase 20 |
| Mailpit 1.35 | 58025 (inbox) | Local mail catcher: Keycloak sends e-mail confirmation and password-reset messages here (SMTP `mailpit:1025` on the internal network only). Open the inbox to confirm a new account. Never delivers mail. Realm `smtpServer` uses `SMTP_HOST`, `SMTP_PORT`, `SMTP_FROM` (defaults: Mailpit) |
| OpenTelemetry collector | 54317 (gRPC), 54318 (HTTP) | Prints received telemetry (`docker compose logs otel-collector`) |
| SeaweedFS 4.59 (profile `storage`) | 59000 (S3) | Photos. Replaced MinIO, whose images can no longer be downloaded (K-13). Access key and secret are `MINIO_ROOT_USER` and `MINIO_ROOT_PASSWORD` in `.env`. Only the S3 port is published |

Ports differ from the defaults (5432, 8080, …) so this stack can run next to other projects. Change them in `.env`.

## Run the .NET services against the stack

Passwords are never stored in `appsettings*.json`. The services read them from user-secrets. Copy them from your `.env` with one command (prints key names only, never values):

```powershell
pwsh ./scripts/check-user-secrets.ps1 -Fix   # from the repository root; without -Fix it only compares
```

Setting them by hand also works, but use single quotes (PowerShell expands `$` inside double quotes) and `--project`:
`dotnet user-secrets set 'Postgres:Password' 'value' --project src/Services/Core/ShweEain.Core.Api`.
Keys: Core.Api `Postgres:Password` (= `POSTGRES_CORE_PASSWORD`), `RabbitMq:Password` (= `RABBITMQ_CORE_PASSWORD`; Search.Indexer = `RABBITMQ_SEARCH_INDEXER_PASSWORD`), `KeycloakAdmin:ClientSecret` (= `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET`), `Media:S3:SecretKey` (= `MINIO_ROOT_PASSWORD`, photo storage); Search.Api `Postgres:Password` (= `POSTGRES_SEARCH_API_PASSWORD`, user `shweeain_search_api`), `Redis:Password`; Core tools `Postgres:Password` (= `POSTGRES_MIGRATOR_PASSWORD`); Search.Indexer (own store) `Postgres:Password` (= `POSTGRES_SEARCH_PASSWORD`) and `RabbitMq:Password`. RabbitMQ still uses the broker administrator account locally until per-service users arrive (K-18).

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

## Sign-in and accounts (Phase 11)

Core.Api and Search.Api accept Keycloak access tokens of the `shweeain` realm (`Auth:Authority`, Development: `http://localhost:58080/realms/shweeain`). Account deletion and "sign out everywhere" call the Keycloak admin API as the `shweeain-account-admin` service account; its secret is `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET` in `.env` (Compose refuses to start without it) and `KeycloakAdmin:ClientSecret` in Core.Api's user-secrets. `pwsh ./scripts/check-env.ps1` reports a variable of `.env.example` that is missing from `.env`.

**Existing stacks:** Keycloak imports the realm only on its first start, so a stack created before Phase 11 lacks the audience mapper and the service account. Either re-create the Keycloak container and its database (this **deletes local Keycloak users**) or add the client by hand in the admin console (`http://localhost:58080/admin`): confidential client `shweeain-account-admin`, client authentication on, only "Service accounts roles" enabled, secret = `.env` value, service-account role `realm-management` → `manage-users` (with a client scope mapping for it); plus an audience mapper `shweeain-api` on `shweeain-mobile`. Until then set `KeycloakAdmin:Enabled=false` (deletions then wait and are retried; nothing is lost).

On a server, `../keycloak/limit-account-admin.sh` then replaces `manage-users` with narrower rights (K-54); locally it is optional: `docker compose exec -T keycloak bash /opt/keycloak/data/import/limit-account-admin.sh`.

Import the realm only through Compose: the client secret placeholder has no default (K-57).

**Google sign-in** is present in the realm but disabled: it needs the owner's client at Google. "Sign in with Apple" comes from an add-on (`../keycloak-providers/README.md`) and is not in the realm; `../server/apple-sign-in.sh` creates it (K-49). To try Google locally, set `GOOGLE_CLIENT_ID` and `GOOGLE_CLIENT_SECRET` in `.env` before the first import and enable the provider in the admin console. The flows after Google are tested with a second realm in its place (`KeycloakTests`). On the server: `../server/README.md`.

### Myanmar sign-in pages (Phase 21)

The theme `../keycloak-themes/shweeain` holds the Myanmar texts of the sign-in pages and account e-mails; Compose mounts it read-only. English texts are Keycloak's own. New stacks use it through the realm file. An existing stack needs this once (accounts are kept):

1. `docker compose up -d keycloak` (re-creates the container with the theme folder; the data is in PostgreSQL).
2. Admin console, realm `shweeain` > Realm settings > Themes: login theme `shweeain`, email theme `shweeain`, Save.
3. Realm settings > Localization: internationalization on, supported locales English and Myanmar (Burmese), default English, Save.

After changing a text, restart the container (`docker compose restart keycloak`): Keycloak caches themes. `KeycloakTests` fails when a Keycloak update renames a text or changes its placeholders.

`node scripts/myanmar-review.mjs <folder>` makes the review file. `<folder>` holds Keycloak's English texts as `login.properties` and `email.properties`: copy `/opt/keycloak/lib/lib/main/org.keycloak.keycloak-themes-<version>.jar` out of the container (it is a ZIP file) and take `theme/base/login/messages/messages_en.properties` and `theme/base/email/messages/messages_en.properties`.

## Search operations (Phase 09)

Operator commands for the event pipeline and the search read model (`docs/architecture/DOMAIN_EVENTS.md` §5, §7). Core tools run as the migrator role, like `migrate`.

| Task | Command |
|---|---|
| Compare listings with the search index (read only; exit code 4 if the index is ahead of a listing: a forged or replayed event) | `dotnet run --project src/Services/Core/ShweEain.Core.Tools -- reconcile-search` |
| Repair through events: republish listings the index is behind on, rewind and republish ones in a different state, hide orphan index rows | `dotnet run --project src/Services/Core/ShweEain.Core.Tools -- reconcile-search --fix` |
| Rewrite the whole read model in place (search keeps serving meanwhile); repeat the target the command prints | `dotnet run --project src/Services/Core/ShweEain.Core.Tools -- rebuild-search-index --confirm shweeain@localhost` |
| Retry outbox rows the broker kept refusing (parked; gauge `shweeain.outbox.parked`) after fixing the cause; also once after upgrading to Phase 09 | `dotnet run --project src/Services/Core/ShweEain.Core.Tools -- outbox-unpark listing` (or `location`, `profile`) |
| Refill the block lists of a new or restored search database (Phase 11) | `dotnet run --project src/Services/Core/ShweEain.Core.Tools -- publish-profile-blocks` |
| Move dead-lettered messages back to their queue after fixing the cause (gauge `shweeain.search.indexer.dlq`) | `dotnet run --project src/Services/Search/ShweEain.Search.Indexer -- redrive search.indexer 1000` (also `search.indexer.visibility`, `search.indexer.location`, `search.indexer.profile`) |

These commands print their target database and log an audit line before changing anything. Changing `SearchIndexer:StationDistanceMeters`: at its next start the indexer adjusts the listing–station distances in the background while it keeps consuming (short batches; shrinking records the new radius first and deletes the rows beyond it, growing adds the missing rows station by station and then records it) in `search.index_setting`. Run one radius per deployment. Raise the indexer's radius **before** raising Search.Api `Search:Location:MaxStationDistanceMeters`: Search.Api readiness fails while it allows more than the recorded radius (K-41).

## Search benchmark (Phase 09)

`pwsh ./scripts/bench/run-search-bench.ps1` runs the search load test (`docs/search/SEARCH_PERFORMANCE_PLAN.md` §4) against its **own** PostGIS container (`shweeain-bench-postgres`, 127.0.0.1:55442, random passwords that exist only for the run), never against this stack. It needs the `postgis/postgis:17-3.5` and `grafana/k6` images locally, both pinned by digest (it downloads nothing), seeds 100k synthetic listings, starts Search.Api (Release, 127.0.0.1:5199) and runs k6 in Docker. It stops if a benchmark container already exists unless you pass `-ReplaceContainer`, which **removes that container and its benchmark data** (never anything else). Options: `-Listings 10000 -Duration 2m -Warmup 30s` for a reduced run, `-UncachedRun` to also measure with the caches off, `-RemoveContainer` to delete the benchmark container afterwards. The environment variables it sets are restored when it ends. Reports: `docs/testing/PERFORMANCE_REPORTS/`.

## Reset

`docker compose down` stops the stack and keeps data. The init script and the Keycloak realm import run only on first start, so changes to them reach an existing stack only after a reset. Removing the volumes (`docker compose down -v`) **deletes all local data** and re-runs the init script on the next start.

### Service versions of December 2026 on an existing stack (K-176)

Keycloak 26.7 to 26.8.4 changes its database, and RabbitMQ 4.3 to 4.4 its data: neither goes back to the old version
without a backup. Until step 3 is done, Core.Api cannot suspend, sign out or delete accounts (Keycloak answers 401).

1. Stop the .NET services. Back up the databases (`pg_dumpall`) and the RabbitMQ volume outside the repository.
2. `docker compose up -d`, then `docker compose ps` until all services are healthy.
3. In the Keycloak admin console, realm `shweeain`: Clients > `shweeain-account-admin` > Client scopes > Add client
   scope > `kc-admin-api` > Add as **Default**. Keycloak 26.8 creates this scope and requires it for its Admin API;
   new stacks get it from the realm file.
4. Start the services and check a moderator sign-in with a one-time code.

### PostgreSQL 17.11 and PostGIS 3.6 on an existing volume (K-176)

The new image sorts text differently (Debian 11 to 13), so an existing database needs one script. Until it has run, text
lookups can miss rows and no new database can be created. Going back to the old image needs the backup.

1. Stop the .NET services and Keycloak (`docker compose stop keycloak`). Back up the databases (`scripts/backup/backup.sh`).
2. `docker compose up -d postgres`, and wait until it is healthy.
3. From the repository root in Git Bash: `docker exec -i shweeain-postgres-1 sh -c 'psql -U "$POSTGRES_USER" -d postgres' < infrastructure/database/upgrades/postgis-17-3.6.sql`.
   The last table must show `t` for every database. Collation warnings before that are expected.
4. `docker compose up -d`, then start the .NET services.

### PostgreSQL 17.12 and PostGIS 3.7 on an existing volume (K-176)

From 17-3.6; the text order stays the same, so this is quick. From 17-3.5 take the steps above with its script instead.

1. Stop the .NET services and Keycloak (`docker compose stop keycloak`): they hold connections to the database. Back up the databases (`scripts/backup/backup.sh`); going back needs the backup.
2. `docker compose up -d postgres`, and wait until it is healthy.
3. From the repository root in Git Bash: `docker exec -i shweeain-postgres-1 sh -c 'psql -U "$POSTGRES_USER" -d postgres' < infrastructure/database/upgrades/postgis-17-3.7.sql`.
   It must show `3.7.0` and `t` for every database.
4. `docker compose up -d`, then start the .NET services.

### Search.Api database role on an existing volume (Phase 21, K-35)

Search.Api now connects as `shweeain_search_api`, which can only read the search read model (and write saved rooms and searches). The init scripts run only when the PostgreSQL volume is first created, so an existing local volume needs the role once:

1. Add `POSTGRES_SEARCH_API_PASSWORD` to `.env` (a new random value; see `.env.example`).
2. `docker compose up -d postgres` (re-creates the container with the new variable; the data volume is kept).
3. `docker compose exec postgres bash /docker-entrypoint-initdb.d/02-search-api-role.sh` (idempotent: creates the role or resets its password, and applies the grants).
4. Run the migrations (`Core.Tools migrate`; adds `PublicPointGrid` and `SearchApiRole`), then `pwsh ./scripts/check-user-secrets.ps1 -Fix` so Search.Api's `Postgres:Password` matches.

### AI help with room ads (Phase 18, ADR-0027)

An existing database needs the schema once; new volumes get it by themselves. Then run the migrations.

1. `docker compose exec postgres bash /docker-entrypoint-initdb.d/03-ai-schema.sh` (idempotent).
2. `Core.Tools migrate`.

AI help is off until Core.Api has a key. To try it without a key, a call or a cost, start Core.Api with the environment variable `Ai__Provider=Sample`. To store a key without leaving it in the shell history (PowerShell 7, in `src/Services/Core/ShweEain.Core.Api`):

```powershell
@{ 'Ai:ApiKey' = (Read-Host 'Key' -MaskInput) } | ConvertTo-Json | dotnet user-secrets set
```

### Key for blocked addresses (Phase 21, ADR-0019)

Outside Development, Core.Api also needs `Export:SearchApiBaseUrl`, the https address of Search.Api for the data export (`Export:RequireHttps=false` only on a private network).

Core.Api refuses to start outside Development and Testing without `BlockedIdentity:Key`: Base64 of at least 32 random bytes, from the environment or a secret store. Locally it is optional; without it, people who delete a suspended account are not recognised. To try it locally:

```powershell
dotnet user-secrets set 'BlockedIdentity:Key' ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))) --project src/Services/Core/ShweEain.Core.Api
```

Keep the key: changing it makes the stored codes useless (K-164).

## New name in an existing Keycloak (ADR-0030)

The realm file is read only once. In the administration console, realm `shweeain`:

1. *Clients* → the mobile app client → *Valid redirect URIs*: add `com.toheain.app:/oauthredirect`; *Valid post logout redirect URIs*: add `com.toheain.app:/logout`. Save.
2. *Realm settings* → *General* → *Display name*: `TohEain`; → *Email* → *From display name*: `TohEain`. Save both.
