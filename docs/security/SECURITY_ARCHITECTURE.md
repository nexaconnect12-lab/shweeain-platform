# Security Architecture

Status: **Approved by owner 2026-12-16 (Phase 01).** Baselines: OWASP ASVS L2 (APIs and web), OWASP API Security Top 10, OWASP MASVS L1 (mobile). Threats: `THREAT_MODEL.md`. Legal items: `docs/compliance/COMPLIANCE_CHECKLIST.md`.

## 1. Identity and authentication (ADR-0004)

| Client | Keycloak client | Flow | Notes |
|---|---|---|---|
| Mobile app | `shweeain-mobile` (public) | Authorization Code + PKCE, system browser (AppAuth) | Refresh token in iOS Keychain / Android Keystore-backed storage; rotation on |
| Public website | `shweeain-web` (confidential, BFF) | Authorization Code + PKCE via Next.js server | Tokens stay server-side; browser holds an `HttpOnly`, `Secure`, `SameSite=Lax` session cookie |
| Admin portal | `shweeain-admin` (confidential, BFF) | Authorization Code + PKCE | **MFA required** (TOTP/WebAuthn); separate realm role set; IP allow-list option. **As built (Phase 20, §13):** password + TOTP at every sign-in, `acr=mfa`, administrative roles only |
| Services | per-service clients | Client credentials | Only for service-to-service calls that need a token |

- Access token lifetime 5 min; refresh token rotation with reuse detection; sessions revocable by the user ("sign out of all devices").
- Social login: Google; Sign in with Apple wherever another social login is offered (C-10).
- Email verification required before publishing or messaging. Phone verification deferred (D-09).
- Keycloak brute-force detection on; password policy: length ≥ 10, breached-password check where supported.

**As built (Phase 11):**

- Core.Api and Search.Api validate Keycloak access tokens with JWT bearer (`AddShweEainAuthentication`, section `Auth`): signature from the realm's JWKS, issuer = `Auth:Authority`, audience `shweeain-api` (added to mobile tokens by an audience mapper), lifetime with `Auth:ClockSkewSeconds` (default 30 s), HTTPS metadata outside Development (startup fails otherwise), RS256 only. Inbound claim mapping is off. The profile API has per-user rate limits (`ProfileRateLimits`). A token is accepted only if `typ` is `Bearer` (ID and refresh tokens are refused) and `sub` is a non-empty UUID (service-account tokens of other clients also lack the audience).
- Realm roles are read only from `realm_access.roles` and added as `shweeain_role` claims; any `shweeain_role` claim already in the token is removed first. Permissions come from a fixed role map in code (`user` → `profile.manage`); endpoints use `RequirePermission(...)`.
- Account administration: confidential client `shweeain-account-admin` (client credentials only, no browser flows), whose service account has only `realm-management` `manage-users` (no `view-users`), through an explicit client scope mapping (`fullScopeAllowed` off). Core.Api uses it to delete users and end sessions; its token is cached in memory until shortly before expiry; the secret comes from `KeycloakAdmin:ClientSecret` (user-secrets / environment, never `appsettings`); HTTPS is required unless `KeycloakAdmin:RequireHttps` is false (Development). The realm file gives it `manage-users`; `infrastructure/keycloak/limit-account-admin.sh` replaces that with fine-grained permissions (members only, no roles, no groups) and must run once on every server (K-54).
- Google is on since 2026-12-28 (test users only until published at Google); Sign in with Apple comes with the iPhone app (K-49). An existing address is connected only after a link in an e-mail; staff rules apply after Google too; the staff portal does not offer it (tested in `KeycloakTests`).

## 2. Authorisation

- Roles from Keycloak (`user`, `moderator`, `admin`, `super_admin`, `support`) map to **permissions** in the API (`listing.publish`, `moderation.decide`, `masterdata.edit`, …). Policies are checked in the application layer, not only at the gateway.
- **Resource ownership checks** on every command (`listing.advertiser_id == caller.sub`) — the main defence against BOLA (API1). Covered by an automated test per endpoint (Phase 03 test helper).
- Administrative roles are never assignable through public registration; role changes are audited and require `super_admin`.
- Advertiser capability is a profile state, not a Keycloak role, so it can carry declarations and verification.
- As built (Phase 11): the profile API takes the account only from the token's `sub` (no route has a user ID), so another user's profile cannot be addressed; a block can be removed only by its owner (404 otherwise). Blocks are created from a listing ID and responses never contain the advertiser's account ID. Search.Api sets the viewer for the block filter only from a validated token (`SearchFilter.ViewerId` is not bound from JSON); signed-in counts are not cached, so one user's filter result cannot reach another.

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

