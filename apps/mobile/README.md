# TohEain mobile app

Flutter app for iOS and Android (ADR-0007): Flutter 3.50.3 stable, Riverpod, go_router, `my` and `en`.
Design system: `docs/ui-ux/DESIGN_SYSTEM.md`.

## Run

```powershell
cd apps/mobile
flutter pub get
flutter emulators --launch Pixel_10a
flutter run
```

Gradle uses the NDK version Flutter asks for (`flutter.ndkVersion`, 28.2.13676358 with Flutter 3.50.3). A machine
with only another NDK installed names it, for example:

```powershell
flutter build apk --debug --android-project-arg=shweeainNdkVersion=30.0.16248370
flutter run --android-project-arg=shweeainNdkVersion=30.0.16248370
```

If the emulator stops with "unknown skin name" after the Android SDK has moved, start it with
`emulator -avd Pixel_10a -skindir <sdk>\skins -skin pixel_10a`, or recreate the device in Android Studio.

### API address and market (build settings, never in code)

| Setting | Meaning | Default |
|---|---|---|
| `SHWEEAIN_API_BASE_URL` | The gateway. Without it, Search says "Search is not set up" | none |
| `SHWEEAIN_COUNTRY` | Market sent with every search | `SG` |
| `SHWEEAIN_CURRENCY` | Currency of amounts typed in filters | `SGD` |
| `SHWEEAIN_SEARCH_PAGE_SIZE` | Results per page (1–50) | `20` |
| `SHWEEAIN_AUTH_ISSUER` | Keycloak realm URL for sign-in (Phase 12). Without it, Account says sign-in is not set up | none |
| `SHWEEAIN_AUTH_CLIENT_ID` | Keycloak client | `shweeain-mobile` |

Against the local stack (`infrastructure/docker/README.md`, gateway on port 5110), from the emulator:

```powershell
flutter run --dart-define=SHWEEAIN_API_BASE_URL=http://10.0.2.2:5110
```

`10.0.2.2` is the development computer as seen from the Android emulator. Plain `http` works only in debug builds and
only to `10.0.2.2` or `localhost` (`android/app/src/debug/res/xml/network_security_config.xml`); profile and release builds accept
only `https` and treat an `http` address as not set up. Sign-in against the local Keycloak (port 58080) needs the
browser on the emulator to reach `localhost`, because tokens must carry the realm's own issuer URL:

```powershell
adb reverse tcp:58080 tcp:58080
```

```powershell
flutter run --dart-define=SHWEEAIN_API_BASE_URL=http://10.0.2.2:5110 --dart-define=SHWEEAIN_AUTH_ISSUER=http://localhost:58080/realms/shweeain
```

Sign-in opens the system browser (Chrome on the emulator; complete Chrome's first-run screen yourself once). The
redirect is `com.toheain.app:/oauthredirect` (the Keycloak client allows only this; another application ID needs a new client redirect and a matching `AuthConfig`). A phone on USB can use `adb reverse tcp:5110 tcp:5110` and
`http://localhost:5110`. Tests never use the network: `test/helpers/fake_api.dart` answers with synthetic data.

The Android application ID defaults to `com.toheain.app` (proposed, D-02); another environment passes
`-PshweeainApplicationId=<id>` to Gradle. iOS needs a Mac (K-03).

## Release build for Google Play

```powershell
pwsh scripts/android/new-upload-key.ps1     # once; keep a private copy of the key and key.properties
pwsh scripts/android/build-release.ps1 -ApiUrl https://api.DOMAIN -IssuerUrl https://login.DOMAIN/realms/shweeain -WebUrl https://DOMAIN -BuildNumber 1
```

Every upload needs a higher build number. Keep `build/symbols/<number>`: without it crash reports of that build cannot be read.

## Check

```powershell
flutter analyze
dart format --output=none --set-exit-if-changed lib test
flutter test                         # all tests, golden images included
flutter test --exclude-tags golden   # what CI runs (.github/workflows/ci-mobile.yml)
```

Golden images (`test/golden/goldens/`) are made on Windows. After an intended visual change, run
`flutter test --tags golden --update-goldens` and look at every changed image before committing.

## Test against the real services

```powershell
flutter emulators --launch Pixel_10a
node scripts/e2e/run.mjs             # from the repository root
```

The runner starts its own containers and services (ports 58xxx), makes two members, builds the app as
`com.toheain.app.e2e`, runs `integration_test/app_test.dart` and removes everything again. The local stack and an
installed TohEain app are not used. `up`, `test` and `down` do the parts one by one, to work on the test. It needs
Docker, about 3 GB of free memory and `ANDROID_HOME` (or `adb` on the PATH); `E2E_NDK_VERSION` names another NDK.
Always start it this way: `flutter test integration_test` would build the normal app ID and remove an installed
TohEain app with its data.

## Strings

`lib/l10n/app_en.arb` and `lib/l10n/app_my.arb`; `flutter gen-l10n` writes `lib/l10n/generated/` (committed, checked
by CI). Every string exists in both files. Myanmar text is Unicode only and is a draft until the native-speaker review
(D-20).

## Structure

```text
lib/
  app/            app root and routes
  core/design/    tokens, typography, theme, contrast
  core/format/    money, distance, date formatting
  core/settings/  language and appearance
  core/widgets/   design-system components
  features/       shell (tabs), account, gallery
  l10n/           strings (ARB) and generated code
```

Font: Noto Sans Myanmar, SIL Open Font License 1.1 (`assets/fonts/noto_sans_myanmar/OFL.txt`).

Kotlin incremental compilation is off (`android/gradle.properties`): its caches fail when the project and the pub
cache are on different Windows drives, which broke the `share_plus` build (K-74).
