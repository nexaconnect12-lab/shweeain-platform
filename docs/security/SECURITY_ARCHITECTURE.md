# Security Architecture

Status: **Phase 01 draft, 2026-12-16 — awaiting owner review.** Baselines: OWASP ASVS L2 (APIs and web), OWASP API Security Top 10, OWASP MASVS L1 (mobile). Threats: `THREAT_MODEL.md`. Legal items: `docs/compliance/COMPLIANCE_CHECKLIST.md`.

## 1. Identity and authentication (ADR-0004)

| Client | Keycloak client | Flow | Notes |
|---|---|---|---|
| Mobile app | `shweeain-mobile` (public) | Authorization Code + PKCE, system browser (AppAuth) | Refresh token in iOS Keychain / Android Keystore-backed storage; rotation on |
| Public website | `shweeain-web` (confidential, BFF) | Authorization Code + PKCE via Next.js server | Tokens stay server-side; browser holds an `HttpOnly`, `Secure`, `SameSite=Lax` session cookie |
| Admin portal | `shweeain-admin` (confidential, BFF) | Authorization Code + PKCE | **MFA required** (TOTP/WebAuthn); separate realm role set; IP allow-list option |
| Services | per-service clients | Client credentials | Only for service-to-service calls that need a token |

- Access token lifetime 5 min; refresh token rotation with reuse detection; sessions revocable by the user ("sign out of all devices").
- Social login: Google; Sign in with Apple wherever another social login is offered (C-10).
- Email verification required before publishing or messaging. Phone verification deferred (D-09).
- Keycloak brute-force detection on; password policy: length ≥ 10, breached-password check where supported.

## 2. Authorisation

- Roles from Keycloak (`user`, `moderator`, `admin`, `super_admin`, `support`) map to **permissions** in the API (`listing.publish`, `moderation.decide`, `masterdata.edit`, …). Policies are checked in the application layer, not only at the gateway.
- **Resource ownership checks** on every command (`listing.advertiser_id == caller.sub`) — the main defence against BOLA (API1). Covered by an automated test per endpoint (Phase 03 test helper).
- Administrative roles are never assignable through public registration; role changes are audited and require `super_admin`.
- Advertiser capability is a profile state, not a Keycloak role, so it can carry declarations and verification.

## 3. Data protection

| Data | Protection |
|---|---|
| In transit | TLS 1.2+ everywhere, HSTS on web; internal traffic on a private network, TLS where it leaves a host |
| At rest | Encrypted disks/volumes; managed database encryption where hosted |
| Unit number, phone, email | Column-level encryption (`pgcrypto` or application-level with a KMS-held key) for unit number; contact data only in `profile`, revealed via logged API |
| Passwords | Only in Keycloak |
| Photos | EXIF/GPS metadata stripped on upload; served through signed or public CDN URLs without the original file name |
| Logs | No tokens, passwords, contact details or message bodies; structured logging with a redaction policy and tests |
| NRIC | Not collected (C-07) |

## 4. Secrets

- Never in Git (CLAUDE.md §4). `.env.example` contains placeholders only.
- Local: `.env` (git-ignored) and .NET user-secrets. Deployed: the host's secret store (decided with hosting, D-16).
- CI: GitHub Actions secrets with environment protection; secret scanning (gitleaks) on every push from Phase 02.

## 5. Application security controls

| Control | Where |
|---|---|
| Input validation (allow-lists, size limits, unknown-field rejection) | API (FluentValidation) |
| Output encoding, CSP, `X-Content-Type-Options`, frame-ancestors | Web and admin |
| Rate limiting and abuse limits | Gateway (`API_DESIGN.md` §5) |
| Upload safety: type sniffing, size limit, image re-encoding, malware scan hook | Media (Phase 13) |
| SSRF: no server-side fetch of user-supplied URLs in the MVP | — |
| Mass-assignment protection: dedicated command DTOs | API |
| Dependency and container scanning (Dependabot, `dotnet list package --vulnerable`, Trivy) | CI from Phase 02/03 |
| SAST (CodeQL) | CI from Phase 02 |
| Security headers and TLS checks | Phase 21 review |

## 6. Audit

`admin.audit_log` is append-only (insert-only DB role; no update/delete grants), with actor, action, target, before/after summary, correlation ID and timestamp. Records: moderation decisions, role changes, master-data and configuration changes, contact reveals, account deletion. A daily hash chain makes tampering detectable (FR-ADM-04).

## 7. Privacy (PDPA, C-06)

Consent captured per purpose (marketing separate from service). Data access and export, correction and deletion available in-app (C-10). Retention as in `DATABASE_DESIGN.md` §6. A DPO contact is required before launch (owner action). Legal review before Phase 23.

## 8. Mobile (MASVS L1)

Secure token storage; no secrets in the app bundle; certificate validation (no pinning in v1 — revisit at Phase 21); deep links validated against an allow-list; screenshots allowed (no sensitive data shown); release builds obfuscated.