**As built (Phase 20, ADR-0018):** see §13. Audited: moderation decisions, case views and decisions, account views, suspensions and lifts, chain checks, and members' deletion requests, cancellations and "sign out everywhere". Not audited yet: contact reveals (counted in `messaging.contact_reveal`), role changes (made in Keycloak, whose admin events are not exported yet) and master data and configuration (no editing exists). Entries hold reason codes and notes, not before/after snapshots. The hash chain is checked on demand but its head is not yet anchored outside the database (K-139).

## 7. Privacy (PDPA, C-06)

Consent captured per purpose (marketing separate from service). Data export, correction and deletion are available in the app (C-10, ADR-0020); export and deletion need a sign-in within the last five minutes, and neither shows that a person was reported. Retention as in `DATABASE_DESIGN.md` §6 and ADR-0019. A DPO contact is required before launch (owner action). Legal review before Phase 23.

## 8. Mobile (MASVS L1)

Secure token storage; no secrets in the app bundle; certificate validation (no pinning in v1 — revisit at Phase 21); deep links validated against an allow-list; screenshots allowed (no sensitive data shown); release builds obfuscated.

**As built (Phase 04, `apps/mobile`):** no app data in cloud backup or device transfer; HTTPS only with system certificates (network security config, cleartext exceptions only in debug builds when needed); Flutter deep linking off until verified links (Phase 17); unknown routes never show the link; release builds signed only from `key.properties` or CI secrets; Gradle wrapper checksum pinned; design-system gallery only in debug and profile builds. Not yet: token storage (with sign-in), obfuscation, R8 and flavours (Phase 22, K-62).

**As built (Phase 10):** the API address comes from build settings (`SHWEEAIN_API_BASE_URL`); `http` only in debug builds, checked in Dart because Dart sockets do not follow the Android network security config (T-43). Release manifest has `INTERNET`; the debug-only network config allows cleartext to `10.0.2.2` and `localhost` only. Requests carry `Accept`, `Accept-Language` and `Content-Type` only; nothing is logged but a count of skipped results; error screens show fixed text, never server details. No automatic retries; paging cannot loop on its own (T-42). Responses are capped at 2 MiB (T-45). Listing IDs must be UUIDs before they reach a URL. Share sends text only (no address, no link). The detail page shows street and building only; the API still returns more (K-70, T-46).

**As built (Phase 12, sign-in):** authorization code with PKCE S256 through the system browser (`flutter_appauth`, Custom Tabs / ASWebAuthenticationSession), client `shweeain-mobile` (public), redirect `com.shweeain.app:/oauthredirect`, scopes `openid email` only. The issuer comes from `SHWEEAIN_AUTH_ISSUER`; `http` issuers are accepted in debug builds only (then AppAuth allows insecure connections). The refresh and ID tokens are kept in `flutter_secure_storage` (Android Keystore; iOS Keychain `first_unlock_this_device`; Android backups off); the access token stays in memory and is refreshed 30 s before expiry, one refresh at a time. The bearer token is attached only to requests whose resolved URL has the API's scheme, host, port and path; a 401 triggers one forced refresh and one retry. Sign-out forgets the tokens on the device first, then ends the Keycloak session in the browser; a session counter stops a refresh that was already running from bringing tokens back. Not yet: server-side refresh token revocation (RFC 7009, K-81) and verified App Links for the redirect (T-16).

## 9. Public website (Phase 19, ADR-0012)

