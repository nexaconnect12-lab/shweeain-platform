# Phase 10 Review — Tenant Mobile Search Experience

Date: 2026-12-18 · Reviewers: Code Reviewer and Security Reviewer agents (read-only) · Scope: the uncommitted
Phase 10 work in `apps/mobile` (API client, search data and state, search results, MRT picker, filters, listing
detail, share, strings, Android network configuration, tests).

Before the reviews: `flutter analyze` clean, **148/148 tests** (8 golden images). After fixes: analyze clean, format
clean, **157/157 tests** (8 golden images unchanged; 158 after the local-stack run), repository checks pass. CI not run (K-08). Android debug build
installed and run on the `Pixel_10a` emulator against `http://10.0.2.2:5110` (the gateway was not running, so the app
showed "No connection", K-72).

No critical findings. Code review: 3 high, 4 medium, 7 low. Security review: 3 medium, 7 low. Found while building,
before the reviews: a base address without a trailing slash lost its path (fixed in `ApiClient`, tested); the release
manifest had no `INTERNET` permission (added, tested). Found after the reviews: the Android build failed in
`share_plus` because Kotlin incremental caches break when the project and the pub cache are on different drives
(`kotlin.incremental=false`, K-74). Widget tests do not compile Android code, so only the build showed it.

Local-stack run after the reviews (2026-12-19): results, detail, MRT picker and distances on the emulator match direct
API calls; Search.Api answered 400 to a price sort without a basis, confirming Code H1. Two more fixes came from the
device: "1 months of rent" (singular deposit and lease wording, tested) and the selected distance chip hidden in a
sideways-scrolling row (chips now wrap). 158/158 tests after them.

## Fixed in Phase 10

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Code H1 | High | Price sorts without a price basis are refused by the server (400): choosing "Lowest price", or clearing the basis after it, broke the whole list | Price sorts disabled in the sort sheet without a basis ("Choose a price basis in Filters first"); `effectiveSort` falls back to best match | `nearest MRT order needs a station, and price order a price basis`; `price order without a price basis falls back…` |
| 2 | Code H2 | High | "Any distance" sent no distance, so the server used its 1 km default | "Any" sends the largest distance the server knows (2 km) and says so: "Any (up to 2 km)"; a location always sends its distance | `stations found by name…`; `a location always sends its distance…` |
| 3 | Code H3 | High | A page of the old search arriving after the filter changed replaced the new results and carried the old cursor (`ref.mounted` stays true across rebuilds in Riverpod 3) | Build generation counter: a page requested before a rebuild is dropped | `a page that arrives after the filter changed is dropped` (fails without the fix) |
| 4 | Security M1 | Medium | Automatic paging could loop without the person doing anything: stale cursor → reload → stale cursor; pages that add nothing with a fresh cursor | A stale cursor shows "The results changed…" with "Search again" (no automatic reload); a page that adds nothing, or repeats its cursor, stops automatic loading ("Show more rooms") | `a stale cursor asks to search again…`; `pages that add nothing new stop loading on their own` |
| 5 | Security M2 | Medium | Plain `http` was accepted in profile builds too; Dart sockets do not follow the Android network security config | `http` only in debug builds (`kDebugMode`); the config comment names the Dart check as the control | `ApiConfig` tests |
| 6 | Code M1, Security L2 | Medium | Errors other than `ApiException` (TLS, socket, reading) left "loading more" spinning for good | `ApiClient` maps `IOException` (sockets, TLS) to offline and other exceptions to server; `loadMore` catches everything and offers retry | `socket and TLS errors are "offline"…` |
| 7 | Code M2 | Medium | More than 10 lines or 30 stations made the server refuse the search | Picker caps at the API limits and says why | `no more than 10 lines can be chosen…` |
| 8 | Code M3 | Medium | Distance choices and limits copied from server settings could drift | Contract test against `Search.Api/appsettings.json`; settings endpoint later | `the distance choices and limits match the Search.Api settings`; K-65 |
| 9 | Code M4 | Medium | The fake API accepted any request, so H1, H2 and M2 passed the tests | Fake applies the main `SearchFilterValidator` rules (unknown keys, price sort and filter without basis, nearest without stations, distance only with stations and from the options, station and line limits, page size) | `every filter the app can build passes the server rules` (every sort × empty and full filter) |
| 10 | Security L1 | Low | No response size limit | Bodies read as a stream and refused beyond 2 MiB (also by `Content-Length`) | `a response larger than the limit is refused while reading` |
| 11 | Security L3 | Low | Listing ID pattern accepted 36 hyphens | Canonical UUID pattern | `a listing ID that is not a UUID never reaches the URL` |
| 12 | Code L1 | Low | Card currency fixed to SGD; "(S$)" built into field labels | Card takes the result's currency; fields use the market currency (`SHWEEAIN_CURRENCY`, default SGD) as a prefix | Card and filter tests |
| 13 | Code L2 | Low | Unknown arrangement hid the row | Shown as "Not stated" | — |
| 14 | Code L3 | Low | Missing photo count read as 0 | Null | `a result with a field of the wrong type is skipped…` |
| 15 | Code L4 | Low | One result with a wrongly typed field failed the whole page | That result is skipped | Same test |
| 16 | Code L5 | Low | A move-in date that passed while the app was open crashed the date picker | Start date clamped to today | — |
| 17 | Code L6 | Low | Share errors unhandled | Caught; nothing changes on the page | — |
| 18 | Code L7 | Low | Suggestion limit hardcoded in the request | Named constant beside the other API limits | — |

## Checked, recorded, not changed

| Source | Finding | Outcome |
|---|---|---|
| Security M3 | New transitive packages, some with native build hooks (`hooks`, `code_assets`, `record_use`, `jni`, `objective_c`) | Traced: `share_plus` → `url_launcher_*`, `win32`, `ffi`, `ffi_leak_tracker` (halildurmus/win32); `path_provider_android` → `jni`; `path_provider_foundation` → `objective_c` → `hooks` (dart-lang/native); `listen` (flutter/core-packages). Lockfile committed; `pub audit` / OSV in CI open (K-73, T-44) |
| Security L4 | Advertiser-written titles leave the device in share text | Text only, no link; titles are moderated server-side (T-31 area); a fixed template with a link in Phase 19 (K-69) |
| Security L5 | The public detail API still returns block, postal code and a point; hiding them in the app is not a control | Server-side decision recorded (K-70, T-46) |
| Security L6 | `share_plus` manifest additions not confirmed | Merged debug manifest checked after the build: one non-exported `ShareFileProvider`, one non-exported `SharePlusPendingIntent` receiver, no new permissions; only `MainActivity` and the DUMP-guarded profile installer are exported |
| Security L7 | iOS not checked | No ATS exceptions (HTTPS only). iOS debug against local `http` would need `NSAllowsLocalNetworking` in a debug-only configuration; iOS not built (K-03, K-75) |
| Code (deep JSON) | Deeply nested JSON exhausting the stack | Dart's JSON parser is not recursive: 100,000 levels decode without error. The 2 MiB limit bounds the rest |
