# iPhone app: start guide for the MacBook

Written 2026-12-30 on the Windows PC for a Claude Code session on the owner's MacBook. Read `CLAUDE.md`, `AGENTS.md` and the other files of the session start checklist first. The iPhone app is the remaining part of Phase 22; the Android part goes on at the same time on the PC.

## Who does what

| | Windows PC | MacBook |
|---|---|---|
| Work | Android, website, portal, server, texts | iPhone app only |
| Branch | `feature/phase-22-android-beta` | `feature/phase-22-ios`, made from it |
| Notes | `SESSION_HANDOVER.md`, `IMPLEMENTATION_STATUS.md`, `KNOWN_ISSUES.md`, changelog | **this file only**, so that the two do not collide |

- Free to change on the MacBook: `apps/mobile/ios/**`, this file, a new `scripts/ios/**`.
- Shared app code (`apps/mobile/lib`, `test`, `pubspec.*`): only where the iPhone needs it, small, with a test, and listed below. Android must stay as it is; the PC tests it there after the merge.
- Not on the MacBook: `src/**`, `infrastructure/**`, `apps/web`, `apps/admin`, the text files `apps/mobile/lib/l10n/*.arb`. Write down here what is needed.
- Fetch the PC's branch before starting (`git fetch`, `git merge origin/feature/phase-22-android-beta`).

## How the owner works

- Answers in plain English, short, one step at a time; commands for the MacBook in `bash` blocks.
- Every push and merge needs the owner's yes, each time. Ask before each download (what, from where, size) and before accepting any licence. The owner does accounts, passwords, purchases and terms.
- New visible texts, English and Myanmar, are shown to the owner before they are pushed. "App ID", store title: `com.toheain.app`, "TohEain: Rooms in Singapore".
- The repository is **public**. Never in it or in a chat: signing certificates, provisioning profiles, `.p8` keys, passwords, `GoogleService-Info.plist`, names or addresses of testers.
- Commit messages follow the existing ones (`feat: … (Phase 22)`). The commit name and address must be the ones the owner wants to be public: ask once.

## The tools

MacBook: macOS 26.6.2, Apple chip, 48 GB. Xcode 27.3 installed 2026-12-30; the iOS simulator and Flutter **3.50.3** (the PC's version, do not upgrade alone) were being installed. All native add-ons of the app bring a Swift package, so CocoaPods is probably not needed: try without it first.

## What exists, and what does not

The folder `apps/mobile/ios` came with the project. First built 2026-12-30, for the simulator only (K-03).

Exists: app ID, name, both languages, photo and camera texts, iOS 15.0 as the oldest version. Sign-in with password, Google and Apple works on the live server's sign-in page (Apple tried by the owner 2026-12-30), and the app uses that page.

Missing or unknown:

1. **First build.** Done 2026-12-30 for the simulator (debug), without errors and without CocoaPods. Signed release build on a real iPhone: same day, see the log.
2. **Firebase settings.** There is no `GoogleService-Info.plist` (git-ignored), and `Firebase.initializeApp()` runs at start (`lib/features/notifications/data/firebase_push_source.dart`). On Android a missing file means "no push"; the iPhone app starts without it too (simulator, 2026-12-30; Firebase logs that the file is missing). Push itself: see 6.
3. **Sign-in.** Done in the simulator 2026-12-30: `CFBundleURLTypes` added for `com.toheain.app:/oauthredirect`; sign-in and sign-out worked for the owner. Open: which ways to sign in were tried (password, Google, Apple) is not noted. Real iPhone: password sign-in and sign-out worked for the owner the same day.
4. **Icon and launch screen.** Done 2026-12-30: both were still Flutter's, now TohEain's (`scripts/ios/make-icons.swift`). Look approved by the owner the same day. New design on 2027-01-02, see the log. Open: dark and tinted icon versions (optional).
5. **Signing.** Development signing works since 2026-12-30 (automatic, by Xcode). The team ID is only in `ios/Flutter/Signing.xcconfig`, git-ignored; do not choose a team in the Xcode project, that writes it into a public file. Open: signing for TestFlight and the App Store.
6. **Push**: key for Apple's push service in Firebase, capability, permission question (all done); picture in the notification (built 2026-12-31, works on the owner's iPhone, see the log). A real iPhone is needed for a reliable check.
7. **Room links** (K-132): iPhone part built 2026-12-31, see the log. The website part is on the server (PC, 2026-12-31, listing pages only; K-84). Works on the owner's iPhone with build 4 (2026-12-31).
8. **Update message** (K-210): the version is read since 2026-12-31. The server's `ios` entry and the iPhone texts are built (PC, 2026-12-31). Open: the store address, once the App Store page exists.
9. **App Store rules** (check of 2026-12-31, see the log): ending the Apple sign-in when an account is deleted is built (PC, 2026-12-31); Apple's own logo on the button is open, the licence of Apple's file does not allow it (K-49); a filter for offensive content is built (K-217); open: age rating, a reviewer account. Prepared: export compliance answer and privacy answers (the privacy manifest is in the app). Screenshots and texts are done: `docs/store/app-store`.
10. **VoiceOver** (K-179): first check in the simulator 2026-12-31, see the log; the owner tried it on the iPhone the same day and it works. iPad share sheet (K-75): only when iPad is added; the first version is for iPhone only (owner, 2026-12-31).

## Push on the iPhone (built 2026-12-30, works on the owner's iPhone since 2026-12-31)

**Owner's steps** (done 2026-12-30; the key for production is in Firebase since 2026-12-31, as the owner reports)

1. **Firebase, app:** console.firebase.google.com, the project already used for Android, Project settings, General, Add app, Apple. Bundle ID `com.toheain.app`. Download `GoogleService-Info.plist` into `apps/mobile/ios/Runner/` (Git ignores it) and skip the page's other steps. Analytics stays off.
2. **Apple, key:** developer.apple.com/account, Certificates, Identifiers & Profiles, Keys, +. Name such as "TohEain push", tick Apple Push Notifications service (APNs), Configure: environment and type (Team Scoped). If one key for sandbox and production is offered, take it; otherwise Sandbox now (apps installed from Xcode use it) and a Production key before TestFlight. Download the `.p8` file: **only possible once**, it is a secret. Note the Key ID.
3. **Firebase, key:** Project settings, Cloud Messaging, the Apple app, APNs authentication key: upload the `.p8` with Key ID and team ID (development for sandbox, production for production; a key for both goes in both places). Then keep the file in a password manager, not in Downloads.

**Work on the MacBook** (all built 2026-12-30)

- `Info.plist`: `FirebaseMessagingAutoInitEnabled` false (no contact with Google before sign-in and permission, as on Android) and `FirebaseMessagingInstallationIdEnabled` true (without it `register()` fails on iOS).
- Entitlement `aps-environment`; Xcode then adds Push Notifications to the app ID at Apple.
- Copy `GoogleService-Info.plist` into the app only when it exists, so that builds without it keep working.
- **Apple's token:** with automatic start off, `firebase_messaging` 17.2.0 neither asks Apple for a token nor passes one on. `FirebasePushSource` switches it on in `register()`, waits for Apple's token, and switches it off in `forget()`, on iOS only.
- "Open phone settings" (channel `shweeain/notifications`): `AppDelegate.swift`.

**For the PC**

- **Picture:** server part built on the PC 2026-12-31: with a picture, `apns` has `aps.mutable-content` = 1 and `fcm_options.image` (a JPEG address ending in `.jpg`, before a `?v=` for some kinds), as Google's page "send an image" (cloud-messaging/ios/send-image) asks. **For the MacBook:** a Notification Service Extension that loads it with Firebase Messaging's helper; Google's limit is 1 MB. The extension gets its own bundle ID and profile. The server sends it since 2026-12-31.
- **Privacy notice:** it names Google for notifications. On an iPhone they also pass through Apple; the privacy notice says so since 2026-12-31 (approved by the owner).

## First goal

