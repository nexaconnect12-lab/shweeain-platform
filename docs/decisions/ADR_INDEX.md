# Architecture Decision Records — Index

| ADR | Title | Status | Date |
|---|---|---|---|
| 0001 | Record architecture decisions in Markdown ADRs | Accepted | 2026-12-16 |
| 0002 | Modular, incremental service architecture (not entity-per-microservice) | Accepted | 2026-12-16 |
| 0003 | PostgreSQL + PostGIS + pg_trgm for search; OpenSearch deferred | Accepted | 2026-12-16 |
| 0004 | Keycloak for identity (OIDC + PKCE) | Accepted | 2026-12-16 |
| 0005 | Transactional outbox + RabbitMQ for search-index synchronisation | Accepted | 2026-12-16 |
| 0006 | Monorepo layout `apps/ src/ infrastructure/ docs/` | Accepted | 2026-12-16 |
| 0007 | Flutter + Riverpod + GoRouter for mobile | Accepted | 2026-12-16 |
| 0008 | Regulatory rules as versioned configuration data | Accepted | 2026-12-16 |
| 0009 | Myanmar Unicode only; no Zawgyi detection or conversion (D-12) | Accepted | 2026-12-16 |
| 0010 | Location master data replicated into Search through events | Accepted | 2026-12-17 |
| 0011 | In-process module ports for account closure and blocks (Profile → Listing) | Accepted | 2026-12-18 |
| 0012 | Public website: server-rendered Next.js over the public APIs, noindex until go-live | Accepted | 2026-12-20 |
| 0013 | Photo pipeline: uploads through the API, server-side re-encoding, S3-compatible storage, served by the API | Accepted | 2026-12-20 |
| 0014 | Listing management: re-screened live edits, reinstatement that keeps the expiry, soft delete, append-only history and aggregate-only statistics | Accepted | 2026-12-20 |
| 0015 | Room Wanted and roommate ads: one Wanted module, signed-in only, lifestyle from reference data, protected-attribute terms to review, matching with search semantics | Accepted | 2026-12-20 |
| 0016 | Saved rooms, saved searches and alerts in the Search service; notifications in a Core module; push behind a switch | Accepted | 2026-12-20 |
| 0017 | Messaging in a Core module with a SignalR hub; consent-based contact reveal; share links and QR with app links off | Accepted | 2026-12-21 |
| 0018 | Administration and moderation: Admin module in Core.Api, separate admin portal (BFF) with its own MFA client, admin-only tokens, report queue, full suspension, hash-chained append-only audit log | Accepted | 2026-12-21 |
| 0019 | Retention and erasure: one job with a period per kind of data, report cases hold ads, one-way code of suspended addresses | Accepted | 2026-12-24 |
| 0020 | Data export and account deletion in the app: recent sign-in, one streamed ZIP, urgent reports delay the deletion without telling the person | Accepted | 2026-12-24 |
| 0021 | Backup and recovery: daily sets encrypted to a public key, kept 14 days, restored only into an empty stack, recent events sent again | Accepted | 2026-12-24 |
| 0022 | Master data editing in the admin portal: one record at a time, recorded like an import, never deleted, never silently undone by a file | Accepted | 2026-12-25 |
| 0023 | Ad rules in the admin portal: versions in the database that replace the configured values | Accepted | 2026-12-25 |
| 0024 | Statistics in the admin portal: anonymous daily search counts, small numbers hidden | Accepted | 2026-12-25 |
| 0025 | Appeals against removed ads and suspensions, decided by somebody else | Accepted | 2026-12-25 |
| 0026 | Rejecting several ads of a review queue together, each decided on its own | Accepted | 2026-12-25 |
| 0027 | AI help with the text of a room ad: allow-list, checks, budget, advertiser review | Accepted | 2026-12-25 |
| 0028 | One small server for the mobile beta: Caddy in front, trusted proxy networks, console not public | Proposed | 2026-12-26 |
| 0029 | Real stations and towns from files, postal codes one at a time from OneMap | Accepted | 2026-12-26 |
| 0030 | The product is called TohEain (တို့အိမ်); internal names stay ShweEain | Accepted | 2026-12-26 |
| 0031 | Members accept the terms of use before they post or write; the server enforces it | Accepted | 2026-12-27 |
| 0032 | Suspended members download or delete their data through a link sent to the account's address | Proposed | 2026-12-27 |
| 0033 | WhatsApp numbers are confirmed by a message to our own number; the button in ads shows only confirmed ones | Accepted | 2026-12-30 |
| 0034 | Map in the app: OneMap pictures, ads at their 150 m square | Accepted | 2027-01-02 |

The full rationale for each is in `ADR-00NN-*.md`. 0001–0009 were **Accepted** on 2026-12-16 when the owner approved Phase 00.
