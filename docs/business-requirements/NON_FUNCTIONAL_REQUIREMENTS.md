# Non-Functional Requirements

Targets are **proposed** unless a date is given. NFR-PERF-01 to 06 were measured on a workstation only (05 without the push itself) (`docs/testing/PERFORMANCE_REPORTS/`), not in production. The method is in `docs/search/SEARCH_PERFORMANCE_PLAN.md` (Phase 09).

| ID | Category | Requirement | Target | Verification |
|---|---|---|---|---|
| NFR-PERF-01 | Performance | Search API latency | p95 < 300 ms (100k active ads, agreed concurrency) | k6 load test, Phase 09 |
| NFR-PERF-02 | Performance | Result count | p95 < 500 ms | Load test |
| NFR-PERF-03 | Performance | MRT autocomplete | p95 < 200 ms | Load test |
| NFR-PERF-04 | Consistency | Search index sync after a listing change | < 5 s under normal conditions | Event latency metric |
| NFR-PERF-05 | Consistency | Saved-search alert delivery | < 60 s | End-to-end test plus metric |
| NFR-PERF-06 | Correctness | Duplicate results | 0 | Search test scenario 5 |
| NFR-PERF-07 | Scale | Dataset | 100k active ads now, 1M later | Synthetic data generator |
| NFR-AVL-01 | Availability | Production | 99.9% (subject to budget, D-17) | Uptime monitoring |
| NFR-SEC-01 | Security | OWASP API Top 10 and MASVS baseline | No open high or critical findings at release | Security review, scanners |
| NFR-SEC-02 | Security | Secrets | Never in Git | Secret scanning in CI |
| NFR-PRV-01 | Privacy | PDPA: consent, access, correction, deletion, retention | Documented and tested | Compliance checklist |
| NFR-ACC-01 | Accessibility | WCAG 2.2 AA (web), platform accessibility (mobile), Dynamic Type, 44 pt targets | No AA blockers | Automated and manual audit |
| NFR-I18N-01 | Localisation | Myanmar Unicode shaping without clipping | 0 rendering defects in golden tests | Golden screenshot tests |
| NFR-MNT-01 | Maintainability | Test coverage of domain and search logic | ≥ 80% lines in Domain and Search projects | CI coverage report |
| NFR-OBS-01 | Observability | Traces, metrics and structured logs with correlation IDs | All services | OpenTelemetry |
| NFR-DR-01 | Recovery | Backups with tested restore | RPO ≤ 24 h, RTO ≤ 4 h (owner, 2026-12-24); backups kept 14 days | Restore drill |
| NFR-MOB-01 | Efficiency | Image delivery | Responsive sizes, WebP/AVIF, CDN-ready | Media tests |
| NFR-COST-01 | Cost | Start on a single small VM or managed DB footprint | Budget to be decided (D-17) | Monthly review |
