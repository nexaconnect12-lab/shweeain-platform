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
| K-08 | CI workflow `.github/workflows/repo-checks.yml` has **never run**: there is no GitHub remote. Its YAML was not validated by a tool (no YAML linter on the host). The repository-check job runs the same script that passes locally | Medium | Open. Verify on the first push (needs D-04) |
| K-09 | Gitleaks in CI needs a free `GITLEAKS_LICENSE` secret if the repository is owned by a GitHub organisation (not for a personal account). Gitleaks was not run locally (it would need a download) | Low | Open. Owner to add the secret if the repo is under an organisation |
| K-10 | CodeQL code scanning is deferred: there is no source code for it to analyse yet. Add it in Phase 03 with the .NET solution | Low | Open (Phase 03) |
| K-11 | `scripts/check-repo.ps1` needs PowerShell 7 (`pwsh`); not tested with Windows PowerShell 5.1 | Low | Open |
