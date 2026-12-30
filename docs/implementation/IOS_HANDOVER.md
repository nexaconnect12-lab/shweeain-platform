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
4. **Icon and launch screen.** Done 2026-12-30: both were still Flutter's, now TohEain's (`scripts/ios/make-icons.swift`). Look approved by the owner the same day. Open: dark and tinted icon versions (optional).
5. **Signing.** Development signing works since 2026-12-30 (automatic, by Xcode). The team ID is only in `ios/Flutter/Signing.xcconfig`, git-ignored; do not choose a team in the Xcode project, that writes it into a public file. Open: signing for TestFlight and the App Store.
6. **Push**: key for Apple's push service in Firebase, capability, permission question, picture in the notification. A real iPhone is needed for a reliable check.
7. **Room links** (K-132): associated domains; the website serves `apple-app-site-association` once `SHWEEAIN_APPLE_APP_ID` is set on the server (K-84).
8. **Update message** (K-210): no version is read on the iPhone and no store address is set.
9. **App Store rules**: end the Apple sign-in when an account is deleted, Apple's own logo on the button (both K-49), privacy manifest, export compliance answer, privacy answers, screenshots, a reviewer account.
10. **VoiceOver** (K-179) and the iPad share sheet (K-75).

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
  - Small text looks like the bundled Noto font, while titles are in Apple's font. `lib/core/design/typography.dart` expects Apple's font for all Latin text. Cause not checked.
  - While typing a station, the keyboard covers the button "Show … rooms"; the search key closes the keyboard and the button is back. Whether Android does the same is not known.
- **Shared files changed:** none. **For the PC to do:** nothing.
