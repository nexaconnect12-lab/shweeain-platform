# ADR-0002 Modular, incremental service architecture
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Context:** The instructions ask for microservices but warn against a service per entity. The team is small and the budget is early-stage.
**Decision:** Start with Gateway, Core.Api (several bounded-context modules with a schema each), Search.Api with Search.Indexer, Messaging.Api, Workers and AI.Api. Module boundaries are enforced by project references and architecture tests (no cross-schema queries). A module is extracted into its own service when it shows a measured need.
**Consequences:** Lower operational cost and simpler local development. Boundaries must be guarded by tests. Search is isolated from day one.
