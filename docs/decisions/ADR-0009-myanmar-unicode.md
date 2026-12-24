# ADR-0009 Myanmar text encoding
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Decision:** Store and render Myanmar text only as Unicode (UTF-8). Legacy Zawgyi input is not detected or converted (D-12, decided by the owner 2026-12-24).
**Consequences:** Consistent search and rendering. Text typed in Zawgyi is stored as typed: it looks wrong on Unicode phones and Myanmar search does not find it.
