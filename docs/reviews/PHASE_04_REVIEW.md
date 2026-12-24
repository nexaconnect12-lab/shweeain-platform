# Phase 04 Review — Mobile Design System

Date: 2026-12-18 · Reviewers: Code Reviewer and Security Reviewer agents (read-only) · Scope: the uncommitted
Phase 04 work in `apps/mobile` (Flutter 3.50.3 app, design tokens, typography, theme, components, strings, shell,
gallery, Android/iOS configuration, tests) and `.github/workflows/ci-mobile.yml`.

Before the reviews: `flutter analyze` clean, 79 tests (incl. 4 goldens). After fixes: analyze clean, format check
clean, **92/92 tests** (87 unit and widget tests, 5 golden images), repository checks pass. CI not run (K-08).
Android debug build and emulator run done after the reviews (NDK r30, K-60).

No critical findings. Code review: 2 high, 6 medium, 8 low. Security review: 3 medium, 6 low. Found while
building, before the reviews: the bundled Myanmar font has no `≈` glyph (empty boxes in the golden images; distances
now say "About … (straight line)" and a test allows only ASCII and Myanmar script in strings); dialog buttons closed
the page behind the dialog (they used the tab's navigator; fixed and tested); Material gives a `ThemeData` its font
sizes only inside `MaterialApp`, so the first line-height rule saw no sizes.

## Fixed in Phase 04

| # | Source | Severity | Finding | Fix | Test |
|---|---|---|---|---|---|
| 1 | Code H1 | High | On iOS the alert dialog forces Cupertino text styles (system font, line height 1.3, negative letter spacing) that clip stacked Myanmar letters; every later dialog would copy the pattern | Shared `showConfirmDialog` gives every text a complete theme style (Myanmar font, Myanmar heights, no letter spacing); macOS included | `the iOS dialog keeps the Myanmar font, line height and letter spacing` |
| 2 | Code H2, Security L4 | High | Developer gallery (English design terms, raw colour) shipped to every user | Gallery tile and route only when not a release build (`AppRoutes.galleryAvailable`); gold text colour moved to `AppColors.onBrandGold` | Gallery tests run in debug |
| 3 | Security M1, Code L7 | Medium | Release builds signed with the debug key | Release signing only from git-ignored `key.properties` / CI; otherwise unsigned | `platform_config_test` |
| 4 | Security M2 | Medium | Android backup on by default (future tokens and caches) | `allowBackup=false`, `fullBackupContent=false`, data-extraction rules excluding every domain | `platform_config_test` |
| 5 | Security M3, Code M3, Security L5 | Medium | Flutter deep linking would hand the future sign-in redirect to the router; no error page or `/` route | Deep linking off (Android meta-data, iOS `FlutterDeepLinkingEnabled`); localized "not found" page that never shows the link; `/` → Search | `platform_config_test`; `an unknown link shows "not found"…`; `the root location opens Search` |
| 6 | Code M1 | Medium | `copyWith(fontWeight:)` left the variable font's `wght` axis at the old value | `withWeight` sets both; used for prices and facts | `the bold price also sets the variable font weight axis` |
| 7 | Code M2 | Medium | 200 % text test could not see truncated labels | Tab labels checked for `didExceedMaxLines`; Myanmar golden at 200 % | `double text size never overflows`; `account_my_light_2x.png` |
| 8 | Code M5 | Medium | Unknown price basis could be "fixed" with a guess in Phase 10 | Documented on `ListingCardData`; tracked | K-64 |
| 9 | Code M6 | Medium | Semantics handle leaked when an accessibility assertion failed | `try`/`finally` | — |
| 10 | Security L1 | Low | No network security config | HTTPS only, system CAs only | `platform_config_test` |
| 11 | Security L2 | Low | Gradle wrapper without checksum | `distributionSha256Sum` (published value, matched the downloaded distribution) | `platform_config_test` |
| 12 | Security L3 | Low | Gradle heap dumps not ignored | `*.hprof` in `.gitignore` | — |
| 13 | Code L1 | Low | macOS not treated as Apple in the dialog | Helper covers iOS and macOS | — |
| 14 | Code L2 | Low | Synthetic italic for Myanmar "Not stated" | Unknown values marked by wording and colour only | Goldens |
| 15 | Code L3 | Low | Wrong test path in a comment; unused `success` colour; missing contrast pair for facts in cards | Fixed; removed; pair added | `design_tokens_test` |
| 16 | Code L4 | Low | Features imported the router (cycle) | `AppRoutes` moved to `core/routing` | — |
| 17 | Code L8 | Low | Swatch name broke mid-word | Wider swatches | Goldens |

## Tracked, not fixed

| Finding | Where |
|---|---|
| Settings not persisted; needs an async load before the first frame (Code M4) | K-59 |
| Money as `num`; integer cents or decimal strings from the API (Code L5) | K-64 |
| Release hardening: obfuscation, R8, flavours, iOS signing and script sandboxing (Security L6) | K-62 |
| Theme rebuilt per frame during a theme change (Code L6) | Accepted: correct and cheap; revisit if profiling shows it |
| Auth guard pattern in the router (Security L5) | With the first signed-in screens (Phases 12–13) |
