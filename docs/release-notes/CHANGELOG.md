# Changelog

## [Unreleased] — 2026-12-16 · Phase 00 and Phase 01 approved
### Changed
- Project agreement set to v1.0 Approved; ADR-0001 … ADR-0009 Accepted; owner decisions D-01 … D-20 adopted as recommended
- Environment check run on the Windows host; results in IMPLEMENTATION_STATUS, KNOWN_ISSUES and `docs/implementation/ENVIRONMENT_CHECK.txt`
- SYSTEM_ARCHITECTURE and SEARCH_ENGINE_DESIGN now defer to the Phase 01 documents; RTM statuses updated (`Designed`)
### Added (Phase 01 — approved by owner 2026-12-16)
- architecture: BOUNDED_CONTEXTS, DOMAIN_MODEL, DOMAIN_EVENTS, DEPLOYMENT_ARCHITECTURE
- database: DATABASE_DESIGN
- search: SEARCH_FILTER_SPECIFICATION, MRT_SEARCH_DESIGN, SEARCH_RANKING, SEARCH_PERFORMANCE_PLAN (replacing stubs)
- api: API_DESIGN
- security: SECURITY_ARCHITECTURE, THREAT_MODEL
- reviews: PHASE_01_DESIGN_REVIEW (17 findings, all applied): search cursor stability, `price_period`, derived deposits, property-level occupancy check, replicated block/viewed data, single filter implementation for alerts, precomputed `base_score`, location OR (Q-6), `410 Gone`

## [Unreleased] — 2026-12-16 · Phase 00 drafts
### Added
- README.md, CLAUDE.md, AGENTS.md, scripts/check-dev-environment.ps1
- Project agreement draft, project overview, competitor feature matrix
- Business, functional and non-functional requirements, and the RTM
- System architecture proposal, ADR-0001 … ADR-0009
- Search engine design proposal (plus stubs for the Phase 01 search documents)
- Compliance checklist, roadmap, status, handover, known issues
- Proposed repository structure and Claude Code agent definitions
