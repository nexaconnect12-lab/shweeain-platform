# ADR-0004 Keycloak identity
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Decision:** Keycloak realm `shweeain`. Public clients `shweeain-mobile` and `shweeain-web` use Authorization Code with PKCE. `shweeain-admin` requires MFA. Google and Apple are identity providers. Brute-force detection is on. The APIs validate JWTs and map roles and claims to permissions.
**Consequences:** No passwords in business databases. Keycloak must be hosted, backed up and upgraded. Phone verification needs an SMS provider (D-09).
