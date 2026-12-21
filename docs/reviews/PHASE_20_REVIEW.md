# Phase 20 Review — Administration and Moderation

Date: 2026-12-21 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only; the code reviewer ran a build, neither ran tests). They reviewed the uncommitted Phase 20 backend changes (Admin module, Core.Api admin API, authentication, Keycloak realm, Profile, Messaging, Notification, Listing and Wanted changes, migrations and tests). The admin portal (`apps/admin`) and the app changes were reviewed separately (see the end). The implementing session then fixed the findings below and re-ran the tests.

**Summary**
- **Code review:** 2 medium, 2 low/medium and 6 low findings, plus test gaps.
- **Security review:** no critical; 1 high, 7 medium and 11 low findings.
- **Confirmed correct by both:**
  - administrative roles count only on `azp=shweeain-admin` + `acr=mfa` tokens, which keep only administrative roles; mobile tokens are also scope-mapped to `user`;
  - every `/admin/v1` endpoint names a permission and answers `no-store`; Core.Api is bearer-only (no cookies, no CORS), so CSRF does not apply there;
  - own ads, own cases and self-suspension are refused; hidden ads answer 404 to reports like missing ones;
  - the audit log is append-only for the runtime role (grants and triggers), roles are recorded per entry, the hash is canonical, appends are serialised, and the lock order is consistent;
  - keyset paging and cursors are validated; migrations are symmetric; events and logs carry IDs only; module boundaries (ADR-0011) hold.

## Fixed

| ID | Finding | Fix |
|---|---|---|
| CR-M1 | Concurrent reports on one subject raced on the case: a report could land in a case being closed, counts could be lost, two first reports could collide (409) | Reports take an advisory lock on the subject and read the open case `FOR UPDATE` (re-checking `status = 'open'` after a concurrent close). New real-database test: 8 concurrent reports → 1 case, count 8 |
| CR-M2 / SR-L4 | The Keycloak 401 retry re-sent a disposed request body, so every suspend or lift failed after an early token expiry; a partial `PUT {enabled}` was untested against Keycloak 26.7 | Request content is built afresh per attempt; enabling and disabling read the user and write the full representation back. New Keycloak test: roles read, disable and enable keep e-mail, names and verification |
| CR-L/M1 | A suspension of an account deleted later could never be lifted (502 forever) | A deleted account counts as already applied |
| CR-L/M2 / SR-L5 | A lift racing a re-applied suspend could leave the account off with the record lifted | The lift is applied again after it is recorded |
| CR-L1 | Approve did not map administration errors (an audit failure became a 500) | Approve runs through the admin error mapping |
| CR-L2, CR-L3 | Dashboard Wanted count stopped at 100 under a "200" limit; queue, dashboard and account-page limits were hardcoded | `Admin:PendingCountLimit`, `ModerationQueueLimit`, `CasesAboutLimit`; Wanted takes the limit |
| CR-L4 | Misplaced doc comment in `ListingService` | Moved |
| SR-M1 / CR-L5 | No rank between admin roles: an admin could suspend super admins; a suspended admin kept acting for up to 5 minutes | Only super_admin suspends or lifts staff (roles read from Keycloak); nobody suspends a super admin in the portal; suspended actors are refused on every admin request (`admin.actor_suspended`). Unit and integration tests |
| SR-M2 | Staff accounts without a profile could not be suspended | The identity provider decides whether the account exists; only deleted accounts are refused |
| SR-M6 | Opening a case (with message evidence) was not audited | `case.viewed` is audited |
| SR-L1 | Admin request bodies accepted unknown fields | Strict JSON on every admin and report body (400) |
| SR-L7 | Audit verification could be called 120 times a minute | `Admin:AuditVerifiesPerMinute` (2) |
| SR-L10 | A moderator could decide a case they reported as a member | Refused (`admin.own_case`) |
| SR-L9 | Documentation drift (T-87 missing, §6 overstated, T-61/K-102 open) | THREAT_MODEL T-87…T-97, SECURITY_ARCHITECTURE §6 and §13, KNOWN_ISSUES updated |

## Tracked (not fixed in this phase)