**As built:** `apps/web` renders every page on the server; browsers never call the ShweEain APIs and the API address (`SHWEEAIN_API_URL`) stays on the server. No sign-in, cookies or personal data on the web yet (the BFF of §1 comes with web sign-in). Headers: per-request nonce Content-Security-Policy with `strict-dynamic`, no `unsafe-inline` or `unsafe-eval` in production, `object-src 'none'`, `frame-ancestors 'none'`, `base-uri`/`form-action 'self'`; `X-Frame-Options: DENY`, `nosniff`, `strict-origin-when-cross-origin`, a restrictive `Permissions-Policy`, no `X-Powered-By`, HSTS when the site address is https. API text is rendered by React only (no raw HTML); line colours are used only as SVG fills after a `#RRGGBB` check. Listing IDs must be UUIDs and other inputs are allow-listed before they reach an API URL; fetches use a timeout and refuse redirects. Indexing: `X-Robots-Tag: noindex, nofollow`, noindex metadata and a disallow-all robots.txt unless `SHWEEAIN_SITE_INDEXING=allow` and an https, non-local `SHWEEAIN_SITE_URL` (D-02); while robots.txt disallows everything, crawlers cannot read the noindex signals, so linked URLs could still appear URL-only, which is accepted while no domain exists. Removed and private listings answer 404 with noindex and are never in the sitemap (FR-WEB-03); the answer cache has a hard expiry and stores 404/410 (T-53). Photos (K-175) pass through `GET /photos/{id}/{thumb|medium|large}`: read without credentials, so only photos of live ads; `image/jpeg` only; the API headers are not passed on; browser caching at most five minutes; no copy on the web server. Open before indexing: K-85 (shared rate limit), K-89 (personal data in listing text), K-88 (location inference).

## 10. Ad wizard, photos and moderation (Phase 13, ADR-0013)

**Drafts.**
- A draft belongs to its advertiser. Another user's draft answers 404.
- Bodies are limited to 32 KB, and unknown fields and values are refused.
- Draft responses are `Cache-Control: no-store`, because they carry the decrypted unit number.

**Unit number** (FR-LST-12, K-30 closed).
- Normalised and encrypted with ASP.NET Data Protection (purpose `ShweEain.Listing.UnitNumber.v1`, application name `shweeain-core`), in its own column. It never enters the draft document, events, the search index, or public and moderation views, and is erased on account deletion.
- Outside Development and Testing, Core.Api refuses to start without `DataProtection:KeysPath`.
- A value that cannot be decrypted is logged without the value and is kept, not erased.
- The key ring is encrypted with an X.509 certificate (Phase 21, K-101); see §14.

**Photos.**
- Uploads go through the API: advertisers only, rate-limited per user, `Content-Length` checked before reading, and a Kestrel body limit set per request.
- Every image is decoded and re-encoded on the server, so stored files are plain JPEGs with no EXIF, GPS or other metadata, and the original is never stored.
- Decoding is bounded by pixel limits and a per-instance processing gate (T-59).
- Storage keys are built from server-side GUIDs, and the bucket is private.
- S3 credentials come only from user secrets or the environment. `http` stores are refused outside Development unless on the same machine.
- Photos are served by the API:
  - **Public** (`public, max-age`) only while an active, unexpired listing shows them.
  - **Owner:** always, `private, no-store`, `Vary: Authorization`.
  - **Moderators:** while a listing waiting for review shows them (private).
  - Every response carries `nosniff` and `Content-Security-Policy: default-src 'none'; sandbox`.
  - Variant names come from an exact list.
- Only a draft owner's own photos count as in use (T-62).

**Review and moderation.**
- `Listing:ReviewMode` holds risky listings: contact details, links or a unit number in the text, possible duplicates, and first listings.
- `/moderation/v1/listings` needs `listing.moderate` (the `moderator` realm role, never a default role). Moderators cannot decide on their own listings, and each decision is logged with the moderator ID.
- MFA, the admin client and the audit log come with Phase 20 (K-102, T-61).

