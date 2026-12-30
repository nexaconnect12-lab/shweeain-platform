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

The folder `apps/mobile/ios` came with the project and **was never built** (K-03).

Exists: app ID, name, both languages, photo and camera texts, iOS 15.0 as the oldest version. Sign-in with password, Google and Apple works on the live server's sign-in page (Apple tried by the owner 2026-12-30), and the app uses that page.

Missing or unknown:

1. **First build.** Nothing is known about errors.
2. **Firebase settings.** There is no `GoogleService-Info.plist` (git-ignored), and `Firebase.initializeApp()` runs at start (`lib/features/notifications/data/firebase_push_source.dart`). On Android a missing file means "no push"; whether the iPhone app then starts or crashes is **not checked**.
3. **Sign-in.** `Info.plist` has no `CFBundleURLTypes`; the README of `flutter_appauth` shows it for the address `com.toheain.app:/oauthredirect`. Check sign-in **and** sign-out.
4. **Icon and launch screen**: check that they are TohEain's (`apps/mobile/assets/icon`), not Flutter's.
5. **Signing**: no team is set. Needed for a real iPhone, not for the simulator.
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

On the PC 887 tests pass and 16 are skipped. `scripts/check-repo.ps1` needs PowerShell; GitHub runs it, and the app's checks, after each push.

## Log of the MacBook (newest first)

Date, what was done, what was really tested, shared files changed, what the PC has to do.

- (nothing yet)
