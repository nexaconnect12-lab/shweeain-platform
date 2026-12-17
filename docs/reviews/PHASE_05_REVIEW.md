# Phase 05 Review — Country, Location and MRT Master Data

Date: 2026-12-17 · Reviewers: Code Reviewer and Security Reviewer agents (read-only) · Scope: the uncommitted Phase 05
changes (Location module, Core.Api endpoints, Core.Tools, dataset, tests).

Before fixes: build 0 warnings, 136/136 tests. After fixes: build 0 warnings (`-p:CI=true`), **156/156 tests**
(79 Location unit, 39 integration against PostGIS, 9 architecture, 29 others), repository checks pass.

No critical findings. One high, six medium (one reported by both reviewers) and twelve low findings.

## Fixed in Phase 05

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Code | High | Fields missing from a dataset file became `0`, `false` or `0001-01-01` (a station without coordinates would sit at 0,0, open since year 1) | JSON parsing now requires every non-optional field and refuses null where the type does not allow it; optional fields come last with a null default | `Missing_required_fields_are_rejected_not_defaulted`, `Optional_fields_may_be_omitted` |
| 2 | Code + Security (L7) | Medium | Existing postal rows were looked up by trimmed code, but stored codes have no spaces and are upper case: `"990 001"` in a new version failed on the primary key | Lookup and duplicate checks use the stored form | `Postal_codes_written_differently_update_the_same_record` |
| 3 | Code | Medium | Swapping or shifting station codes or sequences on a line would fail on save | Uniqueness per line moved to `DEFERRABLE INITIALLY DEFERRED` constraints (new migration); EF no longer models them as unique indexes | `Station_codes_and_sequences_can_be_swapped_and_shifted` |
| 4 | Code | Medium | A type change could make an area as narrow as an existing child | The importer checks the whole hierarchy after applying areas | `Area_type_changes_cannot_break_the_hierarchy` |
| 5 | Security M2 | Medium | The postal pattern was validated on its own but run anchored; a pattern such as `(?x)[0-9]{6}#` passed validation and then made every lookup fail with 500 | Validation compiles exactly the runtime expression | `Patterns_that_cannot_run_safely_are_rejected_when_stored` |
| 6 | Security M1 | Medium | The Core runtime role could write all location tables, including `__ef_migrations_history` and `import_run` | Migration `LineConstraintsAndReadOnlyRuntime` makes `shweeain_core` read-only on `location`, including default privileges | `Core_role_has_read_only_access_to_location_data` (6 statements) |
| 7 | Security L2 | Low | Unbounded postal input; backtracking regex engine | Input over 20 characters is rejected before matching; `RegexOptions.NonBacktracking` (also refuses backreferences and lookarounds); regex cached per country | `Overlong_input_is_rejected_before_matching`, `A_changed_pattern_takes_effect_immediately` |
| 8 | Code | Low | `Area` set the foreign key and the navigation separately | The navigation is the only source; EF derives the key | `An_area_can_move_to_a_parent_added_in_the_same_version` |
| 9 | Code | Low | The problem `type` base URI was hard-coded | `Problems:TypeBaseUri` configuration in the shared service defaults (validated: absolute https, trailing `/`) | Error tests assert the `type` |
| 10 | Code + Security L4 (part) | Low | Core.Tools crashed on database errors; `migrate` ran without the owner role | Exit code 3 with a one-line cause for database and file errors; `migrate` refuses an empty `SessionRole`; dataset messages are stripped of control characters (L3 part) | Manual (tool is a thin shell) |
| 11 | Code | Low | Nearby stations were ordered by rounded distance | Ordered by exact distance, then id | `Stations_metres_apart_are_ordered_by_exact_not_rounded_distance` |
| 12 | Code | Low | MRT_SEARCH_DESIGN named `data/seed/transit` and described `closed_on` loosely | Doc updated | — |
| 13 | Security | Low | `?country=` (empty) gave 404 instead of the default country | Empty means default | `Empty_country_means_the_configured_default` |
| 14 | Security L6 | Low | Test image pinned by tag only | Pinned by the same digest as compose | — |

## Deferred (tracked)

| Finding | Severity | Where tracked |
|---|---|---|
| Security M3: public postal lookup has no rate limit; enumeration of the whole table once real data exists | Medium (no exposure with synthetic data) | K-25 (release blocker for real data), API_DESIGN §5 row, THREAT_MODEL T-20 |
| Security L1: imports run as the owner role (DDL rights) | Low | K-26 |
| Security L3: dataset provenance; control and format characters in names; file size limit | Low | K-26 |
| Security L4: Core.Tools defaults to Development when `DOTNET_ENVIRONMENT` is unset | Low | K-26 |
| Security L5: unhandled paths (missing time-zone data on the host, tampered coordinates) return a generic 500 | Low | K-27 |
| Security L6: Ryuk disabled (a crashed run leaves a container); container port bound on all interfaces during tests | Low | K-27 |
| Code 10: `default(GeoPoint)` is (0,0) without validation (code-only path) | Low | K-27 |
| Security T-14 extension: postal code in trace `url.path` for signed-in users | Low | THREAT_MODEL (Phase 11/13) |

The Search Architect agent was not run for this phase: the only search-facing code is the nearby-station query, which
both reviewers checked. It is due with Phase 07, when the search read model consumes location data.
