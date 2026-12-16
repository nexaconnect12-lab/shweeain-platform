# Known Issues

| ID | Issue | Severity | Status |
|---|---|---|---|
| K-01 | Checked 2026-12-16: Git, .NET 10, Docker (running) and Node 24 are present. **Flutter/Dart missing.** Android Studio is installed, but `ANDROID_HOME` is unset and `java` is not on PATH. gh, pnpm and psql are missing (optional). The assistant installed nothing | Medium (blocks mobile work) | Open. Owner to install Flutter stable and set `ANDROID_HOME` |
| K-02 | Git initialised on `feature/shweeain-foundation`, but no commits, no `main` and no remote | Low | Open (D-04: first commit and remote need owner authorisation) |
| K-07 | Python is not installed on the Windows host (only the Microsoft Store alias exists) | Low | Open. Not needed by the current stack |
| K-03 | iOS builds and signing need macOS and Xcode | Medium (Phase 22) | Open (D-18) |
| K-04 | Competitor features behind sign-in, and ShweRooms advanced search, not verified | Low | Open (matrix §E) |
| K-05 | HDB occupancy cap per flat type and URA minimum stay not yet confirmed from primary text | Medium | Open (C-02, C-03) |
| K-06 | Apple HIG not re-read in this session | Low | Open |