**Room Wanted and roommate ads (Phase 15, ADR-0015).**
- Permissions: `wanted.use` (realm role `user`) for every request endpoint; `wanted.moderate` (role `moderator`) for `/moderation/v1/wanted`. Only `GET /wanted/v1/lifestyle-options` is anonymous (reference data).
- Answers never carry the poster's ID, name or a contact value, only the accepted channel names and a `mine` flag; responses are `no-store`; the website neither shows nor indexes requests.
- Owner commands find the ad by ID and owner together (404 otherwise). Matching is allowed only for the caller's own live listing, and an existing tenant's ad may link only the poster's own live listing.
- Bodies are read strictly (at most 32 KB; unknown fields and wrong types answer 400). Posting, editing, resuming, resubmitting and reposting need a verified email address and are refused while account deletion is pending.
- Text: screened like listing text (contact details, links, unit numbers) plus `Wanted:ReviewTerms` (protected attributes, T-15); invisible and control characters are refused (T-66). A moderator cannot decide their own ad; decisions are logged (event 1501), not yet audited (K-102).
- Limits: reads per user per minute (`WantedRateLimits:ReadsPerMinute`, also per IP for the anonymous list), the listing write and publish limits for changes, `Wanted:MaxOpenAds` under a per-owner advisory lock.
- The runtime role cannot TRUNCATE `wanted.wanted_ad` or write the migrations history (tested).

**Mobile.**
- Signed-in requests never follow redirects.
- The bearer token goes only to the configured API origin and path.
- Photos are compressed on the phone (image_picker) before upload.
- iOS shows photo-library and camera usage texts.

## 11. Saved searches, alerts and notifications (Phase 16, ADR-0016)

- Every saved-room, saved-search, inbox, preference and device route needs `alerts.use` and is scoped to the token subject; answers are `no-store`; per-user rate limits (wanted-matches has its own, lower limit).
- Saved-search bodies and notification bodies are strict JSON, at most 16 KB; names refuse control and invisible characters; filters pass the search validator.
- Alerts honour blocks in both directions and never announce a person's own listings (T-74).
- Push tokens must match the FCM alphabet (20–512 characters). Pushes carry IDs and a public listing title only; the saved search's own name never reaches the lock screen (T-72).
- Push dispatch claims, sends and settles in separate steps, so a retry never sends twice (T-77). FCM answers delete a device only when FCM names the token (`UNREGISTERED`, or `INVALID_ARGUMENT` about the token).
- The FCM service-account key is a file outside the repository, read from `Push:Fcm:CredentialsFile`; the token endpoint is pinned. `Push:Enabled` is false until the owner creates the Firebase project (K-122).
- Account deletion: Search removes saved rooms, searches, deliveries and unsent alerts; Core stops pushes on the request, then removes inbox, preferences and devices; late events for a deleted account are not recorded (T-76). Published outbox rows are a known gap (K-127).
- On the phone, per-account state (saved searches, inbox, preferences) is rebuilt on every sign-out and sign-in.

## 12. Messaging, contact reveal and sharing (Phase 17, ADR-0017)

- Every `/messaging/v1` route and the hub need `messaging.use` and act for the token subject only; a conversation that is not the caller's answers 404 like an unknown one (T-79). Answers are `no-store`; bodies strict JSON, at most 32 KiB; per-user limits for reads, sends, other writes and reveals.
- The hub accepts WebSockets only (no negotiation, no long polling), with the token in the `Authorization` header, never in the URL; connections close when the token expires; clients cannot invoke hub methods; frames are capped (`Messaging:HubMaxReceiveBytes`). The app uses `wss` whenever the API is `https`.
- Message text is validated in the domain (T-81). Events and pushes carry IDs only (T-82).
- Abuse: verified email and a daily limit to start; chat only where offered; blocks both ways on start and send; report with copied evidence and optional block (T-08). Moderation of reports comes with Phase 20 (K-130).
- Contact reveal returns only verified, consented channels the listing offers, one listing per call, with daily and per-minute limits; values are never logged or stored by Messaging (T-80). The app fetches them only after the person taps.
- Account deletion: closing accounts cannot start or send; deletion removes conversations, messages, reveals and own reports (T-83).
- Sharing carries only the public website link, title, price and basis (never the address); the QR code holds the same link. Android App Links open listing pages only (T-16, K-84, K-132).
- On the phone, conversations, unread counts and threads are rebuilt on every sign-out and sign-in, and the live connection closes with the account.

## 13. Administration and moderation (Phase 20, ADR-0018)

