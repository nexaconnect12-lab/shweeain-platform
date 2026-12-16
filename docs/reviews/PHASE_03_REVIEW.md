# Phase 03 review: infrastructure foundation

Date: 2026-12-16. Reviewers: the project Code Reviewer and Security Reviewer agents (read-only), run on the uncommitted Phase 03 changes. Neither started containers or pulled images; findings about first start are reasoned from the official images' behaviour.

Result: no critical or high findings. Everything below was fixed in Phase 03, except items marked **Deferred**, which are tracked in `KNOWN_ISSUES.md`.

## Code review

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| CR-M1 | Medium | Postgres healthcheck used the Unix socket, so it reported ready while the init script was still running. Keycloak could then start before its database existed | Fixed: `pg_isready -h 127.0.0.1` (TCP) plus `start_period` |
| CR-M2 | Medium | CI TRX file name was shared, so each test project overwrote the previous one's results | Fixed: `LogFilePrefix` |
| CR-L1 | Low | `01-init.sh` would be committed without its executable bit; the entrypoint would then source it instead of running it | Fixed: committed with mode 755 |
| CR-L2 | Low | Mounting the init directory hides the PostGIS image's own init script (`template_postgis`, topology, tiger) | Fixed: documented in the compose file |
| CR-L3 | Low | Gateway destinations (`localhost`) were in the base `appsettings.json` and would apply in every environment | Fixed: moved to `appsettings.Development.json`; base file has no destinations |
| CR-L4 | Low | Gateway lists routes for future Core modules but not for `/alerts` or `/messaging` | **Deferred**: routes are added with each host (alerts host is an open design point, K-21) |
| CR-L5 | Low | New self-registered users would not receive the `user` role | Fixed: explicit `defaultRole` with `user` |
| CR-L6 | Low | `CHANGE_ME` placeholders pass compose checks; MinIO password defaulted to empty | Fixed: `scripts/check-env.ps1` (placeholders, short or reused passwords); MinIO uses `:?` |
| CR-L7 | Low | Narrow exception filters in health checks added complexity and could hide programming errors | Fixed: filters removed; the health check service already reports any exception as failure |

## Security review

| ID | Severity | Finding | Resolution |
|---|---|---|---|
| SR-M1 | Medium | One schema-owning database role for all services and migrations; append-only audit log impossible | Fixed: `shweeain_owner` (no login) owns everything; `shweeain_migrator`; per-service `shweeain_core` and `shweeain_search` with data access only on their own schemas through default privileges; `CONNECT` revoked from PUBLIC on both databases |
| SR-M2 | Medium | RabbitMQ application credential is the broker administrator | **Deferred** to before the first publisher (Phase 06): per-service users with narrow permissions (K-18) |
| SR-M3 | Medium | Actions referenced by mutable tags; checkout persisted the token | Partly fixed: `persist-credentials: false` everywhere. SHA pinning **deferred** until the repository exists and the SHAs can be read from GitHub (K-19) |
| SR-M4 | Medium | Mobile client got full role scope (admin roles in mobile tokens) and offline tokens without an absolute limit | Fixed: `fullScopeAllowed: false` with a scope mapping for `user` only; `offline_access` no longer a default role; SSO and offline session maximums set. Audience validation in the APIs is Phase 11 |
| SR-M5 | Medium | No NuGet lock files or source mapping, no image scanning, floating image tags | Partly fixed: Redis and RabbitMQ pinned to exact versions; Dependabot tracks the compose file. PostGIS digest after the first pull (K-12). Lock files, source mapping and Trivy **deferred** (K-19) |
| SR-L1 | Low | Readiness probes open new connections and are unauthenticated | **Deferred** (K-15, K-20): health on an internal port or cached results before deployment |
| SR-L2 | Low | Correlation-ID regex used `$`, which also matches before a trailing newline | Fixed: `\A…\z` |
| SR-L3 | Low | No test proving passwords never reach logs | **Deferred** to Phase 06 with the logging redaction tests (K-20) |
| SR-L4 | Low | Init script passed passwords on the psql command line | Fixed: psql `\getenv` inside the script. Container environment and Redis `--requirepass` remain visible to `docker inspect` (local only) |
| SR-L5 | Low | `CONNECT` granted to PUBLIC on both databases | Fixed (see SR-M1) |
| SR-L6 | Low | MinIO password default empty; pinned release may lack later fixes | Fixed `:?`; version tracked under D-21 (K-13) |
| SR-L7 | Low | Placeholders accepted | Fixed (see CR-L6) |
| SR-L8 | Low | Developer exception page in Development | Accepted locally; a Production-mode Problem Details test is added with the first endpoints (K-20) |
| SR-L9 | Low | Per-user lockout lets anyone lock a known email for up to 15 minutes; password policy lacks breached-password check | **Deferred** to Phase 11 (K-16) |
| SR-L10 | Low | `.claude/settings.json` denies only `.env`, not `.env.*`, user-secrets or shell reads; some PowerShell ask rules missing | **Owner decision**: permission settings are changed only by the owner (K-22) |
| SR-L11 | Low | `.gitignore` lacked key and certificate patterns | Fixed |

Later-phase notes from the security review (gateway authentication, rate limits and identity-header stripping; `/moderation` behind authorisation; TLS to data stores; OTel redaction; BOLA test helper) are carried in `THREAT_MODEL.md` controls for Phases 06, 11, 20 and 21.
