# Phase 07 Review — Core Search Engine

Date: 2026-12-17 · Reviewers: Code Reviewer, Security Reviewer and Search Architect agents (read-only) · Scope: the
uncommitted Phase 07 changes (Core outbox relay, shared RabbitMQ connection, Search.Application,
Search.Infrastructure, Search.Indexer, search endpoints on Search.Api, search migrations, tests).

Before fixes: build 0 warnings, 321/321 tests. After fixes: build 0 warnings (`-p:CI=true`), **341/341 tests**
(58 Search unit, 79 Location unit, 67 Listing/Reference unit, 95 integration against PostGIS and RabbitMQ
containers, 13 architecture, 29 others), search migrations in sync with the model (`has-pending-model-changes`),
repository checks pass.

No critical findings. Security review: 1 high, 3 medium, 7 low. Code review: 3 medium, several minor, test gaps
and nits. Search review: documentation deviations, test gaps and later items.

## Fixed in Phase 07

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Security H1 | High | Keyword search used `word_similarity(...) >= x` (no index use, full scan); no statement timeout; no rate limit | Indexable `<%` with `pg_trgm.word_similarity_threshold` set per connection; `statement_timeout` from `Search:StatementTimeoutMilliseconds` (57014 → 503 `search.timeout`); per-IP fixed-window limits for search and count (429) | Filter keyword cases; `Requests_over_the_per_client_limit_are_refused_with_429` |
| 2 | Code M1 | Medium | The consumer stopped for good when the broker cancelled it or closed the channel | Consumer loop restarts on broker-initiated shutdown or cancel; readiness reports a stalled consumer | Pipeline tests |
| 3 | Code M2 | Medium | Relay held outbox row locks while waiting for the broker; retried at a fixed rate | Channel opened before the transaction; publish timeout; exponential backoff to `MaxBackoffSeconds` | `Listing_commands_succeed_and_events_wait_in_the_outbox_while_the_broker_is_down` |
| 4 | Code M3 | Medium | A database outage spent the retry budget and dead-lettered good events | Infrastructure failures (timeouts, sockets, transient Npgsql) are requeued after `ConnectRetrySeconds`; permanent database errors (SQLSTATE 22/23) go to the DLQ | Unit (`FailureKind`); pipeline |
| 5 | Security M2 | Medium | A crafted `x-shweeain-retry` header (string, huge number) could break or bypass the retry count | Integer types only, clamped to the budget | Unit |
| 6 | Security L1, Code minor | Low | Snapshots were trusted beyond JSON shape (enum values, ranges, listing ID/country vs envelope) | `SnapshotRules` validation; mismatch → invalid → DLQ at once | `Malformed_or_incompatible_events_are_invalid`; pipeline DLQ test |
| 7 | Code minor | Minor | An unknown `eventVersion` was dead-lettered instead of ignored (DOMAIN_EVENTS §5.4) | Acknowledged and ignored | `Unknown_event_versions_are_ignored_not_dead_lettered` |
| 8 | Code minor | Minor | A closed shared RabbitMQ connection was reused | Reused only while open or recovering; replaced after an application close | — |
| 9 | Security L2 | Low | Validation messages echoed submitted values; JSON error path unbounded | Fixed messages; path capped at 80 characters | `Errors_never_echo_the_rejected_input_and_keywords_reject_control_characters` |
| 10 | Security L3 | Low | NUL and other control characters accepted in keywords | Rejected | Same test |
| 11 | Security L4 | Low | Search.Indexer shared the Search.Api user-secrets id (Search.Api would hold the broker password) | Own id `shweeain-search-indexer`; `check-user-secrets.ps1` entries for its Postgres and RabbitMQ passwords | — (owner runs `-Fix`) |
| 12 | Security L5 | Low | Silent fallback to a random cursor key | Warning logged; still only allowed in Development/Testing | — |
| 13 | Code nit | Nit | `700` and `700.00` produced different filter hashes (cursor refused) | Amounts normalised before hashing | `Amounts_hash_the_same_whatever_their_written_scale` |
| 14 | Code minor | Minor | `pg_trgm` used by indexes but not declared in the model | Migration `SearchTrigramExtension`; its `Down` never drops the shared extension | Migrations in sync |
| 15 | Code, Search | Test gaps | Retry exhaustion, concurrent writes, broker down, score stability across pages, derived deposit, inclusive boundaries, unknown visitors, count equal to search | Tests added | `Events_that_keep_failing_are_retried_then_dead_lettered`, `Concurrent_index_writes_for_one_listing_end_in_the_newest_version`, `Best_match_scores_stay_fixed_across_pages_while_time_moves_on`, `Boundaries_derived_deposits_and_unknown_rules_follow_the_specification` |
| 16 | Search | Docs | Read model deviations and as-built semantics undocumented | DATABASE_DESIGN §4 Phase 07 notes; SEARCH_FILTER_SPECIFICATION §6.1; SEARCH_RANKING §4 as built; DOMAIN_EVENTS §3, §5 as built; K-32 updated | — |

## Deferred (tracked)

| Source | Finding | Tracking |
|---|---|---|
| Security M1 | Search.Api can write the read model (shared `shweeain_search` role) | K-35, T-29 (needs init-script and `.env.example` change) |
| Security M3 | Forged events with high versions could pin listings (needs broker publish rights) | T-26; K-18 per-service broker users; reconciliation (Phase 09) |
| Code M2 (part) | Relay head-of-line blocking on a row the broker keeps refusing; DLQ alert and redrive | K-37 (Phase 09) |
| Security L6, L7 | Rate limits use the connection IP (forwarded client IP behind the gateway); index fields owned by Profile/Media are defaults | K-38 |
| Search | Inactive amenities and unvalidated amenity IDs; listing detail money as numbers | K-38 |
| Search | Keyset OR-expansion and index use per sort not benchmarked; query-time score vs precomputed `base_score` | K-39 (Phase 09) |
| Search | `user_block`, `user_viewed`, `excludeViewed` | K-40 (Phase 11) |
| Search | Inbox via `index_state` versions instead of an inbox table; no event-lag metric | DOMAIN_EVENTS §5 as built; K-37 |
| API | Filter as POST body instead of GET query string | K-36 (owner decision) |

## Owner decisions requested

1. Search.Api read-only database role before deployment (K-35).
2. GET (query string) form of the search API for shareable, cacheable links (K-36).
3. Stale-freshness cap: listings older than 21 days get freshness at most 0.1 (current behaviour, configurable).
