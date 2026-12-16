# ADR-0009 Myanmar text encoding
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Decision:** Store and render Myanmar text only as Unicode (UTF-8). Detection and conversion of legacy Zawgyi input (for example with a Zawgyi detector library) is decided in D-12.
**Consequences:** Consistent search and rendering. Users who type in Zawgyi may need conversion.
