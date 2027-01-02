# ShweEain public website (`apps/web`)

Phase 19: the public, anonymous website: search, listing pages, MRT landing pages, sitemap and robots.txt, in
Myanmar (`/my/...`, first) and English (`/en/...`). Next.js 16 (App Router), React 19, TypeScript; every page is
rendered on the server and works without JavaScript. There is no sign-in on the web yet (a BFF comes later).

## Run locally

Needs Node 24 and the ShweEain services behind the gateway (see the root README), or the fake API.

```powershell
cd apps/web
npm ci
Copy-Item .env.example .env.local   # then adjust; placeholders only
npm run build
npm run start                        # http://localhost:3000
```

`npm run dev` works too (the CSP then allows `eval`, which React needs in development only).

Without the .NET services, use the synthetic fake API: `npm run fake-api` (port 5199) and set
`SHWEEAIN_API_URL=http://127.0.0.1:5199`.

## Configuration

All settings are environment variables read on the server at request time (see `.env.example`):

| Variable | Default | Meaning |
|---|---|---|
| `SHWEEAIN_API_URL` | none | Gateway address. Server-side only. Missing: pages show "not connected". |
| `SHWEEAIN_SITE_URL` | `http://localhost:3000` | Public address for canonical links, hreflang and sitemaps. |
| `SHWEEAIN_SITE_INDEXING` | `deny` | `allow` permits indexing, and only with an https, non-local site address. Otherwise every response says `noindex` and robots.txt lets in only the preview readers of social media (D-02). |
| `SHWEEAIN_COUNTRY` | `SG` | Market. |
| `SHWEEAIN_CACHE_SECONDS` | `60` | Server-side cache for search, listing and sitemap answers. |
| `SHWEEAIN_TRUSTED_PROXY_HOPS` | `0` | Reverse proxies in front of the site that add to `X-Forwarded-For` (0–5). With at least 1, the API's limits count each visitor (K-85); 0: all visitors count as one. |
| `SHWEEAIN_PAGES_PER_MINUTE` | `120` | Pages one visitor may open in a minute; more get 429 and a short text (`src/lib/limit.ts`). Counted per IPv4 address or IPv6 /64 network, in the memory of this process. Needs `SHWEEAIN_TRUSTED_PROXY_HOPS`; `0`: no limit. |
| `SHWEEAIN_BACKGROUND_PER_MINUTE` | `600` | The same for photos and requests a page makes by itself. |
| `SHWEEAIN_DIRECTORY_CACHE_SECONDS` | `3600` | Cache for station and line lists. |
| `SHWEEAIN_POSTAL_CACHE_SECONDS` | `86400` | Cache for the points of postal codes. |
| `SHWEEAIN_STATION_PAGE_DISTANCE_M` | `1000` | Search distance on MRT pages (one of the search distances). |
| `SHWEEAIN_PRIVACY_CONTACT` | none | E-mail address on the account deletion page; required before release (K-169). |
| `SHWEEAIN_OPERATOR_NAME` | none | Who runs the site, shown in the privacy notice. Without it and the contact, `/{lang}/privacy` and `/{lang}/terms` answer 404 and nothing links to them. |
| `SHWEEAIN_DELETION_GRACE_DAYS`, `SHWEEAIN_DELETION_MAX_DAYS` | `14`, `30` | Periods on that page; must match Core.Api (`Profile:DeletionGraceDays`, `Profile:DeletionHoldMaxDays`). |
| `SHWEEAIN_ANDROID_PACKAGE`, `SHWEEAIN_ANDROID_CERT_SHA256`, `SHWEEAIN_APPLE_APP_ID` | none | App-link association files (`/.well-known/...`); 404 until set (K-84). |

## Pages

| Path | Indexed (when the site is indexable) |
|---|---|
| `/` | Redirects to `/my` or `/en` from `Accept-Language` (Myanmar when neither is asked for). |
| `/{lang}` | Yes. Search bar, newest rooms and interchange stations. |
| `/{lang}/search?station=…&distance=…&basis=…&min=…&max=…&arrangement=…&type=…&room=…&cooking=…&amenity=…&area=…&noAgentFee=1&moveIn=…&sort=…&cursor=…` | No (`noindex, follow`). All parameters: API_DESIGN §8.2. `place=` comes from the search bar only: the page finds out whether it is a station, area, postal code or words (`src/lib/place.ts`) and redirects to that search. |
| `/{lang}/listings/{id}` | Yes. Removed, rented, expired, hidden and unknown listings answer 404 with `noindex` (FR-WEB-03). |
| `/{lang}/mrt`, `/{lang}/mrt/{slug}` | Yes. The slug comes from the English station name (`-{code}` added when names repeat). |
| `/{lang}/account-deletion`, `/{lang}/privacy`, `/{lang}/terms` | Yes. |
| `/{lang}/feedback` | Yes. The form goes to `/feedback/send`, which passes it on to the API. Exists only with a privacy notice. |
| `/photos/{id}/{thumb\|medium\|large\|card}` | Photos of live ads only (see below); `card` is `medium` as WebP, for the room cards; `noindex` until the site is indexable. |
| `/previews/{lang}/{id}.jpg`, `/previews/{lang}/site.jpg` | The picture for shared links (1200 x 630), of live ads only; `src/lib/preview.ts`. |
| `/robots.txt`, `/sitemap.xml`, `/sitemaps/pages.xml`, `/sitemaps/listings-{n}.xml` | Sitemaps list only what search shows, both languages with hreflang. |

Security: a per-request nonce Content-Security-Policy (no inline scripts or styles), `X-Frame-Options: DENY`,
`nosniff`, a strict referrer policy, HSTS on https, and no `X-Powered-By`. Line colours from the API are drawn
as SVG fills only after a `#RRGGBB` check.

Photos are read from the API by this server, without any credentials, so only photos of live ads are answered; the API
address stays private and the CSP keeps `img-src 'self'`. Only `image/jpeg` is passed on. Browsers may keep a photo for at
most five minutes, and nothing is stored on this server (`next/image` is not used and `/_next/image` answers 404: its optimiser would keep copies after
an ad is removed). Every photo a browser asks for is therefore one API request. Result cards and the ad page show
the photos in a strip to swipe through (`PhotoStrip.tsx`); on a card only the cover is fetched until somebody touches it. On the ad
page an icon enlarges a photo in a window over the page; without JavaScript the icon is a link to the larger photo. Swiping works
without JavaScript; the arrows for a mouse and the position ("2 / 5") need it.

## Strings

`src/i18n/shared.ts` is copied from the app's ARB files and checked against them by a unit test. The website's own
strings are in `src/i18n/dictionary.ts`. The Myanmar text is a draft for native-speaker review (K-61, D-20).

## Tests

```powershell
npm run lint
npm run typecheck
npm test                          # Vitest unit tests
npm run build
npx playwright install chromium   # once
npm run e2e                       # Playwright against the fake API: desktop and phone sizes, axe checks
```
