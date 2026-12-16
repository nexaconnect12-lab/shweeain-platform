# Competitor Feature Matrix

Review date: **2026-12-16**. Method: automated fetch of public, unauthenticated pages only. Nothing was checked behind sign-in, and no competitor content, listings or personal data were copied.

**Verification status key:** `Verified-Public` = seen on a public page during this review · `Verified-Store` = stated in an official app-store description · `Pending-Manual` = needs a manual or signed-in review · `Not-Observed` = not seen in the public pages reviewed.

## Sources

| ID | Source | Accessed |
|---|---|---|
| S1 | https://www.shwerooms.com/ (home page) | 2026-12-16 |
| S2 | https://www.propertyguru.com.sg/ (home page) | 2026-12-16 |
| S3 | PropertyGuru Singapore iOS App Store listing (id482524585), v2026.11.11 | 2026-12-16 (cached copy dated 2026-11-16) |
| S4 | 99.co "Home Finder" article (a reference competitor for commute search) | 2026-12-16 |
| S5 | Apple Human Interface Guidelines, used as a design reference (not fetched in this session; reviewed from general knowledge) | Pending-Manual |

## A. ShweRooms (primary business competitor)

| # | Competitor feature | Observed behaviour | ShweEain equivalent | Improvement | Priority | Acceptance criteria (summary) | Status | Src |
|---|---|---|---|---|---|---|---|---|
| A1 | Room for-rent listings | Title, optional thumbnail, text excerpt, "Recommended" badge, posted date, "view" button. Price, MRT, utilities and HDB registration mostly sit in **free text** | Structured room listing card | Every searchable attribute is a structured field. The card shows price with its pricing basis, nearest MRT with distance, occupancy, cooking rule and available date | P0 | The card renders 8 or more structured attributes, and no filter depends on the description text | Verified-Public | S1 |
| A2 | MRT line selector | Lists EW, NS, NE, CC, DT lines plus BP, Punggol and Sengkang LRT | Multi-station, multi-line MRT search | Select many stations across lines, line colours, whole-line selection, interchanges, distance radius, nearest station shown, deduplication | P0 | Search test scenarios 2–5 and 22 pass | Verified-Public (selector). Station-level behaviour: Pending-Manual | S1 |
| A3 | Advanced search | Button present. Filters not visible on the home page | Advanced filter sheet | Price basis, deposit, occupancy, cooking, availability, amenities, advertiser type, live result count | P0 | All filters in SEARCH_FILTER_SPECIFICATION implemented with tests | Pending-Manual | S1 |
| A4 | Map / MRT map | Map and MRT map pages exist | Map search with clustering and viewport query | Viewport search, clustering, toggle between list and map | P1 | Map shows only listings that match the active filters. Clusters stay correct at all zoom levels | Verified-Public (exists). Behaviour: Pending-Manual | S1 |
| A5 | Post an ad | Menu link. Form not visible without signing in | Guided 23-step wizard with progressive disclosure | Draft autosave, postal-code lookup, automatic MRT calculation, templates, photo handling, preview, duplicate check | P0 | Median time to publish ≤ 2 min in a usability test | Pending-Manual | S1 |
| A6 | Reposting / bumping | Not observed | One-step repost | Price and availability confirmation, cooldown, no duplicate active ads, history kept | P0 | Repost needs 3 or fewer interactions after confirmation. Duplicate prevention test passes | Not-Observed | — |
| A7 | Rooms for sale | Rooms → For sale | Out of MVP | Future property-sales module | Future | — | Verified-Public | S1 |
| A8 | Login | Email and password box in the sidebar. No registration link visible | Keycloak OIDC with PKCE, social sign-in, MFA for admins | Secure token handling, account deletion | P0 | Auth acceptance tests pass | Verified-Public | S1 |
| A9 | Bilingual UI | Mixes Burmese and English. Some Burmese text on the page did not render as standard Myanmar Unicode in the fetch (possibly legacy Zawgyi encoding) | Full `my`/`en` localisation using **Myanmar Unicode only** | Language switch, localised validation messages and notifications. Optional Zawgyi detection and conversion of user input (D-12) | P0 | No clipped or broken glyphs in Myanmar locale screenshot tests | Verified-Public (encoding: Pending-Manual) | S1 |
| A10 | iPhone app | ShweRoom iPhone app linked | Native-quality iOS and Android app from one Flutter codebase | Push alerts, deep links, dark mode | P0 | Builds succeed on both platforms. Store review checklist met | Verified-Public (link only) | S1 |
| A11 | General ads, Jobs, Exchange rates, Directory, Dictionary, Learn English, Videos, Interviews, Events, Horoscope, Recipes, Radio, News, Lucky draw | Community portal content | Future community modules (section 28) | Kept out of the accommodation MVP to keep the app focused | Future | — | Verified-Public | S1 |
| A12 | Myanmar property / hostel links | Links to a sister site | Future Myanmar property module | — | Future | — | Verified-Public | S1 |
| A13 | Paid or featured placement | "Recommended" badge seen. Commercial terms not visible | Feature-flagged featured ads (future) | Sponsored ads must be clearly labelled and must not affect best-match ranking | Future | — | Pending-Manual | S1 |
| A14 | Saved searches / alerts / favourites | Not observed | Saved searches with instant or daily alerts, synced favourites | Duplicate alert prevention | P0 | Search scenario 19 passes. Alert latency < 60 s | Not-Observed | — |
| A15 | In-app messaging, reporting, blocking | Not observed | Advertisement-linked chat, report, block | Spam controls, contact data shown only with consent | P1 | Messaging acceptance tests pass | Not-Observed | — |
| A16 | Room wanted / roommate posts | Not clearly observed as structured categories | Structured Room Wanted and Roommate marketplaces | Advertisers can find matching requests | P1 | Matching search tests pass | Pending-Manual | — |

