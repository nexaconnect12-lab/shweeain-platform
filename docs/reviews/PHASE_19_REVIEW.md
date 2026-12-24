# Phase 19 Review — Public Website and SEO

Date: 2026-12-20 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only), run on the uncommitted
Phase 19 changes · Fixes applied by the implementing session the same day.

Neither review found XSS, SSRF, open-redirect or cache-key poisoning issues. Both found the same two highs. The code
review found 2 high, 5 medium and 6 low findings plus nits; the security review found 2 high, 4 medium and 8 low.
Every finding is fixed or tracked in KNOWN_ISSUES. The two blockers for turning indexing on (K-85, K-89) do not
affect the site as delivered, which is noindex everywhere.

## High

| ID | Finding | Outcome |
|---|---|---|
| CR-H1 / SR-H1 | Next.js 16 `force-cache` fetches still cache under `force-dynamic`, serve the stale copy while revalidating, and store only 200s, so a listing removed after one view kept being served as an indexable page (FR-WEB-03). Tests ran with caching off | **Fixed.** Fetches are `no-store`; API answers go through an own in-memory cache with a hard expiry and an entry limit that also stores 404/410 (`src/lib/cache.ts`). Unit tests; the indexable Playwright server runs with caching on and a test removes a cached listing and expects 404 after the cache time (T-53) |
| CR-H2 / SR-H2 | All server-side calls share one per-IP rate limit (also with app users behind the gateway): a crawl or unique query strings rate-limit everyone, and a rate-limited MRT page was an indexable 200 with an error notice | **Mitigated, tracked as a blocker for indexing (K-85).** Rate-limited or failed MRT pages now answer 5xx; robots.txt (when indexable) keeps crawlers out of result pages; pager links `nofollow`; cursors limited to 1,024 characters; sitemap page numbers past the end refused from the cached first page; bounded cache. Open: forwarded client IP or a service partition before indexing |

## Medium

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 | Prices shown without a basis, with the period ignored, or with an unreadable amount (the app drops such items, K-75) | **Fixed.** `src/lib/price.ts`: results without a monthly price and known basis are left out; such a listing page is a server error. Unit and Playwright tests |
| CR-M2 / SR-L4 | A sitemap file could exceed 50,000 URLs (two per listing) within the allowed `SitemapPageSize` | **Fixed.** Range capped at 25,000; invalid dates no longer cause a 500 |
| CR-M3 / SR-M1 | Visitors could grow the on-disk fetch cache without limit through query strings | **Fixed** by the bounded in-memory cache (500 entries by default, `SHWEEAIN_CACHE_ENTRIES`) |
| CR-M4 | MRT slugs depend on the current open stations; the ID fallback was not collision-checked | Fallback **fixed** (checked, unit test). Stable stored slugs tracked as K-90 |
| CR-M5 | Missing tests: failure statuses, rate-limited station page, caching, sitemap paging, closed stations, Flutter run | **Fixed.** Playwright: API failure and unshowable price give 500, rate-limited station page 500; `SitemapServiceTests`; integration test with a closed and a future station; Flutter 192/192 run; repository checks run |
| SR-M2 | Sitemap API public through the gateway, uncached, OFFSET paging; Core listing detail has no anonymous rate limit (bulk listing) | Tracked (K-87, T-55). The IDs are public through search anyway |
| SR-M3 | Location inference through point and postal filters and exact station distances | Tracked (K-88, T-56); predates Phase 19 |
| SR-M4 | Personal data in listing text copied into search engines once indexable | Tracked as a blocker for indexing (K-89, T-57) |

## Low and nits

| ID | Finding | Outcome |
|---|---|---|
| CR-L1 | Unknown advertiser type shown as "Agent" | **Fixed** (not stated); `Object.hasOwn` in label lookups |
| CR-L2 | Listing pages did not check the country | **Fixed** (other markets 404) |
| CR-L3 | Sitemap index downloads page 0 to count pages | Accepted: the answer is cached and reused for the first listings file |
| CR-L4 | The search form dropped multi-value filters and filters it has no field for | **Fixed** (hidden fields for extra arrangements and types, room types, cooking, move-in) |
| CR-L5 | Docs not yet updated | **Fixed** (this phase's documentation update) |
| CR-L6 | `isLocalHost` narrow | Accepted: indexing also needs the explicit `allow` |
| SR-L1 | Removed listings 404 not 410 | Tracked (K-86); a 410 would cost a second API call per view |
| SR-L2 | Prefetch requests skipped the proxy (no CSP / X-Robots-Tag) | **Fixed** (matcher covers them) |
| SR-L3 | `/` redirect built from the Host header | Verified: Next.js sends a relative `Location` for same-origin redirects (`/en?x=1`, checked with a request) |
| SR-L5 | Rate-limited MRT page indexable | **Fixed** (see CR-H2) |
| SR-L6 | robots.txt disallow-all hides the noindex signals before launch | Accepted while no domain exists; noted in SECURITY_ARCHITECTURE §9 |
| SR-L7 | Supply chain: no npm Dependabot, actions by tag, no audit | Dependabot npm **added**; rest tracked (K-91, K-73) |
| SR-L8 | HSTS without `includeSubDomains`, no CSP reporting | Accepted (domain not chosen) |
| Nits | Sitemap endpoint lives in `TransitEndpoints.cs`; hardcoded timeout and page size; O(n²) slug lookup; empty station pages indexable | Accepted for now |

## Results after fixes

.NET 565/565 (build 0 warnings); web ESLint and TypeScript clean, Vitest 50/50, Playwright 41/41 (twice);
Flutter 192/192; repository checks pass. CI not run (K-08).