| ID | Finding | Where |
|---|---|---|
| SR-H1 | The first admin sign-in enrols the authenticator with only the password: roles granted before supervised enrolment can be taken over | K-138, T-87 (owner: onboarding procedure, or a Keycloak flow refusing unenrolled staff / WebAuthn) |
| SR-M3 / CR (context) | Cross-module decisions and members' own actions are audited after the action, not atomically; lift is applied before it is recorded | K-136 |
| SR-M4 | Ban evasion by deleting the account and registering again | K-142, T-91 (PDPA decision) |
| SR-M5 | The hash chain is not anchored or signed | K-139, T-89 |
| SR-M7 | The account-admin service account's `manage-users` can change role mappings | K-141, T-90 |
| SR-L2, SR-L4 | The 5-minute window for writes outside member ports; lift re-enables users disabled for other reasons | K-140 |
| SR-L3 | No test of SSO-cookie reuse in one browser or of `acr` after a refresh grant | K-143 (test gaps) |
| SR-L6 | No reporter reputation | K-143, T-92 |
| SR-L8 | `CHANGE_ME` placeholder not refused at startup; realm placeholders without defaults | K-145 (setup) |
| SR-L11 | Retention of audit entries, notes and report details | C-06 |
| CR-L6 | Execution-strategy retry can append an audit entry twice | K-143 |
| CR (tests) | Admin event consumer retry and dead-letter untested | K-143 |

## Admin portal and app review (second pass)

The same two agents then reviewed `apps/admin` and the app's report sheet and notices (code reading; the code reviewer also ran Vitest and the Flutter report and golden tests). Security: no critical or high, 3 medium, 9 low. Code: no blockers, 3 major, 7 minor. Confirmed correct: state, nonce and PKCE; RS256 with discovery JWKS; issuer, audience, azp and acr checks; fresh session ID at every sign-in; HttpOnly, SameSite=Strict, `__Host-` cookies; CSRF token plus Origin check; no open redirect; UUID-checked route IDs; no raw HTML; strict CSP; no tokens in logs; fail-closed configuration; requests match the API contract.

| ID | Finding | Outcome |
|---|---|---|
| P-SR-M1 | The portal relied on Keycloak alone for "password and code at every sign-in" (ID token `acr` checked only when present, no `auth_time`) | **Fixed**: `max_age=0` sent; on sign-in the ID token must carry `acr=mfa` and an `auth_time` within this sign-in. Unit tests |
| P-SR-M2 | No portal threats in the threat model | **Fixed**: T-94…T-97 |
| P-SR-M3 | `ADMIN_PUBLIC_URL` defaulted to localhost, so production could start without Secure cookies or HSTS | **Fixed**: required in production. Unit test |
| P-SR-L4 | Clients chose the correlation ID that reaches the audit log | **Fixed**: always generated by the portal |
| P-SR-L6 | Bidirectional-text spoofing in user text | **Fixed**: user text is isolated (`unicode-bidi: isolate`) |
| P-SR-L1, L2, L3, L5, L7, L8, L9 | ID token in the logout URL; local-only sign-out when the provider is down; login transaction replay and no `/auth` rate limit; login cookie path; no back-channel logout; CI actions pinned by tag, no audit step; internal TLS needed for the API URL | Tracked: K-148 |
| P-CR-M1 | App: the report sheet could close the detail page when the sheet was dismissed during a slow send | **Fixed**: pop only while mounted; the sheet cannot be closed while sending |
| P-CR-M2 | Portal: `admin.enforcement_failed` always said "recorded" | **Fixed**: the API's own message is shown (it says whether anything was recorded) |
| P-CR-M3 | Portal: a partly applied suspension hid the "suspend again" retry | **Fixed**: state comes from the active suspension record; "Apply the suspension again" is offered with Lift; staff accounts without a profile can be suspended from the page |
| P-CR-m1 | Note error codes did not match | **Fixed** |
| P-CR-m2 | Remove offered for states the API refuses | **Fixed**: per-kind allow-list |
| P-CR-m3 | "Showing the oldest 100" hardcoded | **Fixed**: wording without the number |
| P-CR-m4 | Unknown facts shown as "No" or 0 for accounts without a profile | **Fixed**: hidden |
| P-CR-m5, m6 | Fake API misses paths (paused remove, audit paging, own case, 502, cursor, note codes); form-to-body logic has no unit tests | Tracked: K-149 |
| P-CR-m7 | Golden failure images untracked | **Fixed**: `test/golden/failures/` added to `apps/mobile/.gitignore` |
| P-CR nits | 401 wording in the report sheet; listing notices open My ads, not the ad; upper-case IDs in the audit filter | Tracked: K-149 |
