# ADR-0007 Flutter mobile stack
Status: Accepted · 2026-12-16 (owner approval of Phase 00)
**Decision:** Flutter (stable channel), Riverpod, GoRouter, `flutter_secure_storage`, `flutter_localizations` + ARB files, adaptive Material 3 and Cupertino widgets, FCM (APNs through FCM), and `flutter_appauth` for PKCE. Myanmar font: Noto Sans Myanmar (OFL licence) bundled.
**Consequences:** One codebase. iOS builds need macOS and Xcode (blocker until a Mac is available, K-03).

**Note 2027-01-02, Latin font on Android (owner: "Keep Inter", after before-and-after pictures):** Inter 4 (SIL OFL 1.1) instead of Roboto. Reason: the owner likes Apple's font, whose licence allows it only on Apple devices; Inter looks similar and is free. iOS keeps Apple's font, Myanmar text stays Noto Sans Myanmar. Source: the variable font of Google Fonts (`github.com/google/fonts`, `ofl/inter`), one file for all weights and sizes. Cost: letters are up to about 8 % wider, so some texts need one more line. The file is also in the iPhone app, unused, as Roboto was: Flutter lists fonts for all platforms together.
