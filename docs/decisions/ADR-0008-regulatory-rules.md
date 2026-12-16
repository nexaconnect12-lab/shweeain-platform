# ADR-0008 Regulatory rules as data
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Context:** Singapore occupancy caps and minimum rental periods change (e.g. the temporary relaxation extended to 31 Dec 2028).
**Decision:** A `regulatory_rule` master table keyed by country, property type and flat size band, with `effective_from` and `effective_to`, the source URL and the review date. Listing validation looks up the rule in force. Admins maintain it.
**Consequences:** No redeploy is needed when rules change. Rules need legal review before activation.