The app starts in the simulator against the live server, and rooms can be searched and opened. From `apps/mobile`:

```bash
flutter pub get
flutter run --dart-define=SHWEEAIN_API_BASE_URL=https://api.toheain.com \
  --dart-define=SHWEEAIN_AUTH_ISSUER=https://login.toheain.com/realms/shweeain \
  --dart-define=SHWEEAIN_WEB_BASE_URL=https://toheain.com
```

The live server has real members. Looking and searching is fine. Sign-in is done by the owner, by hand. No ads, messages or reports there without the owner's yes; no load tests.

Then 2, 3 and 4 of the list, then a real iPhone, then TestFlight. Publishing in the App Store waits for the lawyer's check and the owner.

## Checks before each push

```bash
flutter gen-l10n
dart format --line-length 120 --set-exit-if-changed lib test integration_test test_driver
flutter analyze --no-pub
flutter test --no-pub
```

On the PC 887 tests pass and 16 are skipped. On the Mac add `--exclude-tags golden` to the test command, as GitHub does: the 16 picture tests are made on Windows and always fail here (K-63). Never run `--update-goldens` on the Mac. `scripts/check-repo.ps1` needs PowerShell; GitHub runs it, and the app's checks, after each push.

## Log of the MacBook (newest first)

Date, what was done, what was really tested, shared files changed, what the PC has to do.

### 2027-01-02: TestFlight build 11 uploaded, with the new icon

- **Merged:** the PC's branch up to `e829dff` (`bf12e2c`); one conflict in `SESSION_HANDOVER.md`, the PC's newer text kept. Build 11 is made from `bf12e2c`.
- **New for the iPhone since build 10:** the new icon and launch picture, Apple's share sign, the map of an ad when the phone is turned, single full stops for VoiceOver, tab names that never break.
- **Checked:** format and analyze clean, 1036 app tests passed without the picture tests. Build: signature, 1.0.0 (11), iPhone only, push for production, links, Firebase file, privacy file, live addresses and no test addresses, new icon inside. In the simulator on the live server: map of an ad upright, sideways and back; the text for VoiceOver was read from the screen's tree, not by voice.
- **Tried by the owner on the iPhone, 2027-01-02:** the new icon, sharing an ad and the map when the phone is turned all work. Build 11 shows "Testing" in TestFlight.
- **App Store pictures:** all ten made again in both sizes; only `05-room` differs (share sign) and was replaced. The owner replaced it in App Store Connect the same day.
- **Uploaded** 2027-01-02 22:16, "Upload succeeded". Text for the testers: `docs/store/RELEASE_NOTES.md`. The next build is 12.
- **Open:** the website and the sign-in page get the new icon with the next server update (the PC has the steps).

### 2027-01-02: The PC's work merged (4bf5ae0), no build made

- **Merged without conflicts** (`dbfdc31`): Inter for English text on Android, the map of an ad when the phone is turned, single full stops for VoiceOver, tab names that never break with large text. The iPhone folders did not change.
- **The iPhone looks the same:** format and analyze clean, 1036 app tests passed without the picture tests. Nine of the ten App Store pictures (6.3-inch size), made again, are exactly the same; `05-room` differs only at the Share icon. Home page and tab bar with the largest text, English and Myanmar, look as before. The map when turned and VoiceOver were not tried in the simulator this time; tests cover them.
- **No build 11** before a lawyer has checked the new icon for similar trademarks (done the same day, see build 11). The iPhone app also carries the Inter file (0.9 MB), which it does not use.

### 2027-01-02: New app icon, two homes together (in build 11)

- **Owner's wish:** the old icon, a house with a door, looks almost like those of iMyanmarHouse and RoomHub. Compared with 18 similar apps in the App Store, by eye only. The owner chose "linked homes" out of four ideas and then version B: a gold home behind a cream one, on our green.
- **Changed:** all icon sizes and the launch picture, drawn by `scripts/ios/make-icons.swift`. `scripts/ios/toheain-icon.svg` holds the same design as plain shapes for Android and the website.
- **Checked:** right sizes, icons without transparency; in the simulator on the Home Screen, light and dark, and the launch screen. At the first start after the update the old launch picture showed for a moment, at the second no more. Not seen on a real iPhone.
- **Trademarks:** the lawyer checked the icon and it can be used (owner, 2027-01-02, ADR-0030).
- **The PC has changed the rest** (`32a8137`): Android, website, sign-in page, store pictures, ADR-0030. All change together.

### 2027-01-02: Apple's share sign on the iPhone (in build 11)