- **Two kinds of token.** Administrative roles count only on access tokens with `azp` = `shweeain-admin` and `acr` = `mfa`, and those tokens keep only administrative roles; every other token loses them (`AcceptedRoles`). Mobile tokens are also scope-mapped to `user` only, so a stolen app token or password-only session never moderates (closes K-102, T-61).
- **MFA.** The `shweeain-admin` client's browser flow asks for the password and a TOTP code at every sign-in (LoA 1 and 2, maximum age 0). The first sign-in enrols the authenticator app, so whoever signs in first with only the password enrols it: staff roles must be granted only after the person has enrolled under supervision (onboarding procedure, K-138, T-87). Staff who set up a code are also asked for it in the apps.
- **The admin API is not public.** `/admin/v1` is served by Core.Api and not routed by the gateway; the portal calls Core.Api on the internal network. Responses are `no-store`; per-administrator limits (`Admin:RequestsPerMinute`, chain checks `Admin:AuditVerifiesPerMinute`); request bodies refuse unknown fields. An administrator whose own account is suspended is refused at once (`admin.actor_suspended`).
- **Least privilege.** support: read cases, evidence and accounts; moderator: also decide ads and cases; admin: also suspend and read the audit log; super_admin: also suspend or lift staff. Nobody decides their own ad, a case about themselves or a case they reported, suspends or lifts themselves, or suspends a super admin through the portal (that needs the Keycloak console).
- **Suspension** disables the Keycloak user and ends its sessions, marks the profile suspended (member ports refuse posting, messaging, reports and alerts at once), pauses listings and closes requests. The remaining access token lapses within 5 minutes; writes that do not go through a member port (profile settings, drafts, photo uploads, advertiser code requests) still work in that window (K-140). Lifting re-enables the Keycloak user even if it had been disabled for another reason (K-140).
- **Privacy.** Moderators see conversation report evidence (the copied messages) only inside a case; opening a case is audited. Notices to advertisers carry the reason code, never the moderator's note. Reports keep the reporter's ID until that account is deleted. Cases and suspensions are erased two years after they end; audit entries stay (K-163).
- **Admin portal** (`apps/admin`): server-side session, tokens never in the browser, CSRF token and Origin check on every POST, strict CSP, user text bidi-isolated; sign-in sends `prompt=login` and `max_age=0` and requires `acr=mfa` and a fresh `auth_time` in the ID token; correlation IDs generated by the portal; `ADMIN_PUBLIC_URL` required in production; in-memory sessions (single instance, K-137); remaining hardening K-148.
- **Service account.** `shweeain-account-admin` now also reads users' realm roles and enables or disables users. After `limit-account-admin.sh` it cannot give roles or change anybody in the group `staff-accounts`; `add-staff.sh` puts people there before they get a role, `remove-staff.sh` takes role and group away (T-90, K-141). A super admin's suspension of a staff member closes the portal at once; ending the sign-in needs `remove-staff.sh`.

## 14. Hardening (Phase 21)

**Staff sign-in** (realm file, ADR-0018).
- Every administrative role contains the marker role `staff`; the flows test for it. It grants nothing in the API.
- All clients: staff without an authenticator app are refused after the password, also with an open session, an identity provider or `kc_action`. Staff with one enter the code at every sign-in. The refusal never offers set-up.
- Forgot password works for members only and never touches a one-time code. Staff are refused after opening the link, so the form does not reveal who is staff.
- Set-up: a super administrator sends "Configure OTP" from the Keycloak admin console (link valid 1 hour); the person opens it while supervised.

**Broker.** `shweeain_core` and `shweeain_search_indexer` publish only their own events and read only their own queues; the administrator account is for the management UI. Retries use `<queue>.requeue`; nobody may write to the default exchange.

**Database.** Search.Api uses `shweeain_search_api`: SELECT on the read model without the listings' postal codes, and write access only to saved rooms and searches. A migration that adds a column to `search.room_listing_index` must grant it.

**Unit-number keys.** `DataProtection:Certificate:Path`, `:Password` (secret) and `:PreviousPaths` (rotation, same password). Required outside Development and Testing.

**Location.** Search stores the centre of a 150 m grid cell, never the building point (MRT_SEARCH_DESIGN §9).

**Admin portal.** ID token never in a URL, single-use login transactions, limits per address on sign-in, back-channel logout (not rate-limited: a refused logout would leave a suspended person signed in; allow only Keycloak to reach it in production, over https).
