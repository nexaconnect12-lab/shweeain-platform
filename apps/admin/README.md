# ShweEain admin portal (`apps/admin`)

Phase 20 (ADR-0018, "Separate admin app"): the staff portal for listing and Room Wanted moderation, report cases,
account look-up and suspension, and the audit log. Next.js 16 (App Router), React 19, TypeScript strict. Every page
is rendered on the server and works without JavaScript; actions are plain HTML form POSTs.

The portal is a **backend for frontend (BFF)**: it signs staff in with OpenID Connect, keeps their tokens in server
memory, and calls the Core.Api admin API (`/admin/v1/...`) itself. The browser holds only an opaque session cookie.

## Run locally

Needs Node 24, the local stack (Keycloak and PostgreSQL from `infrastructure/docker`) and Core.Api.

```powershell
cd apps/admin
npm ci
Copy-Item .env.example .env.local   # set ADMIN_OIDC_CLIENT_SECRET to the realm's admin client secret
npm run build
npm run start                        # http://localhost:3001
```

`npm run dev` works too (port 3001; the CSP then allows `eval`, which React needs in development only).

Signing in needs a Keycloak user with an administrative role on the `shweeain-admin` client (`moderator`, `support`,
`admin` or `super_admin`) and a TOTP authenticator: Keycloak asks for the password and a one-time code.

Without Keycloak or Core.Api, use the mocks from the end-to-end tests: `npm run mock-oidc` (port 5198, approves at
once, synthetic users) and `npm run fake-api` (port 5197, synthetic data), with `ADMIN_OIDC_ISSUER=http://127.0.0.1:5198/realms/shweeain`,
`ADMIN_OIDC_CLIENT_SECRET=e2e-synthetic-secret`, `ADMIN_API_BASE_URL=http://127.0.0.1:5197` and
`MOCK_OIDC_PORTAL_URL=http://localhost:3001` for the mock.

## Configuration

Environment variables, read on the server only (see `.env.example`). The configuration is checked at start-up:
anything missing or unsafe stops the server, and the proxy refuses every request (fail closed).

| Variable | Default | Meaning |
|---|---|---|
| `ADMIN_OIDC_ISSUER` | required | Keycloak realm URL; must match the discovery document's `issuer`. https except for localhost. |
| `ADMIN_OIDC_CLIENT_ID` | `shweeain-admin` | Confidential client. |
| `ADMIN_OIDC_CLIENT_SECRET` | required | Client secret; `CHANGE_ME` is refused. Never logged. |
| `ADMIN_OIDC_API_AUDIENCE` | `shweeain-api` | Audience the access token must carry. |
| `ADMIN_OIDC_REQUIRED_ACR` | `mfa` | `acr` the access token must carry. |
| `ADMIN_PUBLIC_URL` | `http://localhost:3001` | Portal origin; redirect and post-sign-out URIs are derived from it. https except for localhost. |
| `ADMIN_API_BASE_URL` | required | Core.Api base URL (not the gateway, which does not route `/admin`). |
| `ADMIN_SESSION_IDLE_MINUTES` | `30` | Idle timeout (1–480). |
| `ADMIN_SESSION_MAX_HOURS` | `8` | Absolute session lifetime (1–24). |

## Security model

- **Sign-in:** authorization code + PKCE (S256) with the client secret (HTTP Basic), `acr_values=mfa`, `prompt=login`.
  State, nonce and the PKCE verifier are kept in a 10-minute, AES-256-GCM encrypted, HttpOnly, SameSite=Lax cookie.
- **Token validation:** on sign-in and every refresh, both tokens are checked: RS256 signature with the issuer's keys
  (JWKS from discovery, refetched for unknown key IDs at most every 30 s), `iss`, ID token `aud`/`azp` = the client,
  access token `azp` = the client and `aud` contains the API audience, `exp`/`iat`/`nbf` (30 s skew), the nonce, the
  same `sub` in both, and **access token `acr` = `mfa`**. Anything else is refused (`/sign-in-failed`).
- **Session:** a random 256-bit ID in an HttpOnly, SameSite=Strict, Path=/ cookie (`__Host-` prefix and Secure on https);
  the store keeps only its SHA-256. Access tokens are refreshed within 60 s of expiry (one refresh at a time); a failed
  refresh ends the session. Idle and absolute limits are enforced on every request; a refresh never extends the limit.
  A new session ID at every sign-in. After the callback, a small page with a meta refresh continues to the portal, so
  the Strict cookie is sent (a redirect chain started at another site would not send it).
- **Actions:** POST only, with a CSRF token tied to the session (hidden field, constant-time compare) and an origin
  check (`Origin` must equal the portal origin; because of `Referrer-Policy: no-referrer` browsers send `Origin: null`
  on the portal's own forms, which is accepted only together with the browser-set `Sec-Fetch-Site: same-origin`).
  Form bodies are limited to 16 KB and need `Content-Length`. Reason, outcome and note are checked before the API call.
- **Headers:** per-request nonce CSP (no inline scripts, `frame-ancestors 'none'`, `base-uri 'none'`, `form-action 'self'`
  plus the Keycloak origin, which the sign-out redirect needs), `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow`,
  `Referrer-Policy: no-referrer`, `nosniff`, `X-Frame-Options: DENY`, HSTS on https, no `X-Powered-By`.
- **API calls:** `Authorization: Bearer` and an `X-Correlation-Id` (passed through when valid, otherwise new). A 401 ends
  the session. Problem details are shown as readable messages by `code`.
- **Sign-out:** POST with the CSRF token; the server session ends first, then Keycloak's end-session endpoint with
  `id_token_hint` (the ID token appears in that redirect URL, as the specification requires).
- **No prefetch:** links are plain anchors. A prefetch would call the API for pages nobody opened (and Core.Api records
  views of accounts and cases in the audit log).
- Controls are hidden when `GET /admin/v1/me` lacks the permission; the API enforces permissions anyway.

## Limitations

- **In-memory sessions: single instance only.** A restart signs everyone out, and several instances would each have
  their own sessions (a shared store, for example Redis, is needed before scaling out). The sealing key for the
  sign-in cookie is also per process.
- English only (all text is in `src/lib/strings.ts`, ready for translation). Photos are not shown (photo URLs need the
  API's access control; the count is shown).
- Not yet run against the real Keycloak realm and Core.Api; the end-to-end tests use the mocks.

## Tests

```powershell
npm run lint
npm run typecheck
npm test          # Vitest: PKCE/state/nonce, sealing, token validation, OIDC client, session store, CSRF, API errors, config
npm run build
npm run e2e       # Playwright against the build, tests/mock-oidc and tests/fake-api (ports 3201, 5198, 5197)
```

The e2e suite covers sign-in (PKCE, `acr_values`), refusal without `acr=mfa`, no admin access, a suspended
administrator, forged state, security headers, CSRF and origin refusals, sign-out, the moderation, report, suspension
and audit flow, and axe (WCAG 2.2 AA) checks on the main pages.
