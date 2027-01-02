# ADR-0030 The product is called TohEain (တို့အိမ်)
Status: **Accepted** (owner, 2026-12-26)

**Context:** The working name was ShweEain (ရွှေအိမ်). shweeain.com is registered to someone else since 2012 and shows a "coming soon" page for the same service under the same name. ShweRoom and ShweProperty exist too.

**Decision:**
- People see **TohEain**, in Myanmar **တို့အိမ်** ("our home"): app, website, staff portal, sign-in pages, e-mails, store texts, banner. The icon stayed until the decision below.
- App ID and sign-in redirect: `com.toheain.app` (Android and iOS). Domain planned: `toheain.com`.
- **Internal names stay:** namespaces `ShweEain.*`, repository, database, realm, container names, `SHWEEAIN_*` settings. Changing them brings users nothing and risks data and configuration.

**Consequences:**
- toheain.com, .app and .sg were not registered on 2026-12-26. TMview (without Singapore) has no such mark. The owner searched the Singapore register (IPOS) the same day and found nothing similar. This is not legal advice; a lawyer checks before the public launch. The app ID is fixed with the first upload to Google Play.
- The realm file is only read by an empty Keycloak. An existing one needs the new redirect addresses and names by hand (`infrastructure/docker/README.md`).
- Older documents, reviews and the changelog keep the old name.

**New icon, 2027-01-02 (owner's choice; pictures of Android, website, sign-in page and stores approved the same day; not published yet):** two homes together, a gold one behind a cream one, on a green that darkens downwards (`#14757B` to `#0A4549`).
- **Why:** the old house with a door looks almost like the icons of iMyanmarHouse and RoomHub. Compared by eye only.
- **Design:** `apps/mobile/assets/icon/app_icon.svg`, the same shapes as `scripts/ios/toheain-icon.svg`. `scripts/brand/make-pictures.mjs` draws the picture files for Android, the sign-in page and the stores; `scripts/ios/make-icons.swift` those of the iPhone. The Android drawables and `apps/web/src/lib/logo.ts` hold the same shapes: change all of them together.
- **Notification icon:** one colour, the gap between the homes twice as wide, because 24 dp are very small.
- **Before publishing:** a lawyer checks for similar trademarks. Then Android, iPhone, website, sign-in page and stores change together. Google checks the logo of the sign-in project again after an upload; until then it shows the approved one.
