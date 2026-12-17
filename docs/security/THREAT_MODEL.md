# Threat Model

Status: **Approved by owner 2026-12-16 (Phase 01).** Method: STRIDE over the data flows in `SYSTEM_ARCHITECTURE.md`, plus marketplace abuse cases. Re-run at Phase 21 and whenever a trust boundary changes.

## 1. Assets

User accounts · contact details and messages · listing integrity (price, availability) · search result integrity (no hidden listings, no manipulation) · advertiser reputation and badges · admin capabilities · audit log · platform availability · brand trust.

## 2. Trust boundaries

1. Internet ↔ Gateway (all clients untrusted, including our own mobile app).
2. Gateway ↔ services (private network).
3. Services ↔ PostgreSQL / Redis / RabbitMQ / object storage.
4. Services ↔ external providers (Keycloak IdPs, FCM/APNs, email, AI provider, geodata).
5. Admin portal ↔ admin APIs (privileged).

## 3. Threats and mitigations

| ID | Threat | STRIDE | Mitigation | Phase |
|---|---|---|---|---|
| T-01 | Fake or scam listings (non-existent rooms, deposit fraud) | Spoofing | Email verification before publish; contact verification badge; risk scoring → review queue (D-11); reporting with 24 h scam SLA (D-15); scam warnings in chat and detail; **no payments on platform** (C-11) | 12, 13, 20 |
| T-02 | Advertiser editing another user's listing (BOLA) | Tampering / Elevation | Ownership check in application layer; per-endpoint authorisation tests | 06, 13 |
| T-03 | Hidden (rented/removed) listing still shown → wasted contact or scam | Info disclosure / integrity | Hidden rows deleted from read model; priority visibility queue; version guard against resurrection; Phase 09: visibility outbox rows are never parked, reconciliation and rebuild republish hidden listings so their tombstones (recorded version) survive and an older queued snapshot cannot show them again; repairs never raise a recorded version | 07, 09 (done) |
| T-04 | Ranking manipulation by repost spam or duplicate ads | Tampering | Repost cooldown; confirmation required; duplicate detection; base-score freshness requires a confirmed price and availability | 09, 14 |
| T-05 | Scraping of listings and contact details (competitors, spammers) | Info disclosure | Contact reveal behind sign-in, rate-limited and logged; block-level location only; gateway rate limits; bot detection at the edge later | 07, 17 |
| T-06 | Account takeover (credential stuffing, phishing) | Spoofing | Keycloak brute-force detection, breached-password check, social login, session revocation, new-device email | 11 |
| T-07 | Admin account compromise | Elevation | MFA mandatory; separate client; least-privilege permissions; audit log; optional IP allow-list | 20 |
| T-08 | Harassment and spam in messaging | Abuse | Blocking, reporting, per-user rate limits, new-account limits, keyword flags | 17 |
| T-09 | Malicious uploads (malware, oversized, EXIF location leak) | Tampering / Info disclosure | Type sniffing, re-encoding, size limits, EXIF strip, scan hook | 13 |
| T-10 | Injection (SQL, query filters) | Tampering | EF Core parameterised queries; search SQL built from a whitelist of predicates; unknown filter fields rejected | 07 |
| T-11 | Event forgery or replay on the bus | Tampering | Broker not internet-exposed; per-service credentials with publish rights only on own exchange; idempotent, version-checked consumers. Phase 09: lag metric trusts the relay's occurred-at header only to label a metric; DLQ redrive validates the queue name, strips retry headers and marks messages as redriven | 03, 07, 09 |
| T-12 | Denial of service on search (expensive filter combinations) | DoS | Filter limits (stations, areas, radius), statement timeout on search queries, rate limits, count caching (Phase 09: 30 s, bounded by `Search:CacheMaxEntries`; empty and failed lookups not cached) | 07, 09 (done) |
| T-13 | AI generating false claims or leaking data | Tampering / Info disclosure | Advertiser review mandatory; only listing's own structured fields sent; no PII in prompts; output checked against structured facts | 18 |
| T-14 | Personal data over-retention or leak through logs | Info disclosure | Retention jobs; log redaction with tests; no PII in events; dead-letter headers carry only the exception type or SQLSTATE, never message text (Phase 07); operator audit lines (Phase 09) carry the OS user name and machine only | 03+ |
| T-15 | Discriminatory roommate preferences | Legal / abuse | Preference list from reviewed reference data only (C-12); free-text moderation | 15 |
| T-16 | Deep-link hijacking or open redirect | Spoofing | Verified App Links / Universal Links; redirect allow-list | 17, 19 |
| T-17 | Secrets leaked via repository | Info disclosure | gitleaks in CI, `.env.example` only, pre-commit hook option | 02 |
| T-18 | Supply-chain compromise (packages, images) | Tampering | Lock files, Dependabot, pinned image digests for production, Trivy; benchmark images (PostGIS, k6) pinned by digest and never pulled by the script (Phase 09) | 02, 03, 09 |
| T-19 | Repudiation of moderation decisions | Repudiation | Append-only, hash-chained audit log | 20 |
| T-20 | Bulk extraction of licensed geodata through public lookup endpoints (postal codes) | Info disclosure / legal | Per-IP and per-user rate limits, optional sign-in, caching, monitoring for sequential access; real data only after this (K-25, D-08). Search's postal-code filter (Phase 08) reveals whether a code exists: same limits | Before real data |
| T-21 | Tampering with master data or migration state by a runtime role or an untrusted dataset | Tampering | Runtime role read-only on location (done, Phase 05) and reference (done, Phase 06); no runtime grants on migration history; reviewed or signed datasets; audited master-data edits | 05, 20 |
| T-22 | Denial of service or failures from data-sourced regular expressions (postal patterns) | DoS | Non-backtracking engine, input length cap, validating the exact runtime expression (done, Phase 05) | 05 |
| T-23 | Disclosure of the exact home of a single-dwelling property (landed house, shophouse): the public listing shows block, street, postal code and the building point, which for these types is the dwelling itself, together with owner-staying and occupancy | Info disclosure / physical safety | Owner decision pending (K-33): street and area only plus an approximate point for single-dwelling types, postal code on opt-in. No exposure while only synthetic listings exist | Before real listings |
| T-24 | Bypassing append-only history through foreign-key cascades (cascades run with the owner's rights) | Tampering | History foreign keys are `RESTRICT`; runtime role has no UPDATE/DELETE on history tables; integration test (done, Phase 06) | 06 |
| T-25 | Spoofed listing text with invisible or bidirectional characters (fake titles, duplicate evasion) | Spoofing | Listing text rejects control, format (bidi overrides, zero-width space, BOM) characters, keeping ZWJ/ZWNJ for Myanmar (done, Phase 06); Zawgyi detection still open (D-12) | 06, 13 |
| T-26 | Forged or replayed listing events with a high `aggregateVersion` pin a listing in or out of the index (anyone who can publish to `listing.events`) | Tampering | Broker credentials per service with publish rights only on the own exchange (K-18); snapshot validated against envelope ID and country; Phase 09: `reconcile-search` reports the index ahead of the source (exit code 4) and `--fix` rewinds the recorded version and republishes the source state | 07 (validation), 09 (done), before deployment (K-18) |
| T-27 | Poison messages: an oversized retry header or a crafted payload makes the indexer loop, crash or stall | DoS | Strict JSON contract and snapshot rules (invalid → DLQ at once); retry count read only from integer headers and clamped; consumer restarts after a broker cancel or channel close; readiness reports a stalled consumer | 07 (done) |
| T-28 | Expensive search queries (keywords, broad filters, deep paging) exhaust the database | DoS | Indexable trigram operator; per-query `statement_timeout` (503); per-IP rate limits for search and count (429); 16 KiB body limit; page size cap; keyset paging only. Phase 09: load test with worst-case shapes (docs/testing/PERFORMANCE_REPORTS/) | 07, 09 (local evidence, K-44) |
| T-29 | Search.Api compromise writes to the read model (it shares `shweeain_search` with the indexer), including `search.index_setting` (Phase 09: a lowered recorded radius only fails readiness; a raised one would hide the K-41 mismatch) | Tampering | Separate read-only role for Search.Api (K-35) | Before deployment |
| T-30 | Cursor tampering or forgery to read beyond the filter or replay old pages | Tampering | HMAC-SHA256 signed cursor bound to filter hash, sort and `asOf`; fixed-time comparison; max age (409); production requires `Search:CursorSigningKey` (random key only in Development/Testing, with a warning) | 07 (done) |
| T-31 | Location inference through search: narrowing viewports, trilateration from station distances or the proximity score, or sweeping small point circles reveals a listing's stored building point | Info disclosure | Phase 08: minimum viewport span, shown distances rounded to 50 m, proximity rounded to 0.1 before scoring, rate limits, statement timeout. Remaining: index an approximate public point and a minimum radius at least its uncertainty (K-42 with K-33) | 08 (partly), before real listings |
| T-32 | Operator commands (`reconcile-search --fix`, `rebuild-search-index`, `outbox-unpark`, `redrive`) run against the wrong environment or without a trace | Tampering / repudiation | Commands print the target database; the rebuild requires `--confirm <database>@<host>`; an audit log line (action, OS user, machine, target) before any change; repairs go through events and never raise a recorded version; admin audit log in Phase 20 | 09 (done), 20 |
| T-33 | Benchmark tooling touches the wrong database or leaks its credentials | Tampering / info disclosure | Seeder refuses unless the host is loopback and the database carries the `shweeain.bench` marker, and refuses an already-seeded database; own container with random per-run passwords passed to Docker by variable name; environment restored at the end; `-ReplaceContainer` needed to remove a previous benchmark container | 09 (done) |
## 4. Residual risks (accepted for MVP, owner to confirm)

- Ownership of a property is **not** verified in the MVP; badges must not imply it (C-08).
- Phone verification deferred (D-09) — weaker anti-spam signal.
- No certificate pinning in the mobile app v1.