## B. PropertyGuru Singapore (functional reference)

| # | Feature | Observed | ShweEain equivalent / adaptation | Priority | Status | Src |
|---|---|---|---|---|---|---|
| B1 | Unified search box (district, condo, HDB estate, MRT, school) | Yes | Autocomplete across MRT stations and codes, areas, postal codes and buildings | P0 | Verified-Public | S2 |
| B2 | Property type, price and bedroom dropdowns | Yes | Room type, rental arrangement, price with basis, occupancy | P0 | Verified-Public | S2 |
| B3 | Room rentals in HDB, condos and landed homes | Yes | Same, with property type as structured data | P0 | Verified-Public | S2 |
| B4 | Rent near MRT, by line and station | Yes (SEO-style links) | MRT landing pages on the website, plus multi-station search | P0 | Verified-Public | S2 |
| B5 | Rent near universities and schools | Yes | Future points-of-interest search (extensible location model) | Future | Verified-Public | S2 |
| B6 | Map search with nearby amenities and transport (app) | Store description | Map search. Nearby points of interest are future work | P1 | Verified-Store | S3 |
| B7 | New-listing alerts on saved filters | Store description | Saved-search alerts | P0 | Verified-Store | S3 |
| B8 | Favourites | Store description | Saved listings | P0 | Verified-Store | S3 |
| B9 | Contact via WhatsApp, message or call | Store description | In-app chat plus consent-based external contact (phone, WhatsApp, Telegram, Viber, Messenger) | P0 | Verified-Store | S3 |
| B10 | Agent directory, agent packages, Q&A community | Yes | Out of MVP (agent subscriptions in a future monetisation phase) | Future | Verified-Public | S2 |
| B11 | Short-term rentals category | Footer link | Allowed only where legal. HDB short-term rental is prohibited, so rules must enforce this | P1 | Verified-Public | S2 |
| B12 | App store rating 3.5/5 (118 ratings) | Store listing | Opportunity: simpler, faster, Myanmar-first UX | — | Verified-Store | S3 |

## C. Other reference (99.co Home Finder)

Commute-time search anchored on a workplace or school, walking distance and time to MRT, a fair-rent estimate, and alerts on projects with no current listings (S4). These map to ShweEain future search enhancements (section 8.14): walking distance, workplace commute and price suggestions.

## D. Apple HIG (design reference)

Principles adopted: clarity, deference to content (large photos), depth through layered sheets, standard navigation (tab bar with 5 tabs), Dynamic Type, minimum 44 pt touch targets, system light and dark modes, accessible contrast. Android follows Material 3 patterns where platform conventions differ (back navigation, bottom sheets, share sheet). Status: **Pending-Manual** confirmation against the current HIG edition.

## E. Pending manual verification

1. ShweRooms advanced search: actual filters.
2. ShweRooms ad-posting form fields, cost and lifecycle (expiry, bumping).
3. ShweRooms "Recommended" placement rules and pricing.
4. ShweRooms app: current features, rating and update date.
5. PropertyGuru room-rental filter set (furnishing, cooking, gender and so on) on the results page.
6. PropertyGuru saved-search alert options (instant or daily).