- **Owner's wish:** the four share buttons (an ad, the small one beside WhatsApp, the sheet with the QR code, My ads) show the square with the arrow on the iPhone. Done with `Icons.adaptive.share_outlined`; no download. Android keeps its sign. All other icons stay Google's Material icons (owner's decision).
- **Tested:** format and analyze clean, 1031 app tests passed without the picture tests. New tests check all four buttons as iPhone and as Android; with the old icon only the iPhone ones fail. Seen in the simulator: an ad and the sheet with the QR code. The button beside WhatsApp and the one in My ads are covered by the tests only.
- **Shared files changed:** `share_sheet.dart`, `my_ads_page.dart`, `listing_detail_page.dart`, and the tests `messaging_test.dart` and `my_ads_test.dart`.
- App Store picture `05-room` was made again with build 11.

### 2027-01-02: TestFlight build 10 uploaded, with the station of landed houses

- **Number:** the owner asked for build 9, but that was uploaded earlier the same evening (below); Apple accepts a number only once, so this is 10.
- **Merged** `feature/phase-22-android-beta` (`edfbde6`) into this branch (`37a5dbe`), no conflicts, no new packages. New in the app since build 9: an ad that names only its town (landed house, shophouse, other) keeps its nearest station when the server sends no distance. The map correction of build 9 is still in.
- `flutter gen-l10n` changes nothing, format and analyze clean, 1022 app tests passed without the picture tests.
- **Built** from `37a5dbe` with `--build-number=10`, live server addresses, archived and exported as before. The file is in `apps/mobile/build/testflight/export-10`, not in Git.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (10), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, privacy file unchanged, no text that asks for the location, live server addresses and no test addresses.
- **Map of an ad in the simulator** (iPhone 18 Pro, live server, signed out), upright and held sideways: the ad is highlighted, the others look normal; a price, its card, the ad and back to the same map with the card; moving the map and "Search this area"; the back arrow and the swipe from the left edge lead to the ad.
- **Landed house: invented data only.** The live server has none (18 rooms, all HDB or condo), and the Mac cannot see whether the server update for K-228 and K-229 is done. With the answer the new server gives: station without a distance on the card and in the ad, no highlight, the sentence that its room is not on the map, and the rooms around the station.
- **VoiceOver, read as text, not heard:** "This room. S$650 per month, per person"; "11 rooms" upright and "12 rooms" on the wider map sideways, as many as are on the map; for the invented landed house "2 rooms. This ad names only the town, so its room is not on the map."
- **Small, for the PC:** when the phone is turned while the map is open, the part that comes into sight has no prices, and "Search this area" appears only after the map is moved by hand.
- **For the server update:** iPhone builds up to **9** (not 8, as K-229 says) show ads without a distance without station, station map and similar rooms. So give build 10 to the testers before search is updated, if possible.
- **App Store pictures: unchanged.** The smaller size was made again and compared: all ten are the same to the last pixel.
- **Uploaded** 2027-01-02 18:36 with the owner's yes; Apple reported "Upload succeeded". The next upload needs number 11 or higher. Open: the owner tries it on the iPhone, then gives it to the outside testers.
- **For "What to Test":** the text "TestFlight, iPhone build 10" in `docs/store/RELEASE_NOTES.md`, English and Myanmar.
- **Shared files changed:** `docs/store/RELEASE_NOTES.md`.

### 2027-01-02: TestFlight build 9 uploaded, with the nearby rooms

- **Merged** `feature/phase-22-android-beta` (`4d3c3a5`) into this branch (`ff11205`), no conflicts, no new packages: the large map of an ad highlights it ("This room") and shows the other rooms nearby. Apple already has number 8, so this is 9.
- **MISTAKE FOUND AND CORRECTED HERE (Android too): the large map of an ad first searched almost the whole country.** The map library reports "ready" just before it moves to the ad, so `RoomsMap` asked for the rooms of the whole first picture (latitude 1.16 to 1.48). Seen with the live server: near Maxwell no other room was on the map, but the screen reader said "17 rooms" and the sentence "No other rooms in this area" was missing. With more than 50 rooms in Singapore, rooms close to the ad could have been missing. Now the map goes to its place first.
- `flutter gen-l10n` changes nothing, format and analyze clean, 1020 app tests passed without the picture tests (1019 before the correction and its test).
- **Built** with the correction and `--build-number=9`, live server addresses, archived and exported as before. The file is in `apps/mobile/build/testflight/export-9`, not in Git; a build without the correction is in `held-ff11205` beside it.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (9), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, privacy file unchanged, no text that asks for the location, live server addresses and no test addresses.
- **Simulator** (iPhone 18 Pro, live server, signed out), before the correction. Results map: after a price, a tap on "13 rooms" near Serangoon takes the card away; then "12 rooms", then "7 rooms" opens the list. Map of an ad: the ad is highlighted, the others look normal and come apart from it; a price, its card, the ad and back to the same map with the card; a group opens its list; "Search this area"; Back and the swipe from the left edge lead to the ad. Held sideways: highlight, a price, then a group, and the swipe.
- **With the correction** (the app of this build, live server): Maxwell says "No other rooms in this area" at once, Serangoon "11 rooms" upright and "12 rooms" on the wider map held sideways, as many as are on the map. Held sideways also: a price, its card, the ad and back; "Search this area"; a group opens its list.
- **Ad that names only the town:** none on the live server (all 18 rooms have a place). With invented data: no highlight, the sentence that its room is not on the map, and the rooms around the station.
- **VoiceOver, read as text in the simulator, not heard:** every chat message is one item ("You: Hello" with the date, "Seen" at the end); the map of an ad says "This room" with its price, each price or group, and "11 rooms" with the note. Small, for the PC: between the sentences below the map it reads two full stops ("home.. No other rooms"). Hearing it on the iPhone is still open.
- **App Store pictures: unchanged.** The smaller size was made again and compared: all ten are the same to the last pixel.
- **Uploaded** 2027-01-02 18:09 with the owner's yes; Apple reported "Upload succeeded". The next upload needs number 10 or higher. Open: the owner tries it on the iPhone, then gives it to the outside testers.
- **For "What to Test":** the text "TestFlight, iPhone build 9" in `docs/store/RELEASE_NOTES.md`, English and Myanmar.
- **Shared files changed:** `apps/mobile/lib/features/search/ui/rooms_map.dart` (the correction), `apps/mobile/test/features/search/map_test.dart` (its test), `docs/store/RELEASE_NOTES.md`.
- **For the PC:** merge this branch before Android version 35 is built, so that Android gets the correction too.

### 2027-01-02: TestFlight build 8 uploaded, with the map corrections

- **Merged** `feature/phase-22-android-beta` (`17d3a98`) into this branch, no conflicts: the stuck groups, the card, the chosen price held sideways, and the corrections for screen readers. The first build 8 (below) was never uploaded.
- `flutter gen-l10n` changes nothing, format and analyze clean, 1011 app tests passed without the picture tests.
- **Built** from `17d3a98` with `--build-number=8`, live server addresses, archived and exported as before. The file is in `apps/mobile/build/testflight/export-8`, not in Git; the held one is in `held-a82649b` beside it.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (8), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, privacy file unchanged, no text that asks for the location, live server addresses and no test addresses.
- **Map in the simulator** (iPhone 18 Pro, live server, signed out). Upright: "13 rooms" near Serangoon, "12 rooms", then "4 rooms", "7 rooms" and one price apart from each other; "7 rooms" opens the list, a room in it opens its ad, and back leads to the list. After a price, a tap on a group takes the card away. Held sideways: the chosen price is whole; "17 rooms" opens the list at the first tap, since the low map cannot pull them apart.
- **VoiceOver, read as text in the simulator, not heard** (invented account and chat, no server): every message is one item, "You: Hello" with the date as its value, "Seen" at the end; the list says "1 unread message" once; the map says "Map", each price or group, and "18 rooms" with the note; the chosen price is "selected".
- **VoiceOver on the iPhone: open,** for the owner with build 8 (a chat, the map, the filters); short steps were given in the chat, the longer list is `docs/testing/TALKBACK_TEST.md`.
- **Uploaded** 2027-01-02 17:02 with the owner's yes; Apple reported "Upload succeeded". The next upload needs number 9 or higher. Open: the owner tries it on the iPhone, then gives it to the outside testers.
- **App Store pictures: unchanged.** The smaller size was made again and compared: all ten are the same to the last pixel. The script now takes about 5 minutes per size.
- **For "What to Test":** the text "TestFlight, iPhone build 8" in `docs/store/RELEASE_NOTES.md`, unchanged.
- **Shared files changed:** none.

### 2027-01-02: first TestFlight build 8, never uploaded

- **Upload held** by the owner's decision, 2027-01-02, until the PC has fixed the stuck groups of the map (below). Then merge, build again and upload; the number 8 is still free, Apple has not received this build. (Done the same day, see above.)
- **Merged** `feature/phase-22-android-beta` (`a82649b`, Android version 33: the map, ADR-0034) into this branch, no conflicts. Eleven packages for the map were downloaded from pub.dev with the owner's yes (about 8 MB, the versions of `pubspec.lock`).
- `flutter gen-l10n` changes nothing, format and analyze clean, 1005 app tests passed without the picture tests.
- **Built** from `a82649b` with `--build-number=8`, live server addresses, archived and exported as for build 7. The file is in `apps/mobile/build/testflight/export-8`, not in Git.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (8), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, privacy file unchanged, no text that asks for the location, live server addresses and no test addresses.
- **Map in the simulator** (iPhone 18 Pro, live server, signed out, real OneMap pictures): small map on an ad and its enlarge icon; "Map" above the results; a price, its card, the ad and back to the same map; a group; "Search this area"; zoom with two fingers; dark theme; held sideways (the map keeps clear of the camera cut-out). Swiping from the left edge closes the large map.
- **Time of the first map** (read from a screen recording, a picture every quarter or half second): on an ad complete within about 1 s of the tap, with nothing stored; the results map within about half a second. The simulator uses the Mac's fast connection: **not measured on an iPhone**.
- **MISTAKE FOUND, for the PC to fix (Android too): a group of rooms can be stuck.** `_open` in `results_map_page.dart` pulls a group apart while the zoom is below 17, but `_fit` zooms to 16 at most. Rooms in neighbouring squares still share one icon at 16, so a tap on it does nothing, every time, and the list of the rooms never opens. Seen on the live server near Serangoon: "11 rooms" of the 18. Zooming in with two fingers first helps. Idea: for a group let `_fit` go up to `MapConfig.maxZoom`, with a test for two neighbouring squares.
- **Small, for the PC:** the card of a chosen room stays when a group elsewhere is tapped and its room is no longer in sight. Held sideways, the chosen price is cut off a little at the upper edge of the map.
- **App Store pictures made again** with `bash scripts/ios/store-screenshots.sh`: it still fits the new numbers (16 pictures per size); only its header changed, since the map and its logo come from OneMap. Ten per size as before, in `docs/store/app-store/screenshots`: `04-map` is new, `07-rent` is gone. Not uploaded to Apple.
- **For the PC:** the script now takes about 10 minutes per size instead of a few. The shared test ends every picture with `tester.pump(const Duration(seconds: 30))` for the map's timers, and on a simulator that is real waiting. Idea: wait that long only when a map was on the page.
- **Store text:** the map line of Google Play added to the App Store description in English and Myanmar (1540 of 4000 characters).
- **For "What to Test":** the text "TestFlight, iPhone build 8" in `docs/store/RELEASE_NOTES.md`; its Myanmar words for the map and "Search this area" are the ones of the app.
- **Shared files changed:** none.

### 2027-01-02: TestFlight build 7 uploaded

- **Number:** the owner asked for build 6, which is already with the testers; Apple accepts a number only once, so this is 7.
- **Merged** `feature/phase-22-android-beta` into this branch, no conflicts: `3696a73` (Android version 31) and `5e9ac9b` (version 32). The changes of version 30 were in build 6.
- `flutter gen-l10n` changes nothing, format and analyze clean, 982 app tests passed without the picture tests.
- **Built** from the merge `ed86a51` with `--build-number=7`, live server addresses, archived and exported as for build 6. The file is in `apps/mobile/build/testflight/export-7`, not in Git. New since build 6: photos two at a time with "Try again"; similar rooms under an ad; "Show on map" for the nearest station; the newest rooms of the last time without internet; suggested answers in the chat; "The ad already says" in a first message.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (7), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, privacy file unchanged, live server addresses and no test addresses.
- **Simulator, iPhone 18 Pro, live server, signed out:** similar rooms and "More rooms near Serangoon" stand under an ad. "Show on map" opens Safari with the right station (no Google Maps app there); Google first shows a hint for its own app, "Go back to web" is meant to close it. On Safari's very first start in this simulator the page stayed blank, afterwards it loaded twice.
- **Without a connection** (looked at before version 32 was merged, which does not touch these pages; the app with a server address that leads nowhere, over the stored data): the home page shows the kept rooms with their photos, the time and "Try again"; an ad opened from there shows photo, price and station with "No connection" below.
- **Chat, with an invented account and no server:** to "how many people live there? Can I come to view tomorrow?" the advertiser gets "People living there: 2 of 3" from the ad and "Yes. Which day and time suits you?"; a tap puts the answer into the field and sends nothing. In a first message, a chosen question shows what the ad already says.
- **Not tried:** "Try again" for a photo that did not arrive, on an iPhone (covered by tests only). Not known: whether the owner's iPhone has the Google Maps app (K-225).
- **Uploaded** 2027-01-02 13:18 with the owner's yes; Apple reported "Upload succeeded". The next upload needs number 8 or higher.
- **Tested by the owner on the iPhone, 2027-01-02, all worked:** several photos arrive in the order picked; "Show on map" shows the right station; similar rooms under an ad; the last rooms without internet; suggested answers in a chat on the live server; the new texts in Myanmar. Afterwards the owner gave build 7 to the outside testers; it shows "Testing".
- **Shared files changed:** none.

### 2027-01-02: TestFlight build 6 uploaded

- **Merged** `feature/phase-22-android-beta` (`db1b629`) into this branch, no conflicts. `flutter gen-l10n` changes nothing, format and analyze clean, 964 app tests passed without the picture tests.
- **Built** from `db1b629` with `--build-number=6`, live server addresses, archived and exported as for build 5. The file is in `apps/mobile/build/testflight/export-6`, not in Git. New since build 5: errors of the app reported to our server; nearest MRT on every ad page; an ad opens at once; photos kept for 3 days; the texts about names of people in ads and requests.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (6), iPhone only, notifications set to `production`, website links, Firebase settings, encryption answer, live server addresses and no test addresses.
- **Privacy file:** the one in the build is the one in Git. "Crash Data": not linked, no tracking, App Functionality. This fits the code: the report goes without token or account, with platform, build number, kind of error, page pattern and lines of the stack trace only. The live privacy page says the same. The photo store reads file dates, for which Apple asks a reason; Flutter's own privacy file gives it (C617.1), ours needs no entry.
- **Live server:** knows `/feedback/v1/app-errors` (answers 405 to a GET, 404 to an unknown address). No report was sent.
- **Simulator, iPhone 18 Pro, live server, signed out:** the app starts; an ad opened from the list shows photo, price and nearest MRT; an ad opened from a website link names its nearest MRT too; photos are in the app's own temporary folder, and after a restart the same files were used and not written again.
- **For K-223, lines of an iPhone error:** the iPhone build is not obfuscated, unlike Android, so the lines should come with readable names and line numbers and need no `flutter symbolize`. Seen in a small release program on the Mac, whose lines pass the app's filter; not seen from an iPhone yet.
- **Not tried:** a real error report (only release builds send them, so not in the simulator), an ad held back because of a name.
- **Uploaded** 2027-01-02 12:22 with the owner's yes; Apple reported "Upload succeeded". "Crash Data" is saved in the privacy answers in App Store Connect (owner, 2027-01-02); the answers are to be published only after the lawyer.
- **Tested by the owner on the iPhone, 2027-01-02:** still signed in; ads open at once with their nearest MRT, also from a notification or link; the hint about names is in the text step of Post. Afterwards the owner gave build 6 to the outside testers; it shows "Testing".
- **Shared files changed:** none.

### 2027-01-02: TestFlight build 5 uploaded

- **Merged** `feature/phase-22-android-beta` into this branch, no conflicts: `1db096b` on 2027-01-01, `394e49a` on 2027-01-02 (server, website and documents only; the app code is the same in both). `flutter gen-l10n` changes nothing, format and analyze clean, 951 app tests passed without the picture tests.
- **Built** from `394e49a` with `--build-number=5`, live server addresses, archived and exported as for build 4. The file is `apps/mobile/build/testflight/export-5/TohEain.ipa`, not in Git. New since build 4: "For gender" directly below the room type; couples, air-con use and floor in ads; the filter "Couples welcome"; the report choice "Danger or threat".
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (5), iPhone only, notifications set to `production`, website links, privacy file, Firebase settings, encryption answer, live server addresses and no test addresses.
- **Simulator, iPhone 18 Pro, live server, signed out:** the app starts and shows live rooms; "For gender" is open below the room type; "Couples welcome" is under "People" and the server accepts it (looked at on 2027-01-01 with the same app code).
- **Simulator, same code with an invented account and no server:** in Post, "Floor" is on "The home", "Couples" and "Air-con use" on "Move-in and rules"; "Danger or threat" is the second choice when an ad is reported. Looked at in English only. Not tried: sending such a report, the same choice in a chat, an ad published with the new answers.
- **On the owner's iPhone 15 Pro Max** since 2027-01-01, installed from the Mac from `1db096b` (same app code).
- **Uploaded** 2027-01-02 08:17 with the owner's yes; Apple reported "Upload succeeded".
- **Tested by the owner on the iPhone, 2027-01-02:** still signed in; the answers for floor, couples and air-con stay in a draft on the live server after closing the app; "Danger or threat" is in the list (no report sent). Afterwards the owner gave build 5 to the outside testers; it shows "Testing".
- **Server before app:** the PC notes that the report reason `danger` is on the server since 2027-01-01 (`1db096b`), so build 5 can go to testers.
- **`docs/store/app-store/SUBMISSION.md` read:** the menu names in the reviewer notes are the app's own ("Report this chat", "Block", "Your data", "Delete account"), and the notes fit into Apple's 4000 bytes. The screenshots must be compared with the build that is sent.
- **Shared files changed:** none.

### 2027-01-01: test with people outside started

- **Apple approved build 2** in its TestFlight review (the owner's word, 2027-01-01). The owner then gave the external group build 4, which shows "Testing", and sent the invitation with the public link.
- **Plan:** 5 to 10 people for one to two weeks, link limited to 10. People who join through the link appear without a name. Feedback goes to the support address. The link and testers' names do not belong in this file.
- **Meanwhile:** the testers use the live server with real members. Newer builds: see the entries above.

### 2026-12-31: TestFlight build 4 uploaded

- **Merged** `feature/phase-22-android-beta` (`2b62063`) into this branch, no conflicts. Afterwards: format and analyze clean, 944 app tests passed without the picture tests.
- **Built** from `2b62063` with `--build-number=4`, archived and exported as for build 3. The file is `apps/mobile/build/testflight/export-4/TohEain.ipa`, not in Git. New since build 3: nothing covered on the iPhone Duo, the four fixes of the entry below, title and tabs step aside when the keyboard leaves too little room, the message for a refused chat text (filter for offensive content), the sentence about the e-mail after account deletion, App Store instead of Google Play in the update texts.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (4), iPhone only, notifications set to `production`, website links, privacy file, Firebase settings, encryption answer, live server addresses and no test addresses.
- **Uploaded** 2026-12-31 19:32 with the owner's yes; Apple reported "Upload succeeded". No testers were added. The next upload needs number 5 or higher.
- **Tested by the owner on the iPhone, 2026-12-31** (build 4 from TestFlight): still signed in, sending a chat message, a room link tapped in WhatsApp opens the app, and searching for a station with the phone held sideways all work. Not tried: a refused chat message, the e-mail after account deletion.
- **Typing in a chat, held sideways** (the PC's question): looked at with invented messages on an iPhone 18 Pro in the simulator. Field, title and back button stay in sight, so nobody is stuck. Dragging the messages does not close the keyboard, as before, also upright by the code. Not looked at: a smaller iPhone, where the title may step aside.
- **Also looked at:** the merged app signed out on the iPhone 18 Pro (home) and on the Duo folded (home; typing a station sideways).
- **Room links:** the website serves Apple's file with the listing pages since the server update (checked 2026-12-31), and they work on the owner's iPhone, see above.
- **Shared files changed:** none.

### 2026-12-31: Myanmar, large text and keyboard on the iPhone Duo

- **Looked at** in the iPhone Duo simulator, signed out: home, search, results, filters, a room, Post and account in Myanmar; most of them also with Apple's biggest text; the keyboard folded, half open, open and folded sideways. Everything could be read and reached; opening or turning the phone keeps what was typed.
- **Fixed, four small flaws in the shared app code:**
  1. "Show N rooms" covered the station just found when the keyboard left little room (sideways, or very large text). `AboveKeyboard` now hides its bar there until the keyboard is closed. Dragging the page closes the keyboard, on these pages always (the iPhone's number keyboard has no key for it).
  2. "Contact the advertiser" on two lines almost touched the edge of its button; the bottom buttons of a room now have space above and below their words.
  3. "Reset" in the filters was cut off with the biggest text; it now shrinks to fit (`FitText`), and so does "Done" on the pages for choosing stations and areas.
  4. Going to another tab of the place search now closes the keyboard, which belonged to a field out of sight.
- **Shared files changed:** `lib/core/widgets/above_keyboard.dart`; in `lib/features/search/ui`: `area_picker_page.dart`, `filters_page.dart`, `listing_detail_page.dart`, `place_page.dart`, `postal_picker.dart`, `station_picker_page.dart`; tests `above_keyboard_test.dart` and `search_screens_test.dart`. No texts changed.
- **Tested:** 20 new tests, all of which fail with the old code (the keyboard ones run as Android and iOS); format and analyze clean, 940 app tests passed without the picture tests. All four looked at again on the Duo in Myanmar.
- **For the PC:** Android gets the same behaviour; look at typing with a phone held sideways, and run the picture tests. **Done on the PC 2026-12-31:** picture tests pass. On the Android emulator held sideways the field itself was behind the keyboard (412 points high, 252 of them keyboard, 52 clock, 104 title and tabs). Fixed in `page_scaffold.dart`: while the keyboard is open and less than 104 points would be left below it, `PageScaffold` leaves out title and tabs; closing the keyboard brings them back. In a chat that short the safety notice scrolls with the messages (`thread_page.dart`).
- **For the MacBook:** merge `feature/phase-22-android-beta` before the next build, and look once at typing in a chat on an iPhone held sideways: a text field with several lines has no key there that closes the keyboard, and the title with its back button may be away meanwhile.
- **Not looked at:** pages after signing in, sheets from below, a Myanmar keyboard, large text with the phone sideways, and these fixes on other iPhones or Android.

### 2026-12-31: App Store page filled in

- **By the owner in App Store Connect**, nothing sent for review: age rating saved with 18+, price saved (free suggested). Category, content rights, description, keywords and support address are no longer on Apple's list of missing items; what was entered there was not seen here. After the price, only the build should be missing.
- **Suggested, not confirmed yet:** available in Singapore only; the English description without the Myanmar part until someone has checked it (D-20).
- **The build stays empty on purpose** until the lawyer's check, the filter for offensive content and a new build (4 or higher) with that filter and the iPhone Duo fix. Without a build nobody can send the app for review by mistake. Do not click "Add for Review" only to look what is missing.
- **For Apple's reviewers:** notes and a list for the test account were written for the owner in the chat, not in the project. The account: e-mail and password, address confirmed, terms accepted, advertiser profile, an ad **as a draft only**, a saved room and search, and a chat about a real ad of the owner. No invented ad or request goes public on the live server. Its address and password belong only in App Store Connect. Not reported yet whether it exists.
- **Before sending:** sign in with that account, check that the real ad is still online (ads end after 30 days, and are paused when the question about availability stays unanswered), and add the filter to the notes.

### 2026-12-31: iPhone Duo, nothing covered any more

- **Looked at** in the iPhone Duo simulator (iOS 27.3), signed out: home, search, results, filters, a room, account; folded, half open and open. The app fills the screen and keeps its page when the phone is opened or folded. The iPhone project needs no change for it.
- **Was wrong:** the Duo shows camera, clock and Wi-Fi in a column at the top right, which iOS reports as free space over the whole height of that side. Lists did not keep clear of it: the button "Show photo large" was hidden and did nothing, words in the filter hint and on the account page and the end of the search box were covered, tabs and bottom buttons stood to the left.
- **Shared files changed:** new `lib/core/widgets/page_scaffold.dart`: `PageScaffold` in place of `Scaffold` on every page (its content and bottom bar keep clear of the sides, colours reach the edge), `SideSpace`, and `FullWidthTabs` (only iOS, held upright). In 28 page files only the name and an import changed; `home_page.dart` and `app_shell.dart` a little more. **New pages use `PageScaffold`;** a test fails otherwise.
- **For Android:** held upright without anything at the sides, pages are as wide as before (test). Held sideways on a phone with a camera hole, the content now keeps clear of it. Done on the PC 2026-12-31: picture tests pass, and on the Android emulator (camera at the side) nothing is covered.
- **Tested:** ten new tests; format and analyze clean, 920 app tests passed without the picture tests. Afterwards looked at again on the Duo (folded: all six pages; folded sideways and half open: a room; open: home), and home on an iPhone 18 Pro upright and sideways.
- **Stays:** an empty strip below the clock column, because the phone does not tell Flutter how tall the column is.
- **Not looked at on the Duo:** pages after signing in, sheets from below. Keyboard, Myanmar and large text: see the entry above, done later the same day.
- **Idea for later, with the owner:** use the wide open screen better: two cards side by side, a smaller photo on the page of a room (now price and title only show after scrolling).

### 2026-12-31: check against Apple's App Store rules

Compared Apple's App Review Guidelines (version of 2026-10-16) with the code, the documents and the live website. Not every page was tried by hand, and it is no legal advice.

**For the PC to do before the App Store:**

1. **Built on the PC 2026-12-31, words approved by the owner (K-217).** **Filter for offensive content** (guideline 1.2: "a method for filtering objectionable material from being posted"). Today the first ad of each member is checked, and ads and requests with contact details, links or unit numbers are held; requests also for words about protected attributes (`Wanted:ReviewTerms`, English only, K-116). No check for sexual, hateful or threatening words was found, and none at all for chat messages. Suggestion: a word list in English and Myanmar from the settings; ads and requests are held for review, what happens to a chat message is the owner's decision. The Myanmar words need a native speaker.
2. **Built on the PC 2026-12-31, not tried with Apple itself yet.** **End the Apple sign-in when an account is deleted** (5.1.1(v), K-49): Apple says apps should revoke the person's tokens through its REST API. We keep none; according to Apple's WWDC22 session one can be made through its `auth/token` endpoint. Also Apple's own artwork on the button.
3. **Done on the PC 2026-12-31.** **iPhone texts instead of "Google Play"** in `updateNeededMessage` and `updateStoreClosed` (K-210), approved by the owner first.
4. **Checked and built on the PC 2026-12-31 (K-218):** an e-mail when the deletion is asked for and one when it is done. Before, nobody was told when their account deletion was complete; Apple asks for a confirmation when it takes time.
5. **Confirmed on the PC 2026-12-31, waits for the lawyer.** **Old name in the advertiser declarations** (found 2026-12-31, K-77): the fifth one, `own_statement`, still says "ShweEain" instead of "TohEain", in English and Myanmar, in `src/Services/Core/Modules/Profile/ShweEain.Profile.Infrastructure/Declarations/advertiser-declarations.json`. Do not edit version 1, because acceptances name the version: add version 2, best together with the lawyer's changes, since every advertiser then has to accept again. The owner approves the wording first. The app's own texts and the website's do not contain the old name. The Mac does not change `src/**`.

**In order, by the code and texts:** reporting ads, requests and chats; blocking; terms accepted before the first post or message, with "I am 18 or over"; search without an account; account deletion in the app; support address on the website; Sign in with Apple next to Google; notifications optional.

**Decided by the owner 2027-01-01:** the owner answers reports at first; threats, sexual content, children and money scams within 24 hours, the rest within 2 days (`docs/store/app-store/SUBMISSION.md`). **Open for the owner:** an account for Apple's reviewers with an ad, a request and a chat; for the lawyer: "For gender" in ads (K-216, C-12), and whether the name in the App Store fits "Nexa Connect" in the terms. **AI help** stays off until the privacy notice names Anthropic and members agree before anything is sent (5.1.2(i)).

**Age rating, suggested answers** (the owner saved the rating with 18+ the same day):

| Question | Answer |
|---|---|
| User-generated content | Yes |
| Messaging and chat | Yes |
| Social media | No: no feed with likes or comments |
| Advertising | No: nobody pays for ads |
| Parental controls, age assurance | No: only a tick box |
| Unrestricted web access, shared location | No |
| Dating and relationships | No: roommates only |
| Alcohol, tobacco or drug use or references | Infrequent: ads can state a rule about smoking, photos can show a wine glass (corrected, first suggestion was None) |
| Violence, sexual content, profanity, horror, gambling, contests, medical | None |
| Override to higher age rating | **18+** |

The answers alone should give 13+. Apple requires the higher rating when an app's terms have a higher minimum age, and ours say 18. In Singapore, by Apple's announcement, people can download 18+ apps since 2026-02-24 only when Apple has confirmed that they are adults (credit card, ID): say so in the invitation and on the help page.

### 2026-12-31: TestFlight build 3 uploaded

- **Built** from `aabb834` with `--build-number=3`, archived and exported as for build 2 (destination `export`). The file is `apps/mobile/build/testflight/export-3/TohEain.ipa`, not in Git. New since build 2: the picture in notifications and the PC's app changes up to `443bf47` (pinned chats, starred messages, "For gender", message text in notifications).
- **At Apple:** Xcode made store profiles for the app and for the extension, so the app ID `com.toheain.app.NotificationPicture` exists now.
- **Checked:** signature valid (Apple Distribution, app and extension), both 1.0.0 (3), iPhone only, notifications set to `production`, website links, privacy file, Firebase settings, encryption answer, live server addresses and no test addresses.
- **Uploaded** 2026-12-31 11:41 with the owner's yes; Apple reported "Upload succeeded". No testers were added. The next upload needs number 4 or higher.
- **Tested by the owner on the iPhone, 2026-12-31:** still signed in, photo in the notification, pinning a chat and starring a message are fine. The owner did not find the search filter "For gender". It is there: closed, below "People", far down the filter page (checked in the simulator with the same app code).
- **For the PC to decide with the owner:** a better place for "For gender" on the filter page, for Android too.

### 2026-12-31: picture in notifications

- **Merged** `feature/phase-22-android-beta` (`443bf47`) into this branch, no conflicts. Afterwards: texts up to date, format and analyze clean, 910 app tests passed without the picture tests.
- **Built:** the Notification Service Extension `ios/NotificationPicture`, bundle ID `com.toheain.app.NotificationPicture`, with the app's version and number. Google's helper (Firebase Messaging) loads the address in `fcm_options.image`; without a picture, or when it cannot be loaded, the text arrives alone. Each notification has a helper of its own: Google's shared one mixed up notifications that arrive together (seen in the test).
- **Tested:** four tests in `RunnerTests` pass in the simulator (picture attached, no or broken address, eight at once, website link); unsigned release build for iPhone, the extension is inside with the same number, 1.8 MB. The simulator showed a made-up push without starting the extension.
- **On the owner's iPhone 15 Pro Max** (build 3 installed from the Mac, server updated, 2026-12-31): the owner reports that a chat notification shows the ad's cover photo and that a tap opens the right chat. Not reported separately: an ad without a photo, the large view on press and hold.
- **Signed release build** (number 3, with the owner's yes, not uploaded): signature valid. For the extension Xcode took a general development profile (`*`), enough for the owner's iPhone. For TestFlight it has an app ID and a store profile of its own, see above.
- **Through TestFlight** (build 3) it works too, as the owner reports.
- **When Firebase gets a new main version** in `pubspec.yaml`: the Xcode project names `firebase-ios-sdk` from 13.3.0 below 14; raise it there too.
- **Shared files changed:** none for this.

### 2026-12-31: App Store screenshots

- **Made with** `bash scripts/ios/store-screenshots.sh` (new, with `store-pictures.swift`): the eight scenes of Google Play with the same invented rooms and messages, on new, empty simulators that are deleted afterwards; no server, no Node. Apple's font, status bar at 9:41. English and Myanmar, 1206 x 2622 (iPhone 18 Pro, the size Apple requires) and 1320 x 2868 (18 Pro Max), without transparency.
- **The owner's choice, ten per size** (Apple's limit, and it has no Myanmar page): all eight in English plus home and chat in Myanmar, in `docs/store/app-store/screenshots`, numbered in the order for the App Store. The script writes all 32 to `apps/mobile/build/store-ios` (not in Git); after a new run copy the ten by hand. Not uploaded to Apple yet.
- **Without "Contact number confirmed"** (made again the same day): no ad can have this mark while WhatsApp confirmation is switched off (K-79, K-214). **For the PC to do:** the Google Play picture `2-search` still shows it, in English with its old name "Contact verified"; make the pictures again with `scripts/store/screenshots.sh`, the invented ads no longer have the mark.
- **Texts for the App Store page:** `docs/store/app-store/STORE_LISTING.md`; English approved by the owner, Myanmar part waits for the review (D-20). Not entered at Apple yet.
- **iPhone Duo:** from April 2027 Apple requires screenshots of it for apps built with the iOS 27.1 SDK or later, ours included. Looked at on a Duo the same day, see above; the screenshots are not made yet.
- **Shared files changed:** `test/store/store_screenshots_test.dart` (can run on the iPhone simulator; opens the draft itself: since "My ads" stands above the drafts, "6-post" and "7-photos" would have shown the wrong page on the next Android run too), new `integration_test/store_screenshots.dart`. The Android way was tried on the Mac: 16 pictures, "6-post" and "7-photos" right.

### 2026-12-31: TestFlight build 2 uploaded

- **App Store Connect** (by the owner): the app's entry exists, "TohEain: Rooms in Singapore", English (U.K.); Apple does not offer Myanmar for the App Store page. The privacy answers (14 kinds: our 13 and "Other diagnostic data") are filled in, as the owner reports, and not published: that waits for the lawyer.
- **Built:** 1.0.0 (2) with `--build-number=2`, then `xcodebuild archive` and `-exportArchive` (method `app-store-connect`, destination `export`). Xcode created the distribution certificate and the store profile. The files are in `apps/mobile/build/testflight`, not in Git.
- **Tested:** signature valid (Apple Distribution), notifications set to `production`, website links, iPhone only, privacy file inside, live server addresses.
- **Uploaded** 2026-12-31 08:04 with the owner's yes (same export, destination `upload`); Apple reported "Upload succeeded" and processed it the same morning.
- **Installed through TestFlight and tested by the owner on the iPhone, 2026-12-31:** version 1.0.0 (2), sign-in, search, notifications through Apple's production service (arrive, open the conversation, stop after signing out), "Open phone settings". All worked. Only the owner is a tester so far.
- **External test:** the owner sent build 2 to Apple's TestFlight review on 2026-12-31; approved, see the entry of 2027-01-01. Plan: 5 to 10 people for one to two weeks, through a public link limited to 10, created only after Apple approves. The texts (description, what to test, note for the reviewers, invitation in English and Myanmar) were approved by the owner. The reviewers' account is known only to the owner and Apple.
- **If Apple refuses:** likely points are Apple's logo on the sign-in button and ending the Apple sign-in when an account is deleted (both K-49, for the PC).
- **TestFlight account:** the iPhone's TestFlight used another Apple account than the invited one; "View in TestFlight" did not open there.
- **Encryption:** the owner answered "standard encryption algorithms"; Apple asked for no document. From the next upload on, `ITSAppUsesNonExemptEncryption` = false in `Info.plist` answers for the app. This holds only while the app is not offered in France and uses no other encryption (Apple's table). The yearly report to the US government stays open for the lawyer.
- **Shared files changed:** none. The next upload needs number 3 or higher.

### 2026-12-31: iPhone only

- **Decided by the owner:** the first version is for iPhone only. iPad can be added later; after a release for iPad, Apple does not allow taking it away.
- **Changed:** `TARGETED_DEVICE_FAMILY = 1` in the Xcode project (three places). The iPad entries for rotation and icons stay, they do no harm. iPads can still install the app and show it in iPhone format.
- **Tested:** signed release build, the finished app names only the iPhone (`UIDeviceFamily` = 1), signature valid. Not installed on the phone, not tried on an iPad.
- **To add iPad later:** set it back to `"1,2"`, check every page and the share sheet (K-75) on an iPad, and make iPad pictures for the App Store.

### 2026-12-31: VoiceOver and large text

- **Checked** in the simulator, signed out: home, station search, results, filters, an ad, account. Read as text what VoiceOver is given (not heard), and looked at the pages with Apple's largest text (about three times), the station search also in Myanmar. Good: names on all buttons, prices with their basis, "Not stated", pages that grow and scroll.
- **Fixed, on Android too:** the words of tabs were cut off with large text, because Flutter's tab bar has a fixed height (`tabHeight` in `large_text.dart`, used by `place_page.dart` and `saved_page.dart`; there the tabs also scroll sideways with large text). Cards of rooms, room requests and own ads now say that they are buttons. Pages and lists that load now say "Loading" to screen readers (new `core/widgets/loading.dart`, used in 33 places; nothing new to see).
- **Tested:** format and analyze clean; 902 tests passed without the picture tests (11 new; the 7 for tabs and cards were seen failing without the fixes). Simulator: tab words whole at the largest English size and in Myanmar with large text; cards are buttons. "Loading" is proven by the tests only: the server answered too fast to read it in the simulator.
- **On the owner's iPhone 15 Pro Max** (release build of `e4bcc07`, installed over the older one): still signed in after the update; the owner reports that search and VoiceOver work. Not reported separately: how Myanmar sounds, and whether "Loading" was heard.
- **New text, approved by the owner, added on the Mac as an exception:** `loading` = "Loading" / "ဖွင့်နေပါသည်", one line in each `.arb` file, after `tryAgain`.
- **Open:** the thin loading bars inside a page and the small wheels in buttons still say nothing. A long title on a card ends in "…" at the largest size: stays, the ad page shows it in full (owner). Not checked: pages behind the sign-in, how Myanmar sounds in VoiceOver.
- **Shared files changed:** the files named above, `listing_card.dart`, `my_ads_page.dart`, `wanted_widgets.dart`, the pages that show the loading wheel (one line and one import each), the generated text files, `accessibility_test.dart`, new `loading_test.dart`.
- **For the PC to do:** after the merge, run the picture tests and look once at the station search and Saved with large text on Android.

### 2026-12-31: privacy file and encryption question

- **Privacy file:** `ios/Runner/PrivacyInfo.xcprivacy`, list approved by the owner: 13 kinds of data, all linked to the person, only for the app's functions, no tracking. Taken from the privacy notice and `docs/store/google-play/DATA_SAFETY.md`; change them together. Our own Swift code calls none of the functions for which Apple asks a reason; the packages bring their own files.
- **Privacy answers in App Store Connect** (the owner gives them): the same list, and "Other diagnostic data", which Google's notification packages declare.
- **Encryption, suggestion:** Flutter brings its own standard encryption (BoringSSL) for https, so "only the encryption of Apple's system" is not right; the answer is standard algorithms. By Apple's table a document is then needed only for the App Store in France: leave France out. `ITSAppUsesNonExemptEncryption` was set after the first upload, see above.
- **Tested:** signed release build contains the file. Not uploaded, so not checked by Apple.
- **Open for the owner and the lawyer:** whether the yearly report to the US government, which Apple mentions, is needed.
- **Shared files changed:** none. **For the PC to do:** check how long the server keeps internet addresses (log files, sign-in events); they are in the list under "other data" to be safe.

### 2026-12-31: font of small text, button above the keyboard

- **Font, cause:** Material names Apple's font `CupertinoSystemText` for small text, but Flutter's engine (`platform_mac.mm`) registers only `CupertinoSystemDisplay`. The next font in our list was the Myanmar one, which has Latin letters too. **Fix:** on iOS only, `.AppleSystemUIFont` comes before the Myanmar font (`typography.dart`). Android: unchanged.
- **Keyboard, cause:** Flutter leaves a `bottomNavigationBar` behind the keyboard, on Android too. **Fix, on both systems** (owner's yes): new `AboveKeyboard` around the "Show … rooms" bar in `place_page.dart` and `filters_page.dart`. The steps of an ad did not need it: the frame of the tabs already makes the room (now covered by a test).
- **Tested:** format and analyze clean; 891 tests passed without the picture tests (11 new). Simulator: small text in Apple's font on the home page; "Show 12 rooms" right above the keyboard while typing a station. Myanmar text was compared in a small trial page only: same letters as before. Not tried by hand: the filter page.
- **Shared files changed:** `lib/core/design/typography.dart`, new `lib/core/widgets/above_keyboard.dart`, `place_page.dart`, `filters_page.dart`; tests `above_keyboard_test.dart` (new), `design_tokens_test.dart`, `app_shell_test.dart`.
- **For the PC to do:** after the merge, run the picture tests (not possible on the Mac) and try once on an Android phone: type a station and a price, the button stays above the keyboard.

### 2026-12-31: room links

- **Done:** `SceneDelegate.swift` keeps a website link that iOS opens with the app and hands it over on channel `shweeain/links`; entitlement `applinks:toheain.com`. Xcode switched on Associated Domains for the app ID at Apple. Which links open what is decided by the shared code, as on Android.
- **Tested:** in the simulator a link to a live room, given to the running app by a temporary test, opened that room; new test in `ios/RunnerTests` (the link arrives once, other activities are ignored); format and analyze clean, 880 app tests passed without the picture tests; signed release build contains the entitlement (not installed).
- **Not tested:** a real tap on a link, and a link that starts the closed app. Both need the server setting: the website's file answers 404 (2026-12-31).
- **Run the iPhone test** in `ios`: `xcodebuild test -workspace Runner.xcworkspace -scheme Runner -destination 'id=<simulator>' -derivedDataPath ../build/ios-test`. GitHub does not run it.
- **Shared files changed:** comments only, in `link_source.dart` and `app_links.dart`.
- **For the PC to do, in this order:** (1) `apps/web/src/lib/app-links.ts`: the Apple file also lists `/my/mrt/*` and `/en/mrt/*`, which the app does not open; leave only the listing pages, otherwise a tapped MRT link opens the app and shows nothing. (2) `infrastructure/server/docker-compose.yml` does not pass `SHWEEAIN_APPLE_APP_ID` to the website yet; the value is `<team ID>.com.toheain.app`, and the team ID is already in the server's `.env` (`APPLE_TEAM_ID`). (3) Update the server with the owner's yes. Then install the app again on the iPhone and tap a link.

### 2026-12-31: app version and update message

- **Done:** channel `shweeain/app_info`, method `version`, in `AppDelegate.swift`. The app compared every phone with the server's numbers for Android; an iPhone now reads only an entry `ios` and, while there is none, shows no message.
- **Tested:** the account tab in the simulator shows "1.0.0 (1)"; format and analyze clean; 880 tests passed without the picture tests (2 new in `app_update_test.dart`: each phone follows only its own numbers). The message itself was seen in tests only.
- **Open:** `openStore` has no iPhone code until the App Store page exists; "Update" would only say that the store did not open. Every iPhone build so far is number 1: from TestFlight on, count up with `--build-number`.
- **Shared files changed:** `lib/core/app_info/app_update.dart`, `app_version.dart` (comment), `test/helpers/fake_api.dart`, `test/features/update/app_update_test.dart`.
- **For the PC to do:** `GET /profile/v1/app-versions` needs an `ios` entry like `android` (`AppVersionEndpoints.cs`, settings); keep it 0 until the app is in the App Store. The texts `updateNeededMessage` and `updateStoreClosed` name Google Play: the iPhone needs its own, English and Myanmar, approved by the owner.

### 2026-12-30: website pages and WhatsApp

- **Done:** channel `shweeain/web_page` in `AppDelegate.swift`; it opens web addresses only (`https`, `http`).
- **Tested** in the simulator: "Terms of use" opens in Safari, with the way back to the app. Help and the privacy notice use the same code, not tapped. **Open:** WhatsApp on the real iPhone. The button cannot be seen yet: WhatsApp confirmation is not switched on on the server (`WHATSAPP_SETUP.md`; its address answers 404, checked 2026-12-30), so no ad has a confirmed number. Try it once it is on.
- **Shared files changed:** none. The comment in `lib/core/share/web_page.dart` still says that iOS has no code for it; correct it with the next change there.

### 2026-12-30: push, app part

- **Tested:** format and analyze clean; 878 tests passed without the picture tests (7 new in `firebase_push_source_test.dart`); signed release build with the push entitlement and the Firebase file, installed and started on the iPhone 15 Pro Max.
- **Owner, same evening:** the iPhone asked for permission after sign-in; the Apple key is uploaded to Firebase (the owner's word; sandbox only or both is not noted).
- **Tested by the owner on the iPhone, 2026-12-31 after 08:00** (build of `e4bcc07`, Apple's sandbox): with the app closed, a message from the other account arrived; a tap opened the conversation; nothing arrived after signing out. The same in the TestFlight version, see above.
- **Shared files changed:** `lib/features/notifications/data/firebase_push_source.dart`. **For the PC to do:** after the merge, try push on an Android phone once (no change expected; a test covers it).

### 2026-12-30: code read for push

- See the push section above.
- **Also found:** the website pages and WhatsApp did not open from the iPhone app (fixed the same day, above). Still without iPhone code: the app version (`shweeain/app_info`, K-210) and room links (`shweeain/links`, K-132); both added 2026-12-31.

### 2026-12-30: first start on a real iPhone

- **Done:** `Debug.xcconfig` and `Release.xcconfig` read the optional `Signing.xcconfig`. Xcode made the development certificate and profile for `com.toheain.app` and registered the phone.
- **Tested:** signed release build without errors; installed on an iPhone 15 Pro Max (iOS 27.3), started and still running after 8 seconds. The owner then tried a list on the phone and reported "Everything worked": icon and launch screen, search and opening a room with photos, sign-in with password, still signed in after closing the app, sign-out, Myanmar. Google and Apple sign-in were optional on that list and not named in the answer.
- **How to repeat**, from `apps/mobile`, phone connected and unlocked: `flutter build ios --release --config-only` with the three `--dart-define` of "First goal"; then in `ios` `xcodebuild build -workspace Runner.xcworkspace -scheme Runner -configuration Release -destination 'id=<phone>' -derivedDataPath ../build/ios-device -allowProvisioningUpdates -allowProvisioningDeviceRegistration`; then `xcrun devicectl device install app --device <phone> <Runner.app>`.
- **Good to know:** a debug build does not start by itself from the home screen of a real iPhone, so use release.
- **Shared files changed:** none. **For the PC to do:** nothing.

### 2026-12-30: checks on the Mac

- Formatting and `flutter analyze`: clean. Tests: 871 passed, 16 skipped, 16 failed. All 16 are picture tests (`golden_test.dart`); two pairs compared by eye show the same content and layout, with slightly bolder letters on the Mac. No Dart code was changed on this branch.
- `scripts/check-repo.ps1` not run: no PowerShell on the Mac; GitHub runs it after the push.

### 2026-12-30: icon and launch screen

- **Done:** all icon sizes drawn from the design in `assets/icon/app_icon.svg`, without transparency (an App Store rule); launch screen with the golden house on the icon's green instead of an empty white page. New script `scripts/ios/make-icons.swift`; run it again after a change of the design.
- **Tested** in the simulator: icon on the home screen and app start on the iPhone 18 Pro (light and dark) and on a clean iPhone 17e (light).
- **Good to know:** where an earlier build was installed, iOS showed its stored launch picture (green without the house) for a moment. On the clean iPhone 17e the house is there from the start.
- **Not tested:** iPad, real iPhone.
- **Shared files changed:** none. **For the PC to do:** nothing.

### 2026-12-30: sign-in

- **Done** in `ios/Runner/Info.plist`: return address for sign-in and sign-out; `CFBundleName` is now "TohEain" (Apple's question before sign-in said "shweeain_mobile").
- **Tested** in the simulator against the live server: the owner signed in and out by hand, both worked. After a restart the app was still signed out. Apple's question shows "TohEain"; Cancel returns to the app.
- **Token cache checked:** the README of `flutter_appauth` warns that iOS may keep the access token in `Cache.db`. After the owner's sign-in and sign-out that file had no entries, and no file of the app held a token. Keycloak answers with `no-store`, so no code was added. Check again if that header ever changes.
- **Not tested:** renewing the sign-in after a longer time. (Staying signed in after a restart: worked on the real iPhone, see above.)
- **Shared files changed:** none. **For the PC to do:** nothing.

### 2026-12-30: first goal reached

- **Done:** Dart packages from the lock file, Swift packages from GitHub, first debug build for the simulator, with no change to app code or iOS settings.
- **Tested** by hand on the iPhone 18 Pro simulator (iOS 27.3) against the live server, signed out, in English: start, newest rooms with photos, station search "Serangoon" (6 rooms within 1 km), one ad opened. Nothing was posted or sent.
- **Not tested:** Myanmar, dark mode, iPad, real iPhone, release build.
- **New files:** two identical `Package.resolved` (in `Runner.xcodeproj` and `Runner.xcworkspace`), made by Xcode. They fix the versions of the Swift packages, so they belong in Git.
- **Seen, not fixed:**
  - (Fixed 2026-12-31.) Small text looks like the bundled Noto font, while titles are in Apple's font. `lib/core/design/typography.dart` expects Apple's font for all Latin text. Cause not checked.
  - (Fixed 2026-12-31.) While typing a station, the keyboard covers the button "Show … rooms"; the search key closes the keyboard and the button is back. Whether Android does the same is not known.
- **Shared files changed:** none. **For the PC to do:** nothing.
