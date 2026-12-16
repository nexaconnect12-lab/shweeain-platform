# ADR-0005 Outbox-based search synchronisation
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Decision:** Listing write transactions insert integration events into `listing.outbox`. A relay publishes them to RabbitMQ (topic exchange `listing.events`). Search.Indexer consumes them idempotently (dedup table keyed by event ID and aggregate version), with retry, backoff and a dead-letter queue. A nightly reconciliation compares source and index versions. A full rebuild command exists. Visibility-reducing events use a priority queue.
**Consequences:** Eventual consistency with a target of < 5 s, monitored through an index-lag metric.
