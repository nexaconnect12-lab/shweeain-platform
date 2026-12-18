# ShweEain Mobile Design System

Status: **Phase 04, as built** (2026-12-18). Code: `apps/mobile/lib/core/design/` and `apps/mobile/lib/core/widgets/`.
Live reference: the **Design system** gallery in the app (Account tab), which shows every component in the chosen
language and theme. Myanmar copy is a draft until the native-speaker review (D-20).

## 1. Principles

1. **Search-first, Myanmar-first.** Every screen works in `my` and `en`; Myanmar is never an afterthought.
2. **Honest data.** A missing value says "Not stated" (`ဖော်ပြမထားပါ`), never zero or "no". A price always shows its
   basis. A distance always says it is a straight line. A badge names exactly what was verified.
3. **One design, platform manners.** Material 3 on both platforms; on iOS the app uses iOS page transitions and back
   swipe, the iOS-style switch and iOS alert dialogs (owner decision, Phase 04).
4. **Accessible by default.** WCAG 2.2 AA contrast, 48 dp touch targets (≥ 44 pt), system text scaling up to 200 %
   without overflow, screen-reader labels (NFR-ACC-01).

## 2. Colour

Owner decision (Phase 04): **gold** for brand moments ("Shwe" means gold) and **deep teal** for actions. Gold reaches
only 2.4:1 on white, so it is never used for text or controls.

| Role | Light | Dark | Use |
|---|---|---|---|
| `primary` | `#0F5E63` teal | `#82D3D0` | Main buttons, links, prices, selected states |
| `primaryContainer` | `#B8EBE8` | `#004F52` | Tonal buttons, selected chips |
| `tertiaryContainer` | `#FFDEA3` | `#5C4200` | Gold-tinted highlights |
| `brandGold` (extension) | `#D4A017` | `#D4A017` | Logo mark and decoration only |
| `success` containers (extension) | `#C8F0D2` / `#00210C` | `#00522A` / `#A9F5BE` | Verification badges |
| `error` | `#BA1A1A` | `#FFB4AB` | Errors |
| `surface` / `onSurface` | `#F8FAF9` / `#191C1C` | `#101415` / `#E0E3E3` | Backgrounds and text |

All roles: `tokens.dart` (`lightColorScheme`, `darkColorScheme`, `AppColors`). Measured contrast (WCAG 2.x), enforced
by `test/core/design/design_tokens_test.dart` (≥ 4.5:1 for text, ≥ 3:1 for borders):

| Pair | Light | Dark |
|---|---|---|
| `onPrimary` on `primary` | 7.5 | 7.6 |
| `onSurface` on `surface` | 16.4 | 14.4 |
| `onSurfaceVariant` on `surface` (secondary text, "Not stated") | 8.9 | 10.8 |
| `primary` on `surface` (prices, links) | 7.2 | 10.7 |
| Badge text on badge | 13.8 | 7.4 |
| `outline` on `surface` (input borders) | 4.3 | 5.9 |
| Dark text on brand gold | 7.2 | — |

The rendered screens are also checked with Flutter's `textContrastGuideline` in both languages and themes.

## 3. Typography

- **Latin:** the platform font (Roboto on Android, San Francisco on iOS) with Material 3 sizes.
- **Myanmar:** the bundled **Noto Sans Myanmar** (SIL OFL 1.1, `assets/fonts/noto_sans_myanmar/`, ADR-0007) as the
  fallback of every style, so Myanmar renders the same on every device. It is a variable font; each style sets its
  `wght` axis.
- **Line height:** Myanmar stacks medials and tone marks above and below the base letter, so in Myanmar the app uses
  taller lines: 1.75 × size up to 19 px, 1.6 × from 20 px, 1.45 × from 28 px, with even leading. English keeps
  Material's heights. The line heights follow the language actually shown (`AppTheme.forLocale`).
- **Unicode only** (ADR-0009). Zawgyi input conversion (D-12) comes with the first text input that stores data.
- **Numbers:** Latin digits in both languages (`S$900`, `450 မီတာခန့်`); Myanmar month names in dates. To be
  confirmed by the native-speaker review (D-20).
- **Glyph coverage:** strings may contain only ASCII and Myanmar script (test). Symbols such as `≈` are missing from
  the Myanmar font and showed as empty boxes in the golden images, so distances say "About … (straight line)".

## 4. Spacing, shape, motion

Spacing on a 4-point grid (`Space`: 4, 8, 12, 16, 24, 32, 48). Radii (`Radii`): 8 chips and badges, 12 buttons and
fields, 16 cards. Touch target 48 dp (`Sizes.minTouchTarget`). Motion 150 / 250 ms (`Motion`).

## 5. Components

| Component | File | Rules |
|---|---|---|
| `PriceLabel` | `price_label.dart` | Monthly price plus basis (`per_person`, `per_bed`, `per_room`, `per_property`, the API values). Screen readers hear price and basis together |
| `FactRow` / `FactRow.flag` | `fact_row.dart` | Null → "Not stated" in italic secondary colour; `false` → the "no" wording, never "Not stated" |
| `DistanceLabel` | `distance_label.dart` | "About 450 m (straight line)", km with one decimal from 1 km |
| `VerificationBadge` | `verification_badge.dart` | One badge per check: phone, email, identity, ownership |
| `SelectableChips` | `selectable_chips.dart` | Multiple choice (OR within a category), e.g. MRT stations |
| `ListingCard` | `listing_card.dart` | Title (2 lines), price with basis, nearest station only when known, room type and availability as facts, badges |
| `EmptyState` | `empty_state.dart` | Icon, title (screen-reader header), message, optional action; scrolls when text is large |
| Buttons, fields, chips, dialogs, switch | Material 3 themed in `theme.dart` | Minimum 48 dp; helper and error text wrap up to 3 lines; adaptive switch and dialog on iOS |

## 6. App shell

Five tabs (`NavigationBar`, labels always shown): **Search** (Phase 10), **Saved** (16), **Post** (13),
**Messages** (17), **Account**. Tabs without screens show an honest "Coming soon" state. Each tab keeps its own
navigation stack (go_router `StatefulShellRoute`); tapping the current tab again returns to its first screen.
Account holds language (phone / English / မြန်မာ) and appearance (phone / light / dark), kept in memory until the
app's sign-in (K-59), and the design-system gallery.

## 7. Testing

`apps/mobile/test/`: contrast and typography, string files (same keys and placeholders in both languages, Myanmar
script, Latin digits, glyph coverage, no Zawgyi), components, navigation, accessibility guidelines (tap targets,
labels, contrast) in `my`/`en` × light/dark, 200 % text without overflow in both languages, iOS behaviour, and golden
images (`test/golden/goldens/`, made on Windows, skipped in CI because rendering differs per OS).
