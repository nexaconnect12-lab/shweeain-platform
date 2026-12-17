# Known Issues

| ID | Issue | Severity | Status |
|---|---|---|---|
| K-01 | Checked 2026-12-16: Git, .NET 10, Docker (running) and Node 24 are present. **Flutter/Dart missing.** Android Studio is installed, but `ANDROID_HOME` is unset and `java` is not on PATH. gh, pnpm and psql are missing (optional). The assistant installed nothing | Medium (blocks mobile work) | Open. Owner to install Flutter stable and set `ANDROID_HOME` |
| K-02 | All work is committed on `feature/shweeain-foundation`. There is no `main` branch and no GitHub remote yet | Low | Open (D-04: creating `main` and the GitHub repository need owner authorisation) |
| K-07 | Python is not installed on the Windows host (only the Microsoft Store alias exists) | Low | Open. Not needed by the current stack |
| K-03 | iOS builds and signing need macOS and Xcode | Medium (Phase 22) | Open (D-18) |
| K-04 | Competitor features behind sign-in, and ShweRooms advanced search, not verified | Low | Open (matrix §E) |
| K-05 | HDB occupancy cap per flat type and URA minimum stay not yet confirmed from primary text | Medium | Open (C-02, C-03) |
| K-06 | Apple HIG not re-read in this session | Low | Open |
| K-08 | CI workflows (`repo-checks`, `ci-dotnet`, `codeql`) have **never run**: there is no GitHub remote. Their YAML was not validated by a tool (no YAML linter on the host). Each runs the same commands that pass locally (check script; `dotnet build -p:CI=true` with 0 warnings; 35 tests) | Medium | Open. Verify on the first push (needs D-04) |
| K-09 | Gitleaks in CI needs a free `GITLEAKS_LICENSE` secret if the repository is owned by a GitHub organisation (not for a personal account). Gitleaks was not run locally (it would need a download) | Low | Open. Owner to add the secret if the repo is under an organisation |
| K-10 | CodeQL code scanning: workflow added in Phase 03 (`.github/workflows/codeql.yml`), not yet run (K-08) | Low | Resolved in code, unverified |
| K-11 | `scripts/check-repo.ps1` needs PowerShell 7 (`pwsh`); not tested with Windows PowerShell 5.1 | Low | Open |
| K-12 | Docker Compose stack smoke test | High | **Resolved 2026-12-17**: stack started from the owner's `.env`; all containers healthy; Core.Api and Search.Api `/health/ready` = 200 against it; gateway forwarding and OTLP export confirmed |
| K-13 | MinIO stopped publishing maintained community container images in 2025; the compose file pins an existing local image behind an opt-in profile | Medium (Phase 13) | Open (decision D-21) |
| K-14 | Service container images (Dockerfiles, compose profile `apps`) are not created yet; services run with `dotnet run` against the stack | Low | Open (before staging, Phase 21/23) |
| K-15 | Readiness checks open a new connection per probe (Postgres, RabbitMQ, Redis). Acceptable now; switch to the shared pooled clients when modules add them (Phase 06+) | Low | Open |
| K-16 | Keycloak realm: only the `en` locale (Myanmar login screens need a theme or message bundle); per-user lockout lets anyone who knows an email lock it for up to 15 minutes; password policy has no breached-password check | Medium (Phase 11) | Open |
| K-17 | Another local project (Merchora) uses ports 5432, 8080 (containers) and 5100 (its API) on this machine. ShweEain uses 55432/58080 etc. for the stack and 5110 for the gateway | Info | Mitigated (stack ports configurable in `.env`; gateway port in `launchSettings.json`) |
| K-18 | RabbitMQ: services use the broker administrator account locally. THREAT_MODEL T-11 needs per-service users with publish rights only on their own exchange | Medium | Open. Before the first publisher (Phase 06) |
| K-19 | Supply chain: GitHub Actions use version tags, not commit SHAs (SHAs to be read from GitHub once the repository exists, D-04); no NuGet lock files or `packageSourceMapping`; no container image scan (Trivy) | Medium | Open. With the first push (D-04) and before staging |
| K-20 | Health and logging hardening: `/health/*` served on the public service port without caching; no test yet that passwords never reach logs; no test that Production returns Problem Details without exception details | Low | Open. Phase 06 (tests), deployment phase (internal health port) |
| K-21 | Gateway routes exist for Core module prefixes but not `/alerts` or `/messaging`; which host serves alerts (BOUNDED_CONTEXTS says Workers) is an open design point | Low | Open. Add routes with each host |
| K-22 | `.claude/settings.json` denies only `.env`: not `.env.*`, the user-secrets store, or shell reads (`cat`, `Get-Content`); PowerShell ask rules lack `git merge`, `git clean` and `docker compose down --volumes` | Low | Open. **Owner to decide**: permission settings are changed only by the owner |
| K-23 | SECURITY_ARCHITECTURE §2 mentions a Phase 03 test helper for per-endpoint ownership (BOLA) tests. Not built: there are no endpoints with owners yet | Low | Open. Moved to Phase 06 with the first owned resource |
