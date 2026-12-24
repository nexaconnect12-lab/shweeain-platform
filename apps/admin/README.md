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
pwsh ../../scripts/setup-admin-portal.ps1   # writes .env.local; copies the client secret from infrastructure/docker/.env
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
| `ADMIN_LOGIN_TTL_MINUTES` | `10` | Time to finish a sign-in (1–30): login cookie lifetime and server-side record. |
| `ADMIN_LOGIN_MAX_PENDING` | `1000` | Most sign-ins waiting for their callback (10–100000); beyond it the oldest is dropped. |
| `ADMIN_AUTH_RATE_LIMIT_PER_MINUTE` | `30` | Requests per minute to each `/auth/*` route from one client address (1–10000). |
| `ADMIN_TRUSTED_PROXY_HOPS` | `0` | Reverse proxies in front of the portal that append to `X-Forwarded-For` (0–5). 0: only the TCP peer address counts. |
| `ADMIN_OIDC_FAILURE_CACHE_SECONDS` | `15` | After a failed discovery request, further ones fail at once for this long (0–300). |
| `ADMIN_BACKCHANNEL_MAX_AGE_SECONDS` | `120` | Oldest back-channel logout token accepted, by `iat` (10–600). |

## Security model

- **Sign-in:** authorization code + PKCE (S256) with the client secret (HTTP Basic), `acr_values=mfa`, `prompt=login`.
  State, nonce and the PKCE verifier are kept in a 10-minute (`ADMIN_LOGIN_TTL_MINUTES`), AES-256-GCM encrypted,
  HttpOnly, SameSite=Lax cookie. **Single use:** the server also records the SHA-256 of each state (bounded by
  `ADMIN_LOGIN_MAX_PENDING` and the TTL) and removes it at the first callback, so a replayed callback (same cookie,
  state and code) is refused before the token endpoint is called.
- **Login cookie path:** the cookie keeps `Path=/` although only `/auth/callback` reads it. On https it has the
  `__Host-` prefix, which requires `Path=/`; dropping the prefix for `Path=/auth/callback` would let a sibling
  subdomain plant or overwrite the cookie (login CSRF, or breaking a sign-in in progress). The prefix is worth more:
  the cookie is sealed, HttpOnly, short-lived, single use on the server and cleared by the callback.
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
- **Photos:** `GET /photos/{id}/{medium|large}` reads a photo from Core.Api with the session's token, because the browser
  has none. It needs a session with `listing.moderate`; Core.Api still decides (live ads, or ads waiting for review).
  Only `image/jpeg` is passed on, with the portal's own headers and `no-store`. `next/image` is not used: its optimiser
  would fetch without the session and cache photos that are not public.
- **Headers:** per-request nonce CSP (no inline scripts, `frame-ancestors 'none'`, `base-uri 'none'`, `form-action 'self'`
  plus the Keycloak origin, which the sign-out form posts to), `Cache-Control: no-store`, `X-Robots-Tag: noindex, nofollow`,
  `Referrer-Policy: no-referrer`, `nosniff`, `X-Frame-Options: DENY`, HSTS on https, no `X-Powered-By`.
- **API calls:** `Authorization: Bearer` and an `X-Correlation-Id` (passed through when valid, otherwise new). A 401 ends
  the session. Problem details are shown as readable messages by `code`.
- **Sign-out:** POST with the CSRF token; the server session ends first. The portal then checks that Keycloak answers
  (a fresh discovery request, 3 s timeout) and returns a page whose form the browser POSTs to the end-session endpoint
  with `id_token_hint`, `client_id` and `post_logout_redirect_uri`: the ID token is never in a URL, a log or the history.
  `/signout.js` (loaded with the CSP nonce; no inline script) submits the form at once; without JavaScript the person
  presses "Finish signing out". When Keycloak does not answer, only the portal session ends and `/signed-out?idp=unreachable`
  says the provider session may still be active (the log has the reason code only).
- **Back-channel logout:** `POST /auth/backchannel-logout` (OpenID Connect Back-Channel Logout 1.0). The logout token
  must have a valid RS256 signature from the realm's keys, `iss`, `aud` = the client (`azp` too when present), an `iat`
  no older than `ADMIN_BACKCHANNEL_MAX_AGE_SECONDS`, the back-channel logout event, no `nonce`, a `jti` (accepted once)
  and a `sid` or `sub`. Every portal session of that Keycloak session (`sid`, from the ID token) or user ends at once,
  so disabling or suspending a staff account ends their portal session without waiting for the next refresh.
  Needs the Keycloak client setting below.
- **Rate limit:** each `/auth/*` route allows `ADMIN_AUTH_RATE_LIMIT_PER_MINUTE` requests per client address and minute
  (429 with `Retry-After`). The address is the TCP peer (recorded by `src/instrumentation.ts` in a header that clients
  cannot set, because Next.js does not give route handlers the socket); `X-Forwarded-For` counts only with
  `ADMIN_TRUSTED_PROXY_HOPS` > 0, and then only the entry written by the outermost trusted proxy. IPv6 addresses count
  by /64. A failed discovery request is remembered for `ADMIN_OIDC_FAILURE_CACHE_SECONDS`, so during an outage sign-in
  fails at once instead of every request waiting for the 10 s timeout.
- **No prefetch:** links are plain anchors. A prefetch would call the API for pages nobody opened (and Core.Api records
  views of accounts and cases in the audit log).
- Controls are hidden when `GET /admin/v1/me` lacks the permission; the API enforces permissions anyway.

## Keycloak client settings for back-channel logout

On the `shweeain-admin` client (admin console: Clients → shweeain-admin → Settings → Logout settings, or the realm
JSON `attributes`):

| Setting | Value |
|---|---|
| Front channel logout | Off (`frontchannelLogout: false`) |
| Backchannel logout URL (`backchannel.logout.url`) | `${ADMIN_PUBLIC_URL}/auth/backchannel-logout`, reachable from Keycloak (local Compose: `http://host.docker.internal:3001/auth/backchannel-logout`, because `localhost` inside the container is Keycloak itself) |
| Backchannel logout session required (`backchannel.logout.session.required`) | On (`"true"`): the token carries `sid` |
| Backchannel logout revoke offline sessions (`backchannel.logout.revoke.offline.tokens`) | Off (`"false"`) |

## Limitations

- **In-memory sessions: single instance only.** A restart signs everyone out, and several instances would each have
  their own sessions (a shared store, for example Redis, is needed before scaling out). The sealing key for the
  sign-in cookie, the single-use sign-in records, the `/auth` rate limit and the back-channel replay guard are also
  per process.
- The peer address for the rate limit comes from a hook on Node's `http.Server` (plain http, as `next start` serves).
  Without it (another server or adapter) every client without a trusted proxy shares one limit.
- The reachability check at sign-out is best effort: Keycloak may answer the portal and still fail for the browser (or
  the other way round).
- English only (all text is in `src/lib/strings.ts`, ready for translation). Photos are not shown (photo URLs need the
  API's access control; the count is shown).
- Not yet run against the real Keycloak realm and Core.Api; the end-to-end tests use the mocks.

## Tests

```powershell
npm run lint
npm run typecheck
npm test          # Vitest: PKCE/state/nonce, sealing, token validation, OIDC client (sign-out form, discovery failure cache,
                  # logout tokens), session store, single-use sign-in, rate limit and peer address, CSRF, API errors,
                  # config, and the action route handlers' form-to-body checks
npm run build
npm run e2e       # Playwright against the build, tests/mock-oidc and tests/fake-api (ports 3201, 5198, 5197)
```

The e2e suite covers sign-in (PKCE, `acr_values`), refusal without `acr=mfa`, no admin access, a suspended
administrator, forged state, a replayed callback, the `/auth` rate limit, security headers, CSRF and origin refusals,
sign-out (POSTed ID token hint; provider unreachable), back-channel logout, the moderation, report, suspension and audit
flow, the API refusals the fake API models (paused removal, audit paging, own case, enforcement failure, stale cursor,
note codes), and axe (WCAG 2.2 AA) checks on the main pages.
