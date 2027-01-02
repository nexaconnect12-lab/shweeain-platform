# Session Handover

## Session 2026-12-26 (48) — Phase 22, Android part, in progress (Claude Code, Windows)

**Started by owner 2026-12-26** on branch `feature/phase-22-android-beta` (holds the uncommitted work of session 47 too). Owner's choices: buys a domain; test server prepared now, rented later; simple icon drawn here; AI help off in the first test; both store accounts in the owner's own name, Google's is being checked.

**Two gaps closed (2027-01-02, owner's "Start the two gaps"), built and tested, new texts shown to the owner, not pushed, not on the server:** (1) the download by link has saved rooms and searches (K-204, ADR-0032, T-121; `SavedItemsTicket`, `InternalSavedEndpoints`); (2) a refused form of the staff portal keeps what was typed (K-187, K-189; `apps/admin/src/lib/kept.ts`, `takeKept`). Tests: .NET 1,489 (489 integration), website 113 unit and 159 browser, portal 126 unit and 116 browser (one accessibility test failed once while all suites ran together: the style sheet was probably not loaded yet; all 62 of them passed when repeated). Server update: pull (the compose file gives `core` the existing `SEARCH_CURSOR_KEY`; nothing new in `.env`), build and start `core search web admin` together, no migration.

**Map in the app (2027-01-02, owner's "Build the map", ADR-0034), texts approved, waits for the server update:** `lib/core/map`, `place_map.dart`, `results_map_page.dart`; search sends positions. Server update now: build `migrate core search web admin`, run `migrate`, start `core search web admin`; then app version 33. The owner asks OneMap in writing (K-227).

**Ads that name only the town (2027-01-02, K-228 and K-229; owner: "Close gaps and merge"), merged from `claude/trusting-bassi-5982d5`, on the server since 2027-01-02 (`edfbde6`; the live site has no such ad yet, so only flats could be checked there):** landed, shophouse and other are not found by map area, point or postal code, in results, count and alerts; stations find them within 1 km or not at all; no distance to them anywhere. App and website show a station without a distance; no new text. Server update: build `web`, `search` and `indexer` (it matches the alerts); start `web` **before** `search` and `indexer`, no migration. Old app versions show these ads without the station. Tests: .NET 1,466 (487 integration), app 1,037 (16 skipped), website 113 unit and 159 browser. Speed on many ads not measured. What is left: K-229.

**"Ready for testers", parts 1 and 2 (owner 2027-01-02: start):** part 1, screen reader: corrections in `thread_page`, `conversations_page`, `inbox_page`, `results_map_page`, `place_map`, `base_map`, `filters_page`, tests added, app tests passed; new text "Notification settings" approved by the owner; `docs/testing/TALKBACK_TEST.md` is for version 34. Part 2, speed on the owner's vivo: waits for the phone by cable. The map (`a82649b`) is on the server since 2027-01-02; live pages and GitHub checks were right.

**iPhone build 11 is the newest (next 12), 2027-01-02:** in TestFlight with the new icon, made from `bf12e2c`; the iPhone's branch is merged here up to `c1f8c6c` (documents and two App Store pictures). The owner uploads `05-room` to App Store Connect in both sizes. **The server runs `df91c7e` since 2027-01-02:** website, browser tab, pictures of shared links and sign-in page show the new icon (checked live; `keycloak` and `web` restarted). After a later change of the sign-in theme: restart `keycloak` directly after `git pull`. The owner says the lawyer finds everything else good too; the answers in writing are awaited before the documents say so.

**New icon released for use, 2027-01-02:** the owner reports that the lawyer checked it for similar trademarks and that it can be used. Merged here (ADR-0030); first in Android version 39 and iPhone build 11, which brings Apple's share sign too. Together with the apps: `web` and the sign-in theme on the server (Keycloak must restart; `toheain-4.css`, `logo-2.svg` and `favicon-2.ico` have new names, so browsers fetch them); the owner uploads the store pictures and Google's sign-in logo (Google checks that logo again and shows the old one until then). Social media keep old pictures of shared links for some days. Tests before the push: app 453 + 599, website 113 + 159, sign-in server 42. The owner confirmed version 39 on both phones (2027-01-02: "version 39 works on both phones"); not uploaded to Google Play. Next Android number 40. The Play Store pictures wait, like every upload there, for Google's approval of build 9.

**Android version 38 (2027-01-02): English text in Inter** (ADR-0007, owner: "Keep Inter"), old icon. The owner's map test with version 37 passed ("map works"). Also in 38: whole tab names with large text, bold unread titles in Myanmar.

**iPhone build 10 (replaced by build 11); merged here with its map correction (`437e651`), 2027-01-02.** The two small points of its notes (turning the phone, two full stops) are corrected on the PC with tests. Android 35 and 36 have the mistake of the country-wide first question: version 37 replaces them. The iPhone gets the two small points with build 11.

**Nearby rooms on the large map of an ad, 2027-01-02 (texts approved by the owner):** owner's choices: all rooms, rooms around the station for ads that name only the town, the opened ad highlighted. Shared part `rooms_map.dart` (results map and `PlaceMapPage`), address `/search/listing/<id>/map`; the page now stands inside the tabs, as an ad opened from it must. No server change. Goes into Android version 35 and the next iPhone build.

**Map corrections from the iPhone's entry "build 8 prepared, not uploaded" (`35cbe39`), 2027-01-02:** groups, card and sideways icon corrected with four tests; the store picture test waits 30 seconds only after a page with a map. MacBook: merge, then build 8 again. `35cbe39` is merged here.

**Closed test prepared (2027-01-02), texts and pictures approved by the owner:** `docs/store/RELEASE_NOTES.md` (Google Play and TestFlight), `TESTER_CHECKLIST.md` (map, filters, reminder after a week), one more line in the Play listing, eight new store pictures per language. MacBook: `store_screenshots_test.dart` has new numbers (`3-map`, `4-room`, …, no `6-post`), still 16 pictures; the App Store text has no line about the map yet.

**Website and staff portal (2027-01-02, owner's "Build all three"), texts approved, waits for the server update:** similar rooms and "Show on map" under an ad; feedback can be deleted; six more fields in Settings. Server update: build `migrate core web admin`, run `migrate`, start `core web admin`. Version 32 is built (`build/phone-test/toheain-test-32.apk`, `build/play/toheain-32.aab`, from `5e9ac9b`), the owner has the file; next number 33.

**iPhone build 7 (app changes of Android versions 31 and 32) is with the outside testers since 2027-01-02**, tested by the owner; "Crash Data" saved in App Store Connect. Next iPhone number 8: gets the map (Android version 33).

**Suggested answers in the chat for version 32 (2027-01-02, owner's "ready made answers like Microsoft Teams for every message"), built and tested (app 998 passed, 16 skipped; the long emulator test passed), texts approved by the owner, no server update needed:** `topicsOf`/`suggestReplies` in `reply_suggestions.dart` (words, on the phone, no AI), `_Suggestions` above the field for both people; `_FromTheAd` under the ready-made questions. An automatic greeting from the advertiser was suggested for after the closed test. Version 31 is built (`build/phone-test/toheain-test-31.apk`, `build/play/toheain-31.aab`, from `3696a73`), the owner has the file; next number 32.

**Four app improvements for version 31 (2027-01-02, owner's "Build all four"), built and tested (app 991 passed, 16 skipped; the long emulator test passed on its second run: the first closed the app before a chat message was sent, the test now waits for that), texts approved by the owner, no server update needed:** (1) photos two at a time, "Try again" for those that did not arrive (`PhotoUploads`, `addPhotos` in `post_state.dart`); (2) similar rooms under an ad (`similarRoomsProvider`, `_SimilarRooms`; asked with `counted=false`, when that part of the page is reached); (3) "Show on map" for the nearest station (`_Nearest`, K-225); (4) newest rooms of the last time without internet (`room_store.dart`, 3 days, K-224), and an ad from a list stays readable. The iPhone gets them with its next build after the merge.

**Four app improvements for version 30 (2027-01-02, owner's "Build 1 to 4"), built, tested, texts approved, on the server since 2027-01-02 (`db1b629`, with the name check); version 30 built (`apps/mobile/build/phone-test/toheain-test-30.apk`, `build/play/toheain-30.aab`) works on both Android phones (owner, 2027-01-02), not uploaded to Google Play while build 9 is under review; next number 31:** (1) errors inside the app are reported to our server (`error_reporter.dart`, `POST /feedback/v1/app-errors`, migration `AppErrors`, portal page `/app-errors`, 90 days; T-119, K-223); (2) nearest MRT on every ad page, app and website; (3) an ad opens at once with what the results showed; (4) photos kept on the phone for 3 days (`photo_store.dart`, K-224): on the emulator the second start of the app downloaded 18 KB instead of 239 KB. Trial release build on the emulator against the live server: ad from the list and from a link opened, a trace of a release build read back with `flutter symbolize`. Server update: build `core migrate web admin` with the migration, **before** version 30 goes out (an older server only answers 404 and the app ignores it). **For the iPhone:** `PrivacyInfo.xcprivacy` got "Crash Data" (not linked); with build 6 the owner adds the same answer in App Store Connect, and for Android the answers in `DATA_SAFETY.md` in Play Console with version 30.

**Name check (2027-01-02), built and tested, texts approved by the owner, on the server since 2027-01-02 (`db1b629`):** `PersonNames` and `AdTextScreen` in Core.Api (`Moderation/`), reason `name_in_text` in Listing and Wanted, three app texts (`reviewNameInText`, `textNoContactHint`, `wantedDescriptionHint`). Server update: build `core` only, no migration. App part with version 30 / iPhone build 6.

**Restore practice done (2027-01-02):** real backup on a rented server, about 36 minutes, passed; practice server deleted. Result and the one finding (search list: rebuild it after a restore) in `DISASTER_RECOVERY.md`, section 7. Left of K-196: `prepare real` with real addresses and e-mail.

**App version 29 works on both Android phones** (owner, 2027-01-02); not uploaded to Google Play while build 9 is under review. Next number 30. iPhone build 5 (from `394e49a`, same app code) works on the owner's iPhone and is with the outside testers since the same day (`IOS_HANDOVER.md`). Next iPhone number 6.

**Security check (2027-01-02), on the server since 2027-01-02 (`394e49a`, GitHub checks passed), checked live from outside:** fixes T-115 to T-118, see K-220. `/_next/image` and the portal's sign-out address answer 404, pages, photos, header picture and pictures for shared links work. The limits themselves were not tried on the live server. `SEARCH_ENGINES` stays empty until launch day (K-89 first).

**Built, not committed:** app icon (`apps/mobile/assets/icon`); `scripts/android` (upload key, signed release build); client addresses through trusted proxies (`Proxy:TrustedNetworks`); test server `infrastructure/server` with README (ADR-0028, proposed); SMTP settings in the realm file; `docs/store` (listing in two languages, data safety, privacy notice draft, icon, banner).

**Release app:** a bundle and an APK signed with a throwaway key; starts on the emulator and shows "No connection" without a server.

**Server trial on this computer** (own network, invented data, removed afterwards), through https: register, confirm by e-mail, sign in, post with photo, approve in the staff portal with a one-time code, find in search, see on the website, export data, sign out everywhere. Limits for each visitor; Keycloak console and master realm 404; back 25 s after killing everything; encrypted backup read back.

**Real stations and towns** (ADR-0029, owner's yes 2026-12-26): `singapore-v1.json` with 187 stations, 9 lines, 55 towns, imported into the local database beside the invented ones. Postal codes come from OneMap once the owner has an account: locally `Location:OneMap:Email` and `Password` in the user-secrets of Core.Api, on the server `ONEMAP_EMAIL` and `ONEMAP_PASSWORD`. Migration `AreaBoundaryAndAddressLookup`. `Core.Tools` now finds its settings from any folder.

**Tests after it:** .NET 1,196 (374 integration), app 729, website 57 unit and 73 browser tests; coverage check passed. Portal unchanged, not rerun. **OneMap tried in the app** with the owner's account: right address, town and nearest station for five real codes, "not found" for an unknown one. Found and fixed: a shop or tenant name became the building name; the app said "Only you see the address" although ads show street and building name.

**Tests before it:** .NET 1,179 (357 integration), app 726, portal 117 unit, website 57 unit; coverage check and synthetic backup drill passed. In the first full run one integration test failed: the test hosts read whichever `appsettings.json` was built last. Fixed in `DatabaseFixture`; all integration tests then passed. Portal and website browser tests were not rerun in this part.

**Phone notifications work on the owner's vivo V21e** (first seen 2026-12-27 after 08:00, K-122): the server runs commit fcbc4a5 (an unread conversation notifies again after 15 minutes; messages held back at night go out as one push). Build 7 from Google Play works on the vivo and the Redmi (which was in silent mode). A tap opens the conversation and nothing arrives after signing out: the Android device test is complete. **App change, not committed:** in the background the app closes its live connection and marks nothing read (before, an open conversation did, and the sender saw "Seen"), and the notification settings explain phones that stop apps. 749 app tests pass. The new Myanmar text waits for the owner's review (D-20). Build 7 has these changes (`apps/mobile/build/play/toheain-7.aab`, not in Git). Steps: `docs/operations/PUSH_SETUP.md`.

**Google Play (2026-12-27):** the owner's account is verified; the app `com.toheain.app` exists with declarations, data safety answers and the English store page filled in by the owner. Build 9 is in internal testing. The privacy notice with the added rows is online (K-200). The reviewer account works (owner, 2026-12-27; its password is only in Play Console). Closed test (Singapore, build 9) set up and sent for review by the owner 2026-12-27 (the owner's word); waiting for Google. Then: send `docs/store/TESTER_INVITATION.md` with the test link; at least 12 testers for 14 days in a row. The Play version is signed with Google's key, so it does not install over a test APK.

**Merged 2026-12-27:** pull request 40 (all of Phase 22 up to `3657024`) is in `main` as `963c7e6`, with a merge commit. The phase is **not finished**: build 10, the 14-day closed test and the iPhone part follow in a later pull request from the same branch `feature/phase-22-android-beta` (do not delete it: the test server most likely pulls from it).

**After the merge (2026-12-27), committed on the Phase 22 branch:** the app keeps language and appearance (K-59, build 10); shared daily limit on address lookups (K-156). The test server runs `6db476f` (2026-12-27): core, migrate, web and admin; the addresses answer from outside and `check-server.sh` reads the new table. Added after it: more search filters in the app and on the website (K-71; website part online since 2026-12-27, `644299d`) and the emulator test (K-185, `scripts/e2e/run.mjs`). While it was built, an early version replaced and removed the `com.toheain.app` test installation on the owner's emulator (sign-in and settings there are gone; build 9 was installed again on 2026-12-27); the runner now builds first and refuses any app ID but `com.toheain.app.e2e`.

**Merged 2026-12-27 by the owner:** pull request 42 (Phase 22 up to `644299d`) and 41 (Dependabot: local database image `postgis/postgis:17-3.7`). `main` = `964b184`. **Database image `17-3.7` everywhere (2026-12-27), committed; the owner's local database upgraded the same day (backup restored in a copy first, all 186 tables the same before and after, Keycloak healthy), the test server upgraded by the owner the same day (backup `shweeain-20261227T135632Z`, 3.7.0 shown, "All fine", ads, photos, pages and sign-in address answer from outside; the owner sent a message between two phones afterwards):** pin changed in both Compose files, `DatabaseFixture` and the load test script; `infrastructure/database/upgrades/postgis-17-3.7.sql`; steps in both READMEs. Tried on throwaway copies: upgrade in place (all distances between 207 stations, distances to the rooms, areas and nearest stations the same before and after), a 3.6 backup restored into 3.7, .NET 1,218 tests, backup drill with synthetic data. Load test not repeated. This branch still lacks the merge of pull request 41; the same line changes in both, so merge `main` into it before the next pull request.

**Website cards with photos to swipe (2026-12-28):** on the server since 2026-12-28 (`9ebe693`; only `web` was renewed), swiping checked on the live site. The ad page got the same strip the same day (owner: "not swiping at the detail page"; `PhotoStrip.tsx` for both; 65 unit and 100 browser tests passed), on the server since 2026-12-28 (`dde1d66`, GitHub checks passed), checked on the live site. **Fixed 2026-12-28 after the owner's report, on the server the same day (`b903bfa`, GitHub checks passed), checked on the live site:** the arrow at the last photo no longer vanishes (a further click opened the photo), and an icon enlarges photos in a window of fixed size (`Viewer` in `PhotoStrip.tsx`; 65 unit and 100 browser tests passed). Four new website texts (`photoEnlarge`, `photoPrevious`, `photoNext`, `photoClose`), read by screen readers only; the owner confirmed the Myanmar ones 2026-12-28. Covers are now the `medium` size (before: `thumb`), so a result page loads more per ad seen.

**Trial builds (2026-12-27), not in Google Play:** build 10 (from `a813027`) tried by the owner: "trial works". Then the text position was fixed (Roboto in the app, even leading) and the home page got a header picture (owner's wish, after a PropertyGuru screenshot; own drawing; owner 2026-12-28: "I like it"): build 11, `apps/mobile/build/phone-test/toheain-test-11.apk`, bundle `build/play/toheain-11.aab`. New store screenshots (8 per language, the home page first) are made for it (2026-12-28), not uploaded: together with the next Google Play build, not before Google has approved build 9.

**Sign-in pages (2026-12-28):** the login theme has the colours of the app, the town picture and the logo; style only, Keycloak's pages are unchanged. The style file is now `toheain.css`: browsers keep it for weeks, so give it a new name at the next change (`theme.properties`, `KeycloakTests`). Live since 2026-12-28 (`git pull`, `docker compose restart keycloak`; about a minute of 503 while it starts).

**Sign in with Google (2026-12-28)** (K-49, owner's yes to Google now, Apple with the iPhone part): settings `GOOGLE_CLIENT_ID/SECRET` and `infrastructure/server/google-sign-in.sh on|off`. **Found:** the flow "after broker sign-in" refused everybody who is not staff, because a flow with only conditional steps counts as failed; it now ends with "Allow access". A running realm does not read the file again, so the script repairs it there. An address with an account is connected only after a link in an e-mail; staff need their code; the portal hides the button (`footer.ftl`). **Switched on 2026-12-28** by the owner (own Google project `toheain-sign-in`, test users only until it is published at Google); from outside the button leads to Google's page. Next: the owner tries it with a new and an existing address on a phone, then publishes it at Google. Steps: `infrastructure/server/README.md`. No new app version needed. K-206 is the small risk that stays.

**"My ads" with its name (2026-12-29), not committed:** the owner could not find "My ads" on the vivo: it was only an icon at the top right of the Post tab. Now two rows on the Post tab (below the empty message, or above the drafts) and on the Account tab; no new texts. App tests: 837 passed, 16 skipped. **Build 19** (`build/phone-test/toheain-test-19.apk`, `build/play/toheain-19.aab`, `symbols-19`) starts on the emulator (signed out there); the owner confirmed on the vivo 2026-12-29: "My ads works"; not uploaded. Next number: 20.

**Connecting Google with an existing account (2026-12-29), on the server the same day (`573e4a9`, GitHub checks passed):** the owner reported that "Add to existing account" does not work and shows "Try another way". Rebuilt here with a stand-in for Google: the e-mail was sent and both ways (e-mail, password) work, but Keycloak's page shows "Try Another Way" as its only button. New `login-idp-link-confirm.ftl` and `login-idp-link-email.ftl` in the login theme with six texts per language (Myanmar ones confirmed by the owner 2026-12-29). Then the owner reported that "If you already confirmed linking…" does nothing: reproduced when the link was not opened, or opened in another browser without pressing "Click here to proceed" (each press sends one more e-mail). So the page now says "Not confirmed yet…" (seventh text, `linkNotYet`), and `info.ftl` shows its next step as a button. `KeycloakTests` 27 passed. The link in the e-mail is valid for 5 minutes. **Server update:** `git pull`, `docker compose restart keycloak`. The owner finished the connection on the vivo 2026-12-29: "Google works". **Published at Google 2026-12-29** (owner's screenshot: "In production", "External"; no verification needed for the data). **Branding verified the same day** (name and logo on Google's page; logo file `docs/store/google-sign-in-logo-120.png`; `toheain.com` confirmed in Search Console by a TXT record at Cloudflare that must stay). The first try ended with "unknown error", a later one worked without a change. Still open: a sign-in with an address that has no account yet.

**Notifications with details (2026-12-29), texts approved by the owner, on the server since 2026-12-29 (c5d8736, with the shared-link pictures; pages, preview pictures and GitHub checks looked at and right). Still to see: a real push with its picture on the vivo and the Redmi, and links shared in Facebook, Messenger, Viber.** `PushTemplates`, `PushDispatcher` (looks the ads up after claiming), `NotificationListingDirectory` in Core.Api (Listing, Search.Api for the station, picture address from `DataLink:WebBaseUrl`, already set on the server). No migration, no app change. Server: the shared-link pictures (`ed51949`) must be online; then web first (privacy notice), then core. Tried on the emulator only as local notifications with the same texts and picture; a real push with a picture through Google has not been sent. Owner to check the texts.

**Security tightening (2026-12-29), committed with the update message; portal sentence approved by the owner; core, search and admin on the server since 2026-12-29 (`3c1eb55`, all GitHub checks passed); `limit-account-admin.sh` ran there the same day ("Done", reported by the owner):** `limit-account-admin.sh` (Keycloak fine-grained admin permissions v2: one permission "view, manage" on all users for the service account, one refusing "manage-members" of the group `staff-accounts`; a third one refusing `reset-password` blocked everything, so it was left out), `StaffAccountProtectedException`, `remove-staff.sh`, limits `DetailsPerMinute`/`DetailsPerDay` and the sitemap cache. Server, in this order: core and search, admin, then `docker compose exec -T keycloak bash /opt/keycloak/data/import/limit-account-admin.sh`; the new core must run first, so that it understands the refusals. No migration. Take back: the same with `undo`. Not tried: the script on the server's own realm. The English text in the portal's suspend window has one more sentence.

**Website header and search like the app (2026-12-30), on the server since 2026-12-30 (`3d54e3d`):** app colours in `globals.css`, town and train as SVG tiles made from `home_banner.dart`, one search bar with the browser's own suggestions (`datalist`, works without JavaScript), `place` resolved on the server (`lib/place.ts`), filters behind a button. **Owner 2026-12-30: one server update after all optimizations** (header and search, chat actions, WhatsApp button, feedback form, own banner); no server steps before that. Next: feedback form, own banner.

**Apple Developer account ready (2026-12-30, the owner's word).** **Sign in with Apple is live on the test server since 2026-12-30 and works with a real account (K-49; server at `9814dab`):** add-on in `infrastructure/keycloak-providers`, `apple-sign-in.sh`, `KeycloakTests.Apple.cs` with `FakeApple.cs` (a proxy that answers as appleid.apple.com). Findings: the add-on ignores the audience of Apple's answers, so token exchange must stay off; Keycloak keeps compressed copies of theme files across restarts, so a changed style needs a new file name (`toheain-2.css`). Not tried yet: a hidden address and e-mail through Apple's relay. The MacBook for the iPhone build (2026-12-30): macOS 26.6.2, Apple chip, 48 GB, 752 GB free; Xcode 27.3 installed, simulator and Flutter in progress. A second Claude session on the MacBook builds the iPhone app on `feature/phase-22-ios` and writes only into `IOS_HANDOVER.md`; its changes to shared app code need the Android tests here after the merge. The iPhone part still needs the owner's MacBook: first the output of `sw_vers; uname -m; sysctl -n hw.memsize; df -h /; xcodebuild -version`.

**Launch plan and support replies (2027-01-01), approved by the owner the same day:** `docs/operations/LAUNCH_PLAN.md` (what must be done first, launch day, two weeks after, faults) and `docs/operations/SUPPORT_REPLIES.md` (13 replies, English and Myanmar; data requests stay in `DATA_REQUESTS.md`). Open from it: a second staff member, because nobody can decide an appeal against their own decision; answering from support@toheain.com (K-169); opening the website to search engines is a change in `docker-compose.yml`.

**Several stations on the website, quicker search, reporting rules, App Store draft (2027-01-01), built and tested, texts approved by the owner the same day, on the server since 2027-01-01 (`1db096b`, live pages and the 8 GitHub checks fine); app version 29 built (`build/phone-test/toheain-test-29.apk`, `build/play/toheain-29.aab`), starts on the emulator, not tried on the owner's phones yet; next number 30:** (1) each chosen place is a tag below the search bar and the next one is added (K-71); (2) search changes and measurements in `PHASE_22_LIVE_SERVER.md` (K-184); (3) scam, danger, harassment and offensive reports are urgent (24 hours), the rest 48 hours (D-15); new reason `danger` with migrations `ReportReasonDanger` in Admin and Messaging; (4) `docs/store/app-store/SUBMISSION.md`. **Server:** build `migrate core search indexer web admin`, run `migrate`, start them; no index rebuild. **Server before app:** an older server refuses the reason `danger`; the choice comes with app version 29. Still to do: tick the list in `SUBMISSION.md` with the owner.

**Couples, air-con use and floor in room ads (2027-01-01, owner's order), built, texts approved by the owner the same day, on the server since 2027-01-01 (`ddfa0f4`, index rebuilt); app version 28 built (`build/phone-test/toheain-test-28.apk`, `build/play/toheain-28.aab`), not tried on the owner's phones yet (K-207):** three optional questions in Post (floor on the step "The home", not for landed houses; the others on "Move-in and rules"), shown only when answered; filter "Couples welcome" under "People". Server: build `migrate core indexer search web admin`, run `migrate`, start them, `rebuild-search-index` once; then app version 28.

**Test instructions for iPhone (2027-01-01):** `docs/store/TESTER_IPHONE.md`, English and Myanmar, approved by the owner, who sends them.

**"For gender" filter moved (2027-01-01, owner's order):** directly below the room type in the app (open from the start) and on the website. Part of the next app version on both systems (Android 28; iPhone build 5 or later, after a merge on the MacBook) and of the next `web` build; no hurry for either.

**E-mail to staff about waiting work (2027-01-01, owner's order), built, texts approved, on the server since 2027-01-01 (`6ac9985`; first real e-mail arrived the same day, after a message in the feedback form) (K-219):** Core.Api looks at the five queues every 10 minutes (`StaffNoticeRun`) and writes to `ALERT_EMAIL`, or `SUPPORT_EMAIL`: reports at the next look, everything else at most once an hour and not from 22:00 to 08:00, one reminder after 24 hours; numbers and a link only. Table `admin.staff_notice` remembers what was told. Server: build `migrate` and `core`, run `migrate`, start `core`. No app or website change.

**Lawyer (2027-01-01):** the owner has sent the questions; the answers decide declarations version 2, rental rules, terms, privacy notice and operator name.

**Restore practice (K-196), planned for 2027-01-02:** the private copies are complete (settings copied fresh from the server on 2027-01-01, key ring file, backup key), the setup files were checked against the current server. No practice server rented yet. Next: the owner rents `toheain-practice` and sends its address and the start time; then steps 1 to 7 of "Restore onto a new server"; delete the server the same day.

**iPhone test with outside people (since 2027-01-01, the owner's word and the MacBook's log):** build 4 through a public TestFlight link, at most 10 people, on the live server, so their accounts, ads and messages are real data. Reviewed on the PC the same day: no app or server code differs from `2b62063`; the public pages, Apple's link file and the sign-in address answer. Open and now urgent: restore practice (K-196), someone looks at the staff portal every day. The guide changes of `feature/phase-22-ios` (`f48a693`) are merged. Sender registered at Apple; the owner tried the deletion request with a hidden Apple address on 2027-01-01: "all work". The second e-mail, after 14 days, and the end of the Apple sign-in are still to be seen.

**Questions for the lawyer (2026-12-31, owner's order):** one document with 15 numbered questions (declarations, HDB and URA rules, "For gender", terms, privacy, retention, deletion), the exact texts and the proposed fifth declaration with "TohEain". It is a private document in the owner's Claude account, not in this repository. Found while writing: the privacy notice says that Resend sends "confirmation and password emails", but deletion e-mails and data links go through it too; change it together with the lawyer's corrections. The compliance checklist said that the 6-month minimum is enforced; it is not, because the rules are still `pending` (K-29). Owner, 2026-12-31: "Nexa Connect" is only a name so far, not registered with ACRA; whether and when it must be is question 10.

**iPhone branch combined again (2026-12-31):** `feature/phase-22-ios` (`6df4d7f`) merged on the PC; one conflict, in the list of `IOS_HANDOVER.md`. New for Android: "Show rooms" steps aside while there is little room above the keyboard, dragging closes the keyboard, bottom buttons with two lines have space. **Found here:** on an Android phone held sideways title and tabs pushed the text field behind the keyboard, on every page; `PageScaffold` now leaves them out while typing there. App version 27 built with it (`build/phone-test/toheain-test-27.apk`, `build/play/toheain-27.aab`, `symbols-27`; also has the sentence about the deletion e-mail); not uploaded; the owner 2026-12-31: "version 27 works on both phones". Next number: 28. The integration tests are 458, not 463: the parts counted five Keycloak tests twice.

**E-mails about account deletion (2026-12-31, owner's order), built, texts approved, on the server since 2026-12-31 (sentence checked on both pages, GitHub checks of `a890260` and `2b62063` passed; no e-mail tried yet):** port `IAccountDeletionNotices` in Profile, sender `DeletionMailer` in Core.Api (background queue in memory, three tries). Suspended people get them without the sentences on opening the app or a new account. No migration, no new setting (uses `Email` and `DataLink:WebBaseUrl`); server: build `core` and `web`. The sentence in the app needs version 27.

**Filter for offensive content (2026-12-31, owner's order), built, words and texts approved the same day, on the server (`94b2b58`, pages checked; filter not tried with a real chat yet), version 26 built:** one word list for ads, room requests (held for a moderator) and chat (not sent, owner's choice). No migration; server: build `core` and `web`. App texts need version 26; older apps say only that sending failed. `feature/phase-22-ios` (`495ce2d`) is merged: new pages use `PageScaffold`. Sideways on the emulator nothing is covered by the camera; `wm user-rotation lock 1` turns it, `uiautomator` and `monkey` turn it back.

**Apple parts (2026-12-31, owner's order), built, texts and button approved the same day; on the server since 2026-12-31 with Keycloak and `apple-sign-in.sh on`; not tried with a real Apple account:** (1) Keycloak add-on `end-apple-sign-in` ends the Apple sign-in when an account is deleted; (2) button in Apple's colours (`toheain-3.css`), logo unchanged because the licence of Apple's file forbids using it (K-49); (3) website file for iPhone links; (4) `ios` version numbers and texts, off. Server: backup, build `core` and `web`, `up -d` for `core`, `web` and `keycloak` (new mount), then `bash apple-sign-in.sh on`. The app texts need version 26.

**iPhone branch combined (2026-12-31):** `feature/phase-22-ios` (`253c525`) merged into this branch on the PC. New for Android: whole tab names with large text, "Show rooms" stays above the keyboard, "Loading" and cards speak to screen readers. Privacy notice names Apple for iPhone notifications (texts approved by the owner 2026-12-31). Tried on the Android emulator with version 25: button above the keyboard at station and price, large text; Saved with large text only signed out (its tabs are covered by tests). The MacBook merges this branch before it goes on, and its next TestFlight build is number 3 or higher. Left for the PC: `SHWEEAIN_APPLE_APP_ID` on the server and listing pages only in the Apple file (K-84); `ios` entry in `app-versions` and its texts (K-210); Apple's logo and ending the Apple sign-in on account deletion (K-49).

**Cover photo in chat notifications (2026-12-31, owner's order), on the server since 2026-12-31 (`443bf47`, `web` and `core`; no migration; GitHub checks passed; photo address checked live), not yet seen on a phone:** a chat push shows the ad's cover photo alone (`/photos/{id}/medium.jpg`), or no picture when the ad has none or is not online; the other notifications keep the picture for shared links. The server also sends the picture the way an iPhone needs it; the iPhone app still needs its extension (MacBook).

**Message text in phone notifications (2026-12-31), owner's order, texts approved the same day, on the server since 2026-12-31 (`c0439ac`, GitHub checks passed), message text and switch work on the owner's phones:** title = ad title, text = beginning (150 characters) of the newest unread message, read when the push is sent and stored nowhere; never the sender. Switch "Show message text" (`messageText`, on by default). Privacy notice changed in both languages; Apple was added with the iPhone branch. Server first (`core` and `web`, migration `MessageTextInPushes`), then app version 24: built (`build/phone-test/toheain-test-24.apk`, `build/play/toheain-24.aab`), works (owner, 2026-12-31). Next number 25.

**"For gender" search filter and card label (2026-12-31), texts approved by the owner the same day, on the server since 2026-12-31 (`45b8607`, index rebuilt). App version 23 built (`build/phone-test/toheain-test-23.apk`, `build/play/toheain-23.aab`), the filter tried on the emulator against the live server, works on the owner's phones.:** filter `forGender` = `male` or `female`, matches that value or `both`, never `unknown` (`SqlSearchReadModel`, `SearchValues.SearcherGenders`); column `room_listing_index.for_gender`. App: own group in `filters_page.dart`, label in `listing_card.dart`; website: `MoreFilters.tsx`, `ListingCard.tsx`, URL `forGender`. Server order: migrate, indexer, search, then once `docker compose run --rm migrate rebuild-search-index --confirm shweeain@postgres`, then web; then app version 23 (an older server refuses the filter).

**"For gender" in Post (2026-12-31), texts and terms wording approved by the owner the same day**, on the server since 2026-12-31 (`6efe43d`, with pins and stars). App version 22 built the same day (`build/phone-test/toheain-test-22.apk`, `build/play/toheain-22.aab`), works (owner, 2026-12-31). History: (owner: "Male or Female or Both"; choosing Both clears the others and keeps "Looking for" out of the title; K-216, ADR-0031): `OfferGender` in `HouseRules.ForGender`, draft field `offer.forGender`, public `houseRules.forGender`, migration `OfferForGender`, in the listing events too, but **not in the search index: no filter yet**. Titles `templateTitleForMale/Female`, never for a whole home. `Profile:TermsVersion` is 2 and `banned6` in `terms.ts` allows the statement: `core` and `web` go to the server together. The server must be updated before app version 22 (an older server refuses the new field). The rules for AI texts and room requests are unchanged.

**Pinned chats and starred messages (built 2026-12-30, texts approved 2026-12-31)** (owner: "Start pin and star"; ADR-0017): only for the person who sets them, no live event, no terms needed. Server: `Conversation.Pin`, `Message.Star`, routes `/conversations/{id}/pin`, `…/messages/{id}/star`, `/starred`, migration `ChatPinsAndStars`, export section `chatStars`. App: `starred_page.dart`, `ThreadPage(at:)` loads back and scrolls to the message. An older app ignores the new fields; app version 22 needs the server first (`core`, `migrate`, with a backup before). Not built: seeing a pin made on another phone at once (it shows at the next refresh).

**Smaller card photos (2026-12-30), on the server (`a169816`, `web` only; live pages checked):** `lib/card-photo.ts` converts the API's `medium` JPEG to WebP and keeps up to 16 MB per website copy in memory; the API is still asked for every photo, so removed ads' photos go at once. The ad's own page is unchanged. English pages load no Myanmar font any more: `LanguageName.tsx` draws the one word (outlines in visual order, because fontkit does not reorder Myanmar). App version 21 was built from `a169816` on 2026-12-30 (emulator test passed, started against the live server); it works on both phones of the owner (2026-12-30). Not for Google Play before build 9 is approved.

**How long ago an ad was posted (2026-12-30), website on the server:** `withAge` in `core/format/age.dart` (app) and `lib/labels.ts` (website), counted from the last repost, or from posting; the app needs version 21.

**Ready-made chat questions and narrower website header (2026-12-30), emulator test passed, header on the server:** `_Starters` in `thread_page.dart` (own button instead of `FilterChip`, which cut off wrapped Myanmar text at double size); `.site-header, .hero, .search-top` at most 64rem wide in `globals.css`. Questions come with app version 21; the header is live.

**Build 20 (2026-12-30, from `3d54e3d`):** `build/phone-test/toheain-test-20.apk`, `build/play/toheain-20.aab`, `symbols-20`; installs over build 19, starts on the emulator and shows live rooms and an ad (signed out; the chat actions were not tried in this build against the live server). The owner 2026-12-30: works on both phones. Not uploaded (build 9 is still with Google). Next number: 21.

**Server update 2026-12-30 (`3d54e3d`):** migrations `MessageActions`, `MessageEditing`, `Feedback` applied; pages, privacy notice and feedback address answer from outside; the owner sent a real feedback message on 2026-12-30 and reports that the form passed. All GitHub checks passed except "Build and test (.NET)": one of 436 integration tests, `Staff_find_published_listings_by_title_id_link_or_advertiser`, failed. Fault of the test, not of the product: it looked for its ad on the first page of 50, the test clock stands still so the order is chance, and there are now more than 50 matching ads. It now reads all pages (reproduced with a page of 10, then fixed).

**Own banner (2026-12-30), on the server since 2026-12-30 (`3d54e3d`):** `PostBanner.tsx` on the home page and after the rooms of the search page (never between them); own drawing; leads to `/help#post`. At launch change the button to the Google Play page. Paid banners stay in Phase 25. Texts approved by the owner the same day. With it the owner's list of 2026-12-30 is built; then the one server update.

**Feedback form (2026-12-30), on the server since 2026-12-30 (`3d54e3d`):** owner's "Build it". Website `/{lang}/feedback` (`FeedbackForm.tsx`, route `app/feedback/send`, texts `i18n/feedback.ts`; works without JavaScript), API `POST /feedback/v1` (`FeedbackEndpoints.cs`, `FeedbackService.cs`), portal page "Feedback", migration `Feedback` (Admin), erased after 180 days by the retention run. New texts and the new lines in the privacy notice, in both languages, approved by the owner 2026-12-30. After the server update: send one real message with a screenshot. Server: backup, `migrate`, then core and **gateway** (new route), web, admin; web's privacy text first. Next in the owner's order: own banner.

**WhatsApp button (2026-12-30), on the server since 2026-12-30 (`3d54e3d`):** owner's "Build it" for confirming numbers by a message to us (ADR-0033; no code provider needed). Server, app and website part are built and tested with a simulated Meta; off (`WhatsApp:Enabled`), no migration. New texts in both languages, three WhatsApp answers and the privacy sentence approved by the owner 2026-12-30. Then the owner follows `docs/operations/WHATSAPP_SETUP.md` (Meta account, separate number, secrets only on the server) after the server update; the app part comes with version 20. Try the real number as in step 6 there (K-214). When it is on, bring back the filter "confirmed contact" (K-79).

**Chat actions (2026-12-30), on the server since 2026-12-30 (`3d54e3d`):** long press → reaction (six fixed emoji), reply with quote, copy, delete for me. Migration `MessageActions` (messaging): new columns, and `shweeain_core` may update only those; the text stays unchangeable. App files: `message_actions.dart`, `thread_page.dart`. The server goes first; the buttons come with app version 20. **Edit and delete for everyone** (same day; all new texts in both languages approved by the owner 2026-12-30): `PUT`/`DELETE …/messages/{id}`, migration `MessageEditing` (`message_edit`, evidence of every version), hub event `changed`; privacy text changed (`PRIVACY_VALID_FROM`: set to the day it goes online), web first, then core. Later: pin, star. Emulator test: `hold` lets device touches through during a long press, because the Android test tool drops the "cancel" a new page sends and the next long press then does nothing (real touches are fine, checked with `adb`).

**End of ads (2026-12-30), texts approved by the owner the same day, on the server since 2026-12-30 (`477fd39`, GitHub checks passed, live pages looked at; two website copies too)** (K-213, ADR-0014): owner's rules: 30 days or 7 after the move-in date, at most 90; asked every 14 days and on the move-in date; no answer in 7 days pauses the ad; "Available now" after the move-in date; website page for ended ads with other rooms in the town. Server: backup, `migrate` (Listing `AvailabilityCheck`), core, then web. App part with build 20. Next in the owner's order: website header and search like the app, basic chat actions, WhatsApp button (needs a code provider), feedback form, own banner.

**HDB room ads pass when the owner lives elsewhere; room titles without the flat type; lower header on the home page (`HomeBanner`) (2026-12-30), server part on the server since 2026-12-30** (K-212): `ListingCompliance` asks only for an answer; new app texts `ownerStayingHdbHint` and `problemOwnerStayingRequired` approved by the owner the same day; core on the server runs `84a8866`; the texts and the title come with build 20. "Looking for a male / female room mate" is not built: there is no such choice and the terms forbid it until the lawyer answers (C-12).

**Speed test of the real server, first part (2026-12-29)** (K-184): measured from outside, see `docs/testing/PERFORMANCE_REPORTS/PHASE_22_LIVE_SERVER.md`. The load test `infrastructure/server/load-test.sh` is ready and tried on the development computer (quick up to 400 visitors at once on 2 processors); the first run on the server (2026-12-30) was too slow at 50 visitors with idle processors and is not conclusive; the second with 5,000 ads was quick up to 200 visitors at once, the website is the limit (one processor); then built: two copies of the website (`WEB_COPIES`, `Caddyfile`) and lists made once (`lib/choices.ts`), 88 unit, 125 browser and 48 alert tests passed, not on the server yet; there: build and start `web`, then `docker compose restart caddy`, then the load test again; then maybe smaller photos on the search page. Chat on ads and requests: core on the server runs `d3ad2e0` and is healthy.

**Help, safety and contact page (2026-12-29), texts approved by the owner the same day, on the server and checked live** (fourth item of the launch list): `/{lang}/help` (`apps/web/src/i18n/help.ts`, `app/[lang]/help/page.tsx`), linked in the footer, the sitemap and, from build 20, the Account tab (`ShareLinks.help`). Like the privacy notice it exists only with an operator name and a contact address. Advice on scams checked against the police, CEA and ScamShield pages it links to; HDB's own site refuses automated checks, so the 6 months link to CEA's page. Names of app buttons are quoted in it: change them together with the app. Server: only `web`.

**Chat on every room ad (2026-12-29), texts approved by the owner the same day, on the server since 2026-12-29** (K-211): `Listing.SetContactChannels` always adds `InAppChat`; no contact is required any more when posting or editing; Listing migration `ChatAlwaysOffered` (existing ads; no events, the search uses only the other contacts). App (build 20): the contact step shows the chat as always on, texts `contactChannelsHint`, `contactChatAlways`. Older app versions keep working: a choice without the chat gets it from the server. Server: backup, `migrate`, then core. 

**Chat on every room request too (2026-12-29), text approved by the owner the same day, on the server since 2026-12-29** (K-211): `WantedAd.WithChat`, Wanted migration `WantedChatAlwaysOffered`, `ContactChannelsPicker` shared by both forms, text `wantedContactNote`. Server: with or after the update above, `migrate`, then core. Open: take the other contacts out of the request form, because a request never shows them.

**Honest contact badge (2026-12-29), texts approved by the owner the same day, on the server since 2026-12-29 (`0c97b2c`, all GitHub checks passed, filter gone from the live website)** (third item of the launch list, K-79): `ContactMethod.VisibleToTenants`, `AdvertiserService.VisibleContacts`, `verifiedChannels` in `profile.advertiser_changed`, `contactChannels` in the listing snapshot, Search migration `ContactChannels` (also takes the badge from every indexed ad). New texts `badgeContactVerifiedNote`, `contactChecksUnavailable`; changed `badgeContactVerified`, `contactVerifiedHint`, `contactUnverifiedHint`, `contactShowOnListingsHint`, `contactChannelsHint`. Server: backup, `migrate`, then core, search and indexer, then `docker compose run --rm migrate publish-profile-blocks`, then admin and web. App part with build 20. With a code provider (D-09): show the filter again (`filters_page.dart`, `MoreFilters.tsx`). Open question for the owner: K-211. Next: help and safety page.

**Update message in the app (2026-12-29), server part online (`3c1eb55`, answers 0 and 0 = silent), app part needs build 20** (first item of the launch list given to the owner that day; the security tightening above is the second; next: the "Contact verified" badge K-79, help and safety page, rental rules after the lawyer, speed test on the server): `app_update.dart`, `features/update/update_views.dart`, `AppVersionEndpoints.cs`, `infrastructure/server/app-version.sh`. Server: only `core` (no migration, no gateway change); the numbers stay 0 until build 20 or later is in Google Play for everybody (README "App versions").

**Pictures for shared links (2026-12-29):** `apps/web/src/lib/preview.ts` (drawn with `sharp`, Myanmar text through Pango with our own font file, tried in the Linux image), `/previews`, `social()` in `seo.ts`; Search.Api `GET /search/v1/listings/{id}`. Server: search first, then web; no migration. Checked with invented data only: how Facebook, Messenger, Viber and Telegram show it has to be looked at after the update.

**Posted date, ad number, views on the ad page (2026-12-29):** app, website, "My ads", staff portal. Migration `ListingNumber` (Core). All tests passed (.NET, app 410 + 432, website 82 + 117, portal 120 + 104, emulator test). The owner approved the three Myanmar texts. Next: step 2 of K-207.

**No title from "Write it for me" (2026-12-29), on phones with version 20:** reported by the owner. Reproduced for an ad whose "What are you renting out?" is open; that logic is as old as Phase 13, so it is not confirmed that this was the owner's case. Fixed in `description_template.dart` and `wizard_page.dart`, two tests; app tests passed (410 and 431).

**MRT names as search words (2026-12-29):** a word also fits when an open station with that name is within 1 km of the room (`Location:DefaultStationDistanceMeters`). Typing mistakes are now compared with whole words (`<<%`): with the 187 real stations, "common" would have found Commonwealth and "single" Singapore River. About 0.1 s on 100,480 invented ads. New hint in both languages, approved by the owner. Pushed as `e9430b5` (all GitHub checks passed) and on the test server; checked there: "kovan" finds a room whose title does not name it, "serangon" finds the five Serangoon rooms, "boon keng xylophone" none. The station and town names have no Myanmar form in `singapore-v1.json`, so these names are found in English letters only. `scripts/e2e/run.mjs` waits until Android is ready and asks for `E2E_DEVICE` when several emulators run. All tests passed (.NET 1,252, app 431 + 408, website 82 + 117) and the emulator test, that one with the old hint.

**Search words (2026-12-29), pushed (`5bbeb6f`):** field "Search words" in the filters of app and website (`q` in the address), shown above the rooms and removed with one tap, kept in saved and recent searches (K-71). The server looked in titles only, found "women" for "men" in Myanmar and every "room" for "master room"; now every word must fit, in the title or the town name (`KeywordWords`, `SqlSearchReadModel.Word`, SEARCH_FILTER_SPECIFICATION §3.9). Measured on 100,480 invented ads: 2 to 77 ms for usual words, about 255 ms for a word in every ad. Myanmar texts confirmed by the owner 2026-12-29. **Server update:** no migration; build and start `search` and `indexer`, then `web`. Phones: build 20. Tests: .NET 1,252, app 431 + 408 (16 skipped), website 82 + 117, emulator test with search words passed (1 min 25 s on a freshly started emulator). Before that one run hung and one timed out after 8 minutes, because the emulator had been running for three days; the runner called the timeout "passed" and now asks for the test's last step.

**Unconfirmed registrations (2026-12-28)** (K-206): Core.Api looks once an hour (first an hour after its start) for Keycloak accounts older than `Profile:UnconfirmedAccountDays` (7; 0 = off) whose address was never confirmed, and deletes them. Kept: staff, suspended and technical accounts, and everybody with a profile here, because such an account has been used. Each account is read again right before the deletion. Log event 1110. The privacy notice names the 7 days: change both together. Server order: website, then core. No migration, no new app version.

**Restore onto a new server, prepared (2026-12-28)** (K-196): `infrastructure/server/restore.sh` (`prepare practice|real`, `run <set>`), `docker-compose.practice.yml` (internal network), guide in `infrastructure/server/README.md`, `unit-numbers-verify`. Tried here with invented data (drill table in DISASTER_RECOVERY); trial removed. Next: the owner rents a server for some hours and follows the guide with the real backup.

**Ready for testers (2026-12-28):** the emulator test covers the postal code search and passed; the 8 store pictures per language are new and wait, like the newest build, for Google's answer on build 9; `docs/store/TESTER_CHECKLIST.md` says what testers try (the owner read the Myanmar text and changed point 8). **Build 18** (`build/phone-test/toheain-test-18.apk`, `build/play/toheain-18.aab`): the Myanmar app says "Light theme" and "Dark theme" (owner's wish 2026-12-28); tried on the emulator, not on a phone, not uploaded.

**Limit in front of the website (2026-12-28, K-85), on the server and checked live 2026-12-28:** `src/proxy.ts` asks `src/lib/limit.ts` first: 120 pages and, apart from that, 600 photos and background requests a minute for each visitor (IPv4 address or IPv6 /64), then 429 with a short page in the visitor's language. Settings on the server `WEB_PAGES_PER_MINUTE`, `WEB_BACKGROUND_PER_MINUTE` (empty: these numbers; 0: off). Next.js hides its own prefetch headers from the proxy, so `Sec-Fetch-Dest: empty` tells background requests. Links in long lists (stations, results) no longer load pages ahead (results page: 31 background requests before, 8 now). Counted in the memory of the one web process: a second one would count apart. **Server update:** web only, no migration, no new setting needed. The owner confirmed the Myanmar texts 2026-12-28.

**Limits per website visitor (2026-12-28, K-85), on the server since 2026-12-28:** the website passes the visitor's address (last entry of `X-Forwarded-For`, added by Caddy) on to the gateway, which already believes the server's own network. **Server update:** web only, with the new `docker-compose.yml` from `git pull`; no migration, nothing to set in the server's settings file. Side effect: views from the website now count per visitor (`Listing:ViewsPerClientPerMinute`).

**Exact homes hidden (2026-12-28, K-33), on the server since 2026-12-28:** Core.Api leaves out street and building for landed, shophouse and other, and gives `address.town`. Works for ads already online and for older app builds (they show no address then). **Server update:** core, then web; no migration of its own.

**Search near a postal code (2026-12-28), on the server since 2026-12-28:** app: tab "Postal code" on the page for choosing a place; website: field and distance in the form (`postal`, `within`). Both get a rounded point from Core.Api and search with `location.point`. Order used for the server update: `migrate` first (`AddressLookupsBySearchers`), then core, search and indexer, then web. App part from build 17 on: built 2026-12-28 (`build/phone-test/toheain-test-17.apk`, `build/play/toheain-17.aab`), tried on the emulator against the live server (near 556083: 3 of 5 rooms, distances shown); not yet on a phone, not uploaded to Google Play (build 9 is in review). Next build number: 20. The full test run found that "Saved rooms" would have failed (`SqlSearchReadModel`: both queries must select the distance column); fixed.

**No photo available (2026-12-28):** ads without photos show a grey box with a crossed-out camera and the text, on the cards and on the ad's page, in the app and on the website. Live on the website since 2026-12-28 (checked in both languages). **Build 16** (`build/phone-test/toheain-test-16.apk`, `build/play/toheain-16.aab`, `symbols-16`) starts on the emulator and replaces 15. Next number: 17.

**Remove one photo (2026-12-28)** (K-205): portal, page of an ad that is live or waiting for review, "Remove photo" under each photo, then a page with reason and note. `POST /admin/v1/listings/{id}/photos/{photoId}/remove`, audit action `listing.photo_removed` (names the photo), notice `photo_removed` with its own push text, history `edited` with the change `photo_removed`. The ad stays online, also without photos. No migration. Order: core, then admin, then app build 15 (its words for the notice, confirmed by the owner; it replaces 14). **Build 15** (`build/phone-test/toheain-test-15.apk`, `build/play/toheain-15.aab`, `symbols-15`) starts on the emulator. Server updated by the owner on 2026-12-28; the owner removed the photos of the four unsuitable ads with the button (gone from the ads and the search). Not checked yet: the notice on a phone with build 16.

**Blocked people (2026-12-28)** (K-134): Account tab, "Blocked people" (`/account/blocked`). There are no names in TohEain, so `GET /profile/v1/me/blocks` now sends the caller's own conversation with each person (`ListConversationsWithAsync`); the page shows its title, how they met and the date, with "Unblock" (asks first) and "See messages". With the older server every entry reads "Blocked person", and unblocking works. No migration. On the server since 2026-12-28 (`387a2a6`). **Build 14** (`build/phone-test/toheain-test-14.apk`, `build/play/toheain-14.aab`, `symbols-14`). Starts on the emulator (signed out there). Myanmar texts confirmed by the owner 2026-12-28.

**Room links open in the app (2026-12-28, Android), `7390888`, fingerprints on the server the same day:** `LinkActivity` takes `https://<website>/{en|my}/listings/…` and hands it to the app's one window (never a second copy of the app: two would renew the same sign-in); `link_source.dart`, `link_opener.dart`; only what `AppLinks.listingId` accepts opens a room. The host comes from the build (`-WebUrl`). Android opens links in the app because the server serves `/.well-known/assetlinks.json`: `ANDROID_CERT_SHA256` in its `.env` holds four fingerprints (Google Play's two present app signing keys, its previous one of 2026-12-26, and the upload key, `B0:A1:CB:…:7D:30`); Google's checker reads them, and the emulator verified the website by itself. App tests 814 passed + 16 skipped, website 65. **Build 13** (`build/phone-test/toheain-test-13.apk`, `build/play/toheain-13.aab`, `symbols-13`) tried on the emulator with the link approval set by hand: cold start, running app, over the open sign-in page (it closes; signing in again works), back to the home page, no repeat from the app icon, other pages stay in the browser. The owner tried build 13 on a phone 2026-12-28: "links work". Not reported: links tapped in Facebook (their built-in browsers may keep a link to themselves).

**Large photos in the app (2026-12-28):** an icon on the room page's photos opens `PhotoViewer` (`photo_viewer.dart`): whole photo on black, swipe, zoom with two fingers or a double tap (up to 4 times), × or the back button returns to the same photo. A quick swipe is never taken for a zoom (`_ZoomGestureRecognizer`; found on the emulator, now a test); the medium photo stands in until the large one is there. App tests: 810 passed, 16 skipped. **Build 12** (`build/phone-test/toheain-test-12.apk`, `build/play/toheain-12.aab`, `symbols-12`): icon, swiping, double tap and back button tried on the emulator with a live ad; then tried by the owner on a phone (2026-12-28: "photos work"). It takes the place of build 11 for Google Play, after Google has approved build 9. Store picture 3 (room page) redrawn in both languages with the icon. One new Myanmar text (`photoEnlarge`, the same as on the website, confirmed there).

**Photo swiping on the cards (2026-12-27), `9a03243`, on the server since the same day (search, indexer, migrate; index rebuilt):** Search returns `photoIds` from the new column `room_listing_index.photo_ids` (the ad's page was not used for this: opening it counts as a view). Server order: migrate, search indexer, search API, then once `docker compose run --rm migrate rebuild-search-index --confirm shweeain@postgres`, otherwise older ads show only their cover. The app works with an older server (cover and count).

**App look (2026-12-27), committed on the Phase 22 branch:** owner wants a better UI, with PropertyGuru as inspiration (ideas only, no copied look, pictures or texts). Order: 1 room cards and results (built), 2 home and one search page (built: `/search` is the home page, `/search/results` the results, `/place` the page for choosing a place; recent searches in the phone's secure storage, never sent, cleared by `AppShell` at sign-out; tests start on the results unless `pumpApp(start:)` says otherwise), 3 filters in groups and MRT list by line (built, from the existing `/transit/directory`), 4 room page and empty pages (built). All four steps wait for build 10 and a try on a real phone. Pictures to the owner after each step. Goes out with build 10, after Google approved build 9.

**Data link for suspended members (2026-12-27), committed as `5482959`** (K-203, ADR-0032): `DataLinkService`, `Export/DataLinkEndpoints.cs`, `Mail/Mail.cs` (SMTP settings `Email__*` from the values already in the server's `.env`), portal `/users` and account page, website `/{lang}/my-data`. Migration `DataLinks`: run `migrate` first. Order: migrate, core, web, admin. Then try it with a suspended test account: the first real e-mail Core.Api sends. Staff steps: `docs/compliance/DATA_REQUESTS.md`. Myanmar texts approved by the owner 2026-12-27 (replies 1 to 3 in that file not confirmed yet).

**Report hidden ads (2026-12-27), committed and on the server** (K-162): `AdminSubjects.HasContactedAsync` (chat started or contact opened), `ReportHiddenAdButton`, chat menu "Report this ad". Order: server (core) first, then app build 10, uploaded only after Google approved build 9. With an older server the app shows the new refusal text.

**Find ads (2026-12-27), `c4a4af9`, on the server, confirmed by the owner** (K-202): portal page `/ads` with kind, state and search (`AdSearchQuery.cs`, `LikePattern.cs`); server update: build and start core, then admin.

**Build 9 (2026-12-27), on the server and in internal testing; confirmed by the owner on both devices** (K-201): an existing chat opens from the ad (`GET /messaging/v1/conversations/about`, `startedConversationProvider`); the account tab shows the signed-in address (from the ID token) and the installed version (`shweeain/app_info` in MainActivity.kt). Order: server first (core), then `apps/mobile/build/play/toheain-9.aab`; the other order also works. Next build number: 10.

**Terms of use (2026-12-27), wording approved by the owner, online since the same day (`7002343`)** (ADR-0031, K-200): `apps/web/src/i18n/terms.ts` and `/{lang}/terms`; links in the website footer, the sign-in pages and the app's account tab; `Profile:TermsVersion` = 1 and `.RequireTerms()` in Core.Api; `terms_page.dart` and `terms_gate.dart` in the app; migration `ProfileTerms`. Owner's text to read: `docs/store/TERMS_OF_USE_DRAFT.md`. **Build 8 is ready** (`apps/mobile/build/play/toheain-8.aab`, not in Git, signature and addresses checked). The server was updated before the Redmi had build 8: build 7 only shows a general error when the server asks for the terms, so messages are not sent until the device has build 8. Then the owner tries accept and "Not now".

**Server chosen** (owner, 2026-12-26): DigitalOcean 4 GB, Singapore, created and set up by the owner with `prepare-server.sh`. **TohEain runs there since 2026-12-26** (commit 5ed0918): website, API, sign-in and staff portal answer over https, 187 stations and 60 towns are loaded, a staff invitation arrived through Resend, no other port is open. On a tablet the owner registered, posted, searched and messaged between two accounts. The first encrypted backup was made. The second copy on the owner's computer works; the first nightly backup is due 2026-12-27. The owner restored the backup with the real key on their own computer (drill passed). Not yet: a restore onto a new server, the app on a phone.sh`, four DNS records point to it; TohEain is not installed yet (OVHcloud had none left in Singapore). Their own computer keeps the second backup copy. `fetch-backups.sh` and `send-backups.sh` were tried with a stand-in for SSH, not over a real connection. The server clones the repository, so this branch must be pushed before the set-up.

**New name TohEain** (ADR-0030). Tests after it: app 729 (five reference pictures renewed), website 57 unit and 73 browser, portal 117 unit and 93 browser, Keycloak 19. The local Keycloak still has the old redirect, so sign-in from the renamed app fails there until the owner adds the new one.

**Domain and e-mail ready** (owner, 2026-12-26): toheain.com at Cloudflare; support@ forwarded; Resend verified for toheain.com (Tokyo; records `resend._domainkey`, `send`, `rsend`, `_dmarc`, checked in the public DNS). No e-mail sent through it yet.

**Alerts:** `infrastructure/server/check-server.sh` (cron, 5 minutes, e-mail through the SMTP account of `.env`), test `check-server-test.sh`, also in the workflow restore-drill. On since 2026-12-26, test e-mail arrived. Not confirmed yet: DigitalOcean's Uptime check.

**Release build 5** (2026-12-26): first one signed with the owner's upload key; bundle and symbols in `apps/mobile/build/play` (not in Git, `flutter clean` deletes them). Next build number: 6. Test apps 1 to 4 had a throwaway key: uninstall them before installing 5, and uninstall 5 before installing from Google Play.

**Not done:** a restore onto a new server (K-196); iPhone (D-18).

**Store screenshots:** `bash scripts/store/screenshots.sh` (about 40 seconds) draws the rooms, opens the real screens in the test setup (`apps/mobile/test/store`, skipped in ordinary runs) and writes 16 pictures to `docs/store/google-play/screenshots`. No emulator or server needed. The app has no map screen.

**Owner:** Google account, server, upload key, privacy text, Myanmar store text, 12 or more testers.
- **Privacy notice:** `/{lang}/privacy` on the website, linked from footer, sign-in pages (theme `websiteUrl`) and the app (`web_page.dart`, `MainActivity.kt`; iOS has no code for it yet and shows the address). **Online since 2026-12-26**, checked from outside: both pages, the website footer and both registration pages. Operator name corrected and checked. Open: the owner confirms that the name shown is a registered business (else the owner's own name). The link in the app opened the page on the owner's device (build 5).

## Session 2026-12-26 (47) — Statistics page: trial and "not counted yet" (Claude Code, Windows)

**Trial.** Signed in by the owner; A-48 works as designed, details in IMPLEMENTATION_STATUS. Pull request 39 (draft list) is merged.

**Built after it.** Branch `docs/statistics-trial`, not committed: days before counting began (25 December) read "not counted yet" and no longer "fewer than 10". Search.Api returns `countedFrom`, Core.Api passes it on, the portal shows it (K-190).

**Tests:** Search 150 and 2, `AdminApiTests` 76, portal unit 117; portal browser tests 92 of 93 in the full run, the last one had a mistake of its own and passed after correction. App, website and the other .NET tests not rerun. Seen in the portal against the real local services on 2026-12-26 (last 30 days and November).

## Session 2026-12-26 (46) — Draft list and last typed text (Claude Code, Windows)

**Built and approved by owner 2026-12-26.** Branch `feature/fresh-draft-list`, from `main` after pull request 38 (Phase 18, merged). App only (K-194). A draft with unsaved changes stays in memory until it is saved, also after the wizard closes; each save refreshes the draft list.

**Tests:** app 726 passed (4 new in `draft_list_test`), analysis clean. Seen on the Android emulator against the local services: a title typed right before tapping the Post tab was in the list at once. Server, portal and website unchanged, not rerun.

## Session 2026-12-25 (45) — Phase 18: AI Advertisement Assistant (Claude Code, Windows)

**Built and approved by owner 2026-12-25.** Branch `feature/phase-18-ai-assistant`, from `main` after pull request 37. Design: ADR-0027; checklist: IMPLEMENTATION_STATUS; limits: K-193. From now on there is one commit and pull request per phase (owner, 2026-12-25).

**Before deploying:** a database administrator runs `infrastructure/database/init/03-ai-schema.sh` once on an existing database, then `Core.Tools migrate` (`AiRequests`, `AiSettings`), then Core.Api and gateway, then portal and app. The portal's settings page needs the new Core.Api. The local database is upgraded.

**To switch AI on (owner):** update the privacy notice (C-06, C-08); create a key in a separate Claude Console workspace with its own US$5 monthly limit; store it as `Ai:ApiKey` (user-secrets of Core.Api locally, the secret store elsewhere) and restart Core.Api. `infrastructure/docker/README.md` has the steps. Then try real texts in both languages.

**Local services:** Core.Api was started with `Ai__Provider=Sample`, which returns marked sample texts without any call.

**Found on the way, not changed:** K-194.

## Session 2026-12-25 (44) — Up-to-date bell and own pages in the app (Claude Code, Windows)

**Built and approved by owner 2026-12-25.** Branch `feature/app-fresh-data`, from `main` after pull request 36. App only (K-192). `ReloadWhenShown` (`lib/core/widgets`) reloads the data of a page when it opens on older data, is shown again, or the app comes back; used by the bell, the owner's room requests and the owner's ads (lists and single pages). An automatic reload that fails for lack of connection or a busy server keeps the page; pulling down to refresh says when it failed. The bell also asks every 60 seconds while visible (build setting `SHWEEAIN_INBOX_POLL_SECONDS`), because the server does not tell an open app about new inbox items.

**Tests:** app 710 passed (9 new in `reload_when_shown_test`), analysis clean. Seen on the Android emulator against the local services: the number went up by itself, and a request removed in the portal showed as removed in the tab where it was still open. Server, portal and website unchanged, not rerun.

## Session 2026-12-25 (43) — Portal trials (Claude Code, Windows)

**Documents only.** Branch `docs/portal-trials` (pull request 35, merged) and `docs/appeals-trial`. At the owner's request, signed in by the owner, with synthetic requests from the Android emulator against the local services: settings page (A-47) and bulk rejection (A-50) work as designed; appeals (A-49) work, accepted and declined by a different moderator each time; found on the way: K-192.

**Open:** an appeal by e-mail after a suspension (part of A-49). Statistics (A-48) from 2026-12-26.

**Left in the local database:** three rejected requests, one deleted, one removed twice with an accepted and a declined appeal, a second staff account (admin, moderator), and their audit entries. The ad rules have their original values, now as a saved version instead of the configuration: later changes to those settings in the configuration have no effect here.

## Session 2026-12-25 (42) — Nearest MRT for rooms found by area (Claude Code, Windows)

**Built and approved by owner 2026-12-25.** Branch `feature/nearest-station-for-areas`, from `main` after pull request 33. In a search with stations and areas, a room found only by its area now shows its nearest open station within 2 km (before: none). The rooms found and their order do not change; rooms near a chosen station still show that station. Only Search.Api changes (`SqlSearchReadModel.WithStationsAsync`): one extra lookup for the page, and only when such rooms are on it. Its speed was not measured. No migration, no app or website release needed.

**Tests:** .NET 1,125 passed (342 integration), coverage ≥ 80 % per required project; `SearchLocationTests` covers it for three sort orders. Seen on the Android emulator against the local services.

## Session 2026-12-25 (41) — PostGIS 17-3.6 and Mailpit 1.35.1 (Claude Code, Windows)

**Tested and approved by owner 2026-12-25.** Branch `feature/database-image-update`, from `main` after pull request 30 (areas, merged). It replaces Dependabot's pull requests 16 and 17, which change only Compose.

**Found:** the image moves from Debian 11 to 13, so text sorts differently and existing indexes must be rebuilt; PostGIS functions stay at 3.5 until the extension is updated. `infrastructure/database/upgrades/postgis-17-3.6.sql` does both.

**Tested** on an exact copy of the local databases: same row counts (82 and 101 tables), 865 indexes checked with `amcheck`, same answers from the location queries. On the new images: .NET 1,125 passed, coverage ≥ 80 %, backup drill with synthetic data passed, and a backup of the local 17.5 stack restored onto 17.11 with Keycloak started on it (`drill.sh`, which now also ignores empty lines: the newer `pg_dump` adds some).

**Merged** with pull request 31. **Local stack upgraded 2026-12-25** with the steps in the docker README: a backup of both databases restored in a test container first; afterwards the same row counts, 865 indexes checked, the same answers from the location queries, and Core.Api, Search.Api, the indexer, Keycloak and Mailpit healthy. Any other stack from before pull request 31 needs the same steps before `docker compose up -d`.

## Session 2026-12-25 (40) — Areas in Room Wanted ads and the app's search (Claude Code, Windows)

**Built.** Branch `feature/wanted-areas`, from `main` after pull request 29. The owner asked to open the pull request and merge it once all checks pass. Checklist: IMPLEMENTATION_STATUS; decision: ADR-0015 (consequences).

**Before deploying:** run `Core.Tools migrate` (`WantedAreas`) before the new Core.Api starts, and update Core.Api and Search.Api before the app. The area list comes from Search's copy of the location data (`publish-location`).

**Tried 2026-12-25 (A-52):** on the Android emulator against the local services, by Claude Code at the owner's request; works as designed. The synthetic request from A-51 now has the areas 2 and 4 in the local database.

**Owner:** review the new Myanmar texts (D-20). Real area names wait for the location data licence (D-08).

## Session 2026-12-25 (39) — Amenities in Room Wanted ads (Claude Code, Windows)

**Built and approved by owner 2026-12-25.** Branch `feature/wanted-amenities`, from `main` after pull request 27. Decision: ADR-0015 (consequences); checklist: IMPLEMENTATION_STATUS.

**Before deploying:** run `Core.Tools migrate` (`WantedPreferredAmenities`) before the new Core.Api starts, and update Core.Api before the app and the portal: the old API refuses the new field.

**Tried 2026-12-25 (A-51):** one synthetic request posted on the Android emulator against the local services, by Claude Code at the owner's request; saved, shown and searched as designed. It is still live in the local database.

**Owner:** review the two new Myanmar texts (D-20). The link "Looking for a room? Post a request" is shown only to accounts without an advertiser profile; others use the person icon on the Post page.

## Session 2026-12-25 (38) — Phase 20 follow-up: bulk actions (Claude Code, Windows)

**Approved by owner 2026-12-25.** Tried 2026-12-25 (A-50, session 43). Branch `feature/bulk-actions`, from `main` after pull request 26. Design: ADR-0026; checklist: IMPLEMENTATION_STATUS. No migration.

**Before deploying:** update Core.Api before the portal, because the portal reads `bulkLimit` from the queues.

## Session 2026-12-25 (37) — Phase 20 follow-up: appeals (Claude Code, Windows)

**Approved by owner 2026-12-25.** Tried with removed ads (A-49, session 43); by e-mail still open. Branch `feature/appeals`, from `main` after pull request 25. Design: ADR-0025; checklist: IMPLEMENTATION_STATUS; limits of this part: K-191.

**Before deploying:** run `Core.Tools migrate` (`AdminAppeals`, `WantedRemovedAt`, `ListingRestored`) before the new Core.Api starts. Update the server and gateway before the app. Set `SUPPORT_EMAIL` and recreate the Keycloak container so that suspended people see where to write. The local database is migrated.

**Also fixed:** Search.Api could report an error when it was stopped twice at once (seen in a test); the last search counts are now dropped quietly in that case.

**Owner:** choose the address, then try an appeal by e-mail (rest of A-49). Staff answer within 7 days before an appeal shows as overdue: chosen while building, can be changed (`Admin:AppealResponseHours`).

## Session 2026-12-25 (36) — Amenities on the website (Claude Code, Windows)

**Approved by owner 2026-12-25.** Branch `feature/web-amenities`, from `main` after pull request 24. Checklist: IMPLEMENTATION_STATUS; what is left out: K-188.

**Deploying:** website only. No migration and no API change; the server must already have `GET /listings/v1/amenities` (pull request 22).

## Session 2026-12-25 (35) — Phase 20 follow-up: statistics page (Claude Code, Windows)

**Approved by owner 2026-12-25.** Trying it in the portal (A-48) is still open. Branch `feature/admin-statistics`, from `main` after pull request 23. Design: ADR-0024; checklist: IMPLEMENTATION_STATUS; limits of this part: K-190.

**Before deploying:** run `Core.Tools migrate` (migration `SearchDailyStat`) before the new Search.Api starts; without the table searches work but nothing is counted. `Export:SearchApiBaseUrl` in Core.Api is now also used for the statistics.

**Watch:** the accessibility check of the portal's `/listings` failed once and could not be repeated. If CI shows it again, read the rule name in the full log.

## Session 2026-12-25 (34) — Phase 20 follow-up: settings page (Claude Code, Windows)

**Approved by owner 2026-12-25.** Tried 2026-12-25 (A-47, session 43). Branch `feature/admin-settings`, from `main` after pull request 22. Design: ADR-0023; checklist: IMPLEMENTATION_STATUS; limits of this part: K-189.

**Before deploying:** run `Core.Tools migrate` (migration `AdRules`) before the new Core.Api starts; without the table it never becomes ready.

## Session 2026-12-25 (33) — Amenities in the app (Claude Code, Windows)

**Approved by owner 2026-12-25.** Branch `feature/app-amenities`, from `main` after pull request 21. Checklist: IMPLEMENTATION_STATUS; what is left out: K-188.

**Deploying:** import `data/seed/reference/reference-v3.json` for the Myanmar names. No migration. The server must be updated before the app: an older server has no amenity list.

## Session 2026-12-25 (32) — Phase 20 follow-up: master data editing (Claude Code, Windows)

**Approved by owner 2026-12-25.** Branch `feature/admin-master-data`, started from `feature/quality`. Design: ADR-0022; checklist: IMPLEMENTATION_STATUS.

**Before deploying:** run `Core.Tools migrate` (two migrations `PortalEditing`) before the new Core.Api starts; without them location and reference reads fail.

**First CI run (pull requests 20 and 21):** `restore-drill` had failed at its script check since it was added, and `ci-admin` on two pages at 320 px. Both fixed on this branch; the script check cannot run locally (ShellCheck is not installed), so CI must confirm it.

**Owner decisions for later parts (K-144):** settings page with ad rules only, changeable by admin and super admin; statistics with anonymous daily search counts.

**Next:** by owner choice: settings or statistics in the portal, amenities in the app (K-67, K-94), Phase 18, or Phase 22.

## Session 2026-12-25 (31) — Phase 21 quality (Claude Code, Windows)

**Approved by owner 2026-12-25.** Branch `feature/quality`, started from `feature/performance`. Checklist: IMPLEMENTATION_STATUS; what must work and how it is checked: `docs/testing/ACCEPTANCE_TESTS.md`. No migrations and no API change.

**Changed in the product:** the retry queues of the notification and report consumers carry their delay in the name (K-186). After the update the empty queues `notification.dispatch.retry` and `admin.reports.retry` stay on an existing broker; they are unused and harmless.

**Owner actions:** save the master instructions in the repository (D-01) so the 25 search scenarios can be checked one by one.

**Next:** with this part, all parts of Phase 21 are approved. By owner choice: Phase 18 (AI assistant), Phase 22 (mobile beta), or the admin follow-ups (K-144).

## Session 2026-12-25 (30) — Phase 21 performance (Claude Code, Windows)

**Approved by owner 2026-12-25.** Measured locally only (K-184). Branch `feature/performance`, started from `feature/disaster-recovery`. Results: `docs/testing/PERFORMANCE_REPORTS/PHASE_21_PERFORMANCE.md`; checklist: IMPLEMENTATION_STATUS. No migrations and no API change.

**Changed:** station search SQL, alert matching (`MatchPrefilter`), gateway compression, Myanmar font (WOFF2), broker set-up script (K-177), benchmark script (`-Reuse`, `-Gateway`, `-Sync`).

**Left on this computer:** container `shweeain-bench-postgres` (synthetic data only) for the next measurement.

**Next:** by owner choice: quality (last part of Phase 21), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (29) — Phase 21 disaster recovery (Claude Code, Windows)

**Approved by owner 2026-12-24.** Branch `feature/disaster-recovery`, started from `feature/accessibility`. Scope and evidence: IMPLEMENTATION_STATUS; design: ADR-0021; runbook: docs/operations/DISASTER_RECOVERY.md. No migrations and no API change.

**Owner actions:** before launch, create the backup key and keep it in two places (runbook §2).

**Not done:** everything that needs hosting (K-180).

**Next:** by owner choice: quality, performance (Phase 21), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (28) — Phase 21 accessibility (Claude Code, Windows)

**Approved by owner 2026-12-24.** Branch `feature/accessibility`, started from `feature/myanmar-sign-in` (contains its two documentation commits that are not in `main` yet). Scope, evidence and test results: IMPLEMENTATION_STATUS. No migrations, no realm or API change.

**How it works:** `isLargeText` (150 % and more) switches layouts; `FitText` for one-line places; `ChoiceDropdown` for drop-down lists; `TableScroll` in the portal. New app screens go into `test/accessibility/screens.dart`, which runs every check on them.

**Not done:** TalkBack and VoiceOver on a device (K-179); the script warnings on the website's 404 page (K-178).

**Owner actions:** one more Myanmar text to review, `messagesOther` ("တစ်ဖက်လူ: …"). It is not in the review file made earlier.

**Next:** by owner choice: bring in the reviewed texts, quality, performance and DR (Phase 21), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (27) — Phase 21 Myanmar sign-in pages and e-mails (Claude Code, Windows)

**Approved by owner 2026-12-24**, with the text review (D-20) still open. Merged into `main` as pull request 19. Branch `feature/myanmar-sign-in`, started from `feature/record-stack-upgrade`. Scope and evidence: IMPLEMENTATION_STATUS. No migrations. The realm file changed (locales, login and e-mail theme).

**Tests:** Core integration tests 289/289 (17 in `KeycloakTests`), Flutter 327/327 and analyzer clean, portal Vitest 100/100 and Playwright 39/39. Other .NET projects and the website unchanged, not run again locally. CI passed on `bc3ecb8`

**Members' order at registration:** name and e-mail address, then the link in the e-mail, then the first password. The Myanmar password page therefore says "set", not "change". Keycloak 26.7.0 does the same with this realm.

**Local stack:** Keycloak re-created with the theme folder, theme and languages set by the owner, new app build on the emulator. The owner signed in there in Myanmar on 2026-12-24.

**Owner actions:** the review of the Myanmar texts (`artifacts/myanmar-review/`, not committed; make it again with `scripts/myanmar-review.mjs`).

**Not done:** a password e-mail from the local stack; a run on a phone or iPhone; accessibility (K-146); lifestyle items in Myanmar (K-116).

**Next:** by owner choice: bring in the reviewed texts, accessibility, quality, performance and DR (Phase 21), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (26) — Phase 21 data export and account deletion in the app (Claude Code, Windows)

**Approved by owner 2026-12-24.** Scope and evidence: IMPLEMENTATION_STATUS; design: ADR-0020; findings: docs/reviews/PHASE_21_DATA_EXPORT_REVIEW.md. No migrations and no realm change.

**Tests:** .NET 1010/1010 (build 0 warnings); Flutter 325/325 (after K-171 to K-175), analyzer clean; website Vitest 51/51 and Playwright 45/45. Portal after K-174: Vitest 100/100, Playwright 39/39. CI not run (K-08).

**Local stack:** Local stack upgraded to Phase 21 on 2026-12-24 (new realm, database role, broker users, all migrations; four services healthy; the app on the emulator shows search results). The realm reset removed the two old local accounts; both databases were backed up first (outside the repository). Android builds started from the desktop app needed `JAVA_TOOL_OPTIONS=-Djdk.net.unixdomain.tmpdir=<short folder>` ("Unable to establish loopback connection").

**Signed-in run:** Signed-in run by the owner on the Android emulator, 2026-12-24: registration with a confirmed e-mail address, sign-in again, export to the share sheet, deletion request (planned 2027-01-07, latest 2027-01-23); the server recorded `account.data_exported` and `account.deletion_requested`. Exported files deleted at the next app start (K-170). Cancelling was run later the same day, with an ad and three photos up to "Waiting for review" (K-100); it found and fixed K-171 and K-172. The owner approved the ad in the portal (moderator with a one-time code); it is live on the local stack with its photos. Found: the portal and the search cards did not show photos; both built the same day (K-174, K-175), then the website photos (rest of K-175; website: Vitest 56/56, Playwright 51/51). Then the Dependabot updates (K-176): tested, merged, and the local stack upgraded the same day (backup outside the repository, `2026-12-24-before-service-upgrade`). The owner confirmed the photos in the portal. Pull requests 3, 13, 14 and 15 are merged. `scripts/setup-admin-portal.ps1` writes the portal's local settings. Not run: the final deletion, a real phone.

**Local setup:** `check-user-secrets.ps1 -Fix` now also sets `Media:S3:SecretKey` for photo storage. Locally Core.Api expects Search.Api on port 5102 for the export.

**GitHub:** the branch was pushed on 2026-12-24 with the owner's authorisation (the repository is public). The first CI runs failed on app formatting and four .NET tests (K-08, K-13, K-147); all have been fixed, and all six workflows pass. The compose service `minio` is now `storage` (SeaweedFS); `.env` needs no change, and the old empty volume `shweeain_minio-data` can be deleted.

**Owner decisions waiting:** public or private repository (D-04); the contact address and who answers it (K-169); the same 30-day period for everyone (K-168); a shorter hold for dismissed reports (K-166).

**Next:** by owner choice: the rest of Phase 21 (localisation and accessibility, quality, performance and DR), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (25) — Phase 21 privacy and retention built (Claude Code, Windows)

**Approved by the owner 2026-12-24.** Scope, evidence and results: IMPLEMENTATION_STATUS; design: ADR-0019; findings: docs/reviews/PHASE_21_RETENTION_REVIEW.md.

**Tests:** .NET 998/998 (build 0 warnings); portal Vitest 96/96 and Playwright 37/37. Flutter unchanged, not run again. CI not run (K-08).

**Owner actions:** those of session 24 for the local stack. The same `Core.Tools migrate` run also applies the six new migrations. `BlockedIdentity:Key` is optional locally and required elsewhere (infrastructure/docker/README.md).

**Owner decisions waiting:** what to do when someone reported for a scam deletes the account before staff act (K-160); a shorter hold for dismissed reports (K-166).

**Next:** by owner choice: account deletion and data export in the app (K-159, needed for the app stores), the rest of Phase 21 (localisation and accessibility, quality, performance and DR), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-24 (24) — Phase 21 security hardening delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-24.** Scope, evidence and results: IMPLEMENTATION_STATUS (Phase 21 checklist); findings: docs/reviews/PHASE_21_REVIEW.md.

**Tests:** .NET 984/984 (build 0 warnings); Flutter 301/301; portal Vitest 96/96 and Playwright 37/37. CI not run (K-08).

**Owner actions before the local stack works again:**
1. Add `RABBITMQ_CORE_PASSWORD`, `RABBITMQ_SEARCH_INDEXER_PASSWORD` and `POSTGRES_SEARCH_API_PASSWORD` to `infrastructure/docker/.env`, plus the two Keycloak secrets if they are still missing (K-145).
2. Follow "existing volume" in infrastructure/docker/README.md (database role, migrate, user-secrets).
3. Recreate the RabbitMQ container; re-import the realm (deletes local Keycloak users).

**Not done:** running the upgraded stack, the portal against real Keycloak (K-157), and the open items K-154 to K-158.

**Next:** by owner choice: the rest of Phase 21 (privacy and retention, localisation and accessibility, quality, performance and DR), Phase 18, or the admin follow-ups (K-144).

## Session 2026-12-21 (23) — Phase 20 delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-21** (commit `342dc8a`); ADR-0018 accepted. Next phase by owner choice.

**Done:** Phase 20 (Administration and Moderation), owner's scope: separate admin portal with its own MFA client; trust and safety first; full suspension; Report buttons in the app.

Built:
- the Admin module (schema `admin`): report cases, suspensions, hash-chained append-only audit log; the `/admin/v1` API in Core.Api (not routed by the gateway) and `/reports/v1`;
- moderation moved under `/admin/v1` with reason codes and notices; suspension across Profile, Listing, Wanted and Keycloak;
- Keycloak client `shweeain-admin` with password + TOTP; admin-only tokens;
- the admin portal `apps/admin` (Next.js BFF);
- the app's Report sheet and moderation notices.

Code and security reviews were run on the backend and on the portal and app; findings fixed or tracked (docs/reviews/PHASE_20_REVIEW.md, K-136…K-149, T-87…T-97).

**Tests:**
- .NET 920/920, build 0 warnings, including 214 Core integration tests and 4 Keycloak tests against a real Keycloak 26.7.
- Flutter 301/301, analyzer clean.
- Admin portal: lint and typecheck clean, Vitest 61/61, build OK, Playwright 26/26 (mock OIDC and fake API).
- CI not run (K-08).

**Owner actions:**
- Add `KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET` to `infrastructure/docker/.env` and re-import the realm (K-145); set the same secret in `apps/admin/.env.local`.
- Adopt the staff onboarding procedure: grant administrative roles only after supervised OTP enrolment (K-138).
- Decide on ban evasion (K-142) and retention (C-06); review the Myanmar strings (D-20).

**Not done:**
- A signed-in run of the portal against the real realm and Core.Api (TOTP), and applying the migrations to the local database (K-100).
- Master data, configuration editing, analytics (K-144); audit chain anchoring (K-139); atomic cross-module audit (K-136).

**Next:** by owner choice (18 AI Advertisement Assistant, 21 security hardening, or the admin follow-ups).

## Session 2026-12-21 (22) — Phase 17 delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-21** (commit `12c9d6d`); ADR-0017 accepted. Next phase by owner choice.

**Done:** Phase 17 (Messaging and Social Sharing) with the owner's scope: a Core module with a SignalR hub, conversations about listings and room requests, contact reveal on tap, website links and QR with app links off.

Built:
- the Messaging module (schema `messaging`, API_DESIGN §15, DATABASE_DESIGN §5a): conversations, messages, reports, contact reveals, outbox;
- the hub `/messaging/v1/hub` and port adapters in Core.Api; gateway route `core-messaging`;
- message pushes through the Notification module (`message_received`, `messages` preference);
- the app's Messages tab, thread, contact sheet, share link and QR, Wanted Message button, app-link parser (off).

Code and security reviews were run; all major and medium findings are fixed (docs/reviews/PHASE_17_REVIEW.md). The rest is tracked in K-130…K-135 and T-79…T-86. The fixes were not re-reviewed by the agents; tests cover them.

**Tests:**
- .NET 862/862, build 0 warnings, including 204 Core integration tests.
- Flutter 277/277, analyzer clean.
- CI not run (K-08).

**Not done:**
- Applying `MessagingConversations` and `NotificationMessages` to the local database and a signed-in run on the local stack or a device (K-100).
- WebSockets through the gateway end to end, and a backplane for more than one Core.Api instance (K-131).
- Moderation of reports and retention of reports and messages (K-130, K-133; Phase 20, C-06).
- App links on iOS (K-84, K-132).

**Next:** by owner choice (roadmap: 18 AI Advertisement Assistant, or 20 Administration and Moderation, which also picks up message reports).

## Session 2026-12-20 (21) — Phase 16 delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-20** (commit `a91c6de`); ADR-0016 accepted. Next phase by owner choice (roadmap: 17 Messaging, which also gives Notification its planned home, or 20 Administration and Moderation).

**Done:** Phase 16 (Saved Rooms and Search Alerts), with the owner's scope: full scope, FCM behind a switch (off), instant or daily alerts with a cap and quiet hours, matching moved to Search.

Built:
- saved rooms and saved searches in Search.Api (schema `alert`, API_DESIGN §13);
- the alert matcher in Search.Indexer, for saved searches and for Room Wanted requests (advertiser alerts);
- the Wanted outbox and events, the request replica in Search, wanted-matches and the batch endpoint (replaces `/requests/matching`);
- the Notification module in Core (schema `notification`, API_DESIGN §14): inbox, preferences, devices, consumer, dispatcher, FCM adapter;
- the app's heart, Saved tab, save search, inbox with bell and notification settings.

Code and security reviews were run: both high findings and all mediums are fixed, except proof for token moves (K-126). The rest is tracked in K-121…K-129 and T-71…T-78 (docs/reviews/PHASE_16_REVIEW.md). The fixes were not re-reviewed by the agents; tests cover them.

**Tests:**
- .NET 810/810, build 0 warnings, including 195 Core integration tests.
- Flutter 245/245, analyzer clean.
- CI not run (K-08).

**Not done:**
- Applying the new migrations to the local database (`SavedSearchAlerts`, `WantedOutbox`, `NotificationInbox`, `NotificationPushClaims`) and a signed-in run on the local stack or a device (K-100).
- Push delivery: needs the owner's Firebase project and APNs key, then the SDK, a token source and unregister on sign-out (K-122).
- A benchmark for the 60 s alert target (K-121).

**Next:** by owner choice: 17 Messaging or 20 Administration and Moderation.

**Open for the owner:**
- Create a Firebase project when push is wanted (no cost was incurred).
- Decide whether to delete the unused Phase 15 matcher (`WantedMatcher.cs` and its tests, K-124).

## Session 2026-12-20 (20) — Phase 15 delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-20** (commit `ae93a77`); ADR-0015 accepted. Next phase by owner choice (roadmap: 16 Saved Search and Alerts, which moves matching to Search, or 20 Administration and Moderation).

**Done:** Phase 15 (Room Wanted and Roommate), with the owner's scope:
- **Scope:** full (API, app, matching).
- **Visibility:** signed-in users only; no name or contact value; contact with messaging in Phase 17.
- **Preferences:** lifestyle items from reference data only, no protected attributes.
- **Lifecycle:** the same as listings.

Built:
- the Wanted module and API (browse, detail, matching, own requests, moderation; ADR-0015, API_DESIGN §12);
- migrations `InitialWanted` (Wanted) and `LifestyleOptions` (Reference, dataset v2);
- matching with the search semantics in reverse, from My ads;
- the app's request browse, detail, my requests, post and edit form;
- protected-attribute terms that send request text to a moderator (`Wanted:ReviewTerms`).

Code and security reviews were run: no critical or high findings. All mediums are fixed except retention (K-118), and the rest are tracked in K-114…K-120 (docs/reviews/PHASE_15_REVIEW.md). The fixes were not re-reviewed by the agents; tests cover them.

**Tests:**
- .NET 762/762, build 0 warnings, including 183 Core integration tests.
- Flutter 235/235, analyzer clean.
- CI not run (K-08).

**Not done:** applying `InitialWanted` and `LifestyleOptions` to the local database (`dotnet run --project src/Services/Core/ShweEain.Core.Tools`) and a signed-in run on the local stack or a device (K-100).

**Next:** by owner choice: 16 Saved Search and Alerts (moves matching to Search) or 20 Administration and Moderation.

**Open for the owner:** legal review of the roommate terms and lifestyle list (C-12, K-116); Myanmar names for lifestyle items (D-20).

## Session 2026-12-20 (19) — Phase 14 delivered locally (Claude Code, Windows)

**Approved by the owner 2026-12-20** (commit `d19bbe2`); ADR-0014 accepted. Next phase by owner choice (roadmap: 15 Room Wanted and Roommate and 20 Administration and Moderation depend on 14; 16 Saved Rooms and Search Alerts and 17 Messaging need only earlier phases).

**Done:** Phase 14 (Advertisement Management and Reposting), with the owner's scope:
- **Scope:** full (API, app, history and statistics).
- **Statistics:** daily views and shares, no personal data, own views excluded.
- **Edits:** re-checked; flagged edits go to review.
- **Reminders:** in the app now, push in Phase 16.

Built:
- the My Ads API (`/listings/v1/my-listings`): list, edit of published ads, lifecycle commands, repost with confirmation and cooldown, soft delete, history and statistics (ADR-0014, Proposed);
- the expiry reminder event and the maintenance step that raises it;
- migration `ListingManagement` (history, daily stats, soft delete, reminder time);
- view and share counting with a buffered writer;
- the app's My ads list, manage screen, repost dialog and edit mode in the wizard;
- fixes for K-97 (one property per home, rooms matched), K-103 (b) (advisory lock) and K-106.

Code and security reviews were run. All highs and mediums are fixed; the rest are tracked in K-107…K-113 (docs/reviews/PHASE_14_REVIEW.md). The fixes were not re-reviewed by the agents; tests cover them.

**Tests:**
- .NET 708/708, build 0 warnings, including 168 Core integration tests.
- Flutter 224/224, analyzer clean.
- No vulnerable NuGet packages.
- CI not run (K-08).

**Not done:** applying `ListingManagement` to the local database and a signed-in run on the local stack or a device (K-100).

**Owner actions:**
1. Run `Core.Tools migrate` against the local database before starting Core.Api.
2. ADR-0014 accepted with the phase approval.

**Open decisions:**
- Review of resubmitted ads in `ReviewMode=None` (they go live without review).
- How web views should be counted (K-108).
- Retention purge of deleted ads (K-107, with K-51 in Phase 23).

## Session 2026-12-20 (18) — Phase 13 delivered locally (Claude Code, Windows)

**Done:** Phase 13 (Advertisement Creation and Media), with the owner's scope:
- **Scope:** full (API, media and the app wizard).
- **Review:** listings go live except flagged ones, which are held.
- **Storage:** an S3 interface with local MinIO.
- **Images:** SkiaSharp and image_picker.

Built:
- listing drafts with autosave, check and publish;
- review mode with a minimal moderation API;
- encrypted unit number;
- a new Media module (upload through the API, re-encoding without metadata, S3 storage, access-controlled serving, clean-up; ADR-0013);
- photos in the listing detail and search;
- the app's Post tab with the 9-step wizard.

Code and security reviews were run. All highs and most mediums are fixed; the rest are tracked in K-101…K-106 (docs/reviews/PHASE_13_REVIEW.md).

**Tests:**
- .NET 670/670, build 0 warnings, including 155 Core integration tests and the S3 adapter against a throwaway MinIO container.
- Flutter 206/206, analyzer clean.
- No vulnerable NuGet packages.
- CI not run (K-08).

**Local stack:**
- `Core.Tools migrate` applied `WizardDraftsAndPhotos`, `InitialMedia` and `ListingCoverPhoto` to the local database.
- Core.Api ran in Development against a throwaway MinIO container (random credentials, removed afterwards). Health was green, the bucket was created at start-up, and the new endpoints answered 401 without a token.
- Not done: a signed-in wizard run (no synthetic realm user; the mobile client allows no password grant), and an emulator or device run (K-100).

**Owner actions before running photos locally:**
1. Start MinIO with the `storage` Compose profile (needs `MINIO_ROOT_PASSWORD` in `.env`).
2. Set the Core.Api user secret `Media:S3:SecretKey` to the same value.
3. Outside Development, set `DataProtection:KeysPath` to persistent, shared storage. Core.Api refuses to start without it.

**Open decisions:**
- Production object store and CDN, with hosting (D-16, K-99, K-105).
- Key ring protection (K-101).
- Moderation hardening and audit (K-102, Phase 20).
- Amenities step in the wizard (K-94).
- Better duplicate detection (K-95).

**Lessons:**
- SkiaSharp decodes PNG at full size: limit pixels per format and shrink before rotating.
- In JavaScript `String.replace`, replacement patterns (`$$`, `$'`) corrupt C# and SQL text. Use a function or split/join.
- A Markdown table row must stay on one line.

**Approved:** the owner approved Phase 13 on 2026-12-20 (commit `23e01a1`).

**Next session should:** start the next phase when the owner says so. Phase 14 (My Ads, reposting) builds directly on Phase 13 (K-97, K-103, K-106).


## Session 2026-12-20 (17) — Phase 19 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 12. Phase 19 (Public Website and SEO) with the owner's scope (public pages only; npm and Playwright allowed; `/my` and `/en` URLs; noindex until a production address; K-70 now): K-70 fixed in Core.Api; Search.Api station directory and sitemap endpoints; `apps/web` Next.js 16 site (home, search, listing, MRT pages, sitemaps, robots, app-link files, nonce CSP, hard-expiry API cache); ADR-0012; `ci-web.yml`; Dependabot npm. Reviews in docs/reviews/PHASE_19_REVIEW.md.

**Tests:** .NET 565/565 (0 warnings); web ESLint and TypeScript clean, Vitest 50/50, Playwright 41/41 (run twice); Flutter 192/192; repo checks pass. CI not run (K-08).

**Local stack:** Core, Search, Indexer and Gateway started with `--no-build` (`KeycloakAdmin__Enabled=false`), the site on port 3200 against the gateway: all page types and sitemaps rendered (5 synthetic listings, 18 stations), no CSP errors; everything stopped again (K-93).

**Open decisions:** before indexing: K-85 (shared rate limit: forwarded IP or a service partition), K-89 (personal data in listing text), K-88 (location inference), a domain (D-02). Myanmar web strings need the native review (K-92). App links need the app side (K-84).

**Lessons:** in Next.js 16, `force-cache` fetches still cache under `force-dynamic` and serve stale copies while keeping the last 200, so a removed page lives on; test with caching on. Next.js pages cannot send 410. Read the bundled docs in `node_modules/next/dist/docs`: proxy replaced middleware.

**Approved:** the owner approved Phase 19 on 2026-12-20 (commit `35c1456`).

**Next session should:** start the next phase when the owner says so. Indexing stays off until K-85, K-89 and a domain (D-02).

## Session 2026-12-19/20 (16) — Phase 12 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 10. Phase 12 (Advertiser Onboarding) with the owner's scope decisions (sign-in plus onboarding, code flow without a provider, draft versioned declarations, CEA format check shown as declared): Profile domain, persistence, API, declarations catalogue, code senders; `profile.advertiser_changed` and the `search.advertiser` replica; advertiser on the public listing detail through a Listing port; app sign-in (flutter_appauth, secure storage), API client auth, Account sign-in section, onboarding screens, listing detail row. Code and security reviews run; both highs fixed (the SMS-abuse one partly, rest K-78), mediums fixed or tracked (docs/reviews/PHASE_12_REVIEW.md).

**Tests:** .NET 559/559 (build 0 warnings), Flutter 192/192 (account goldens updated by design), analyze and format clean, repo checks pass. CI not run (K-08).

**Emulator:** APK with `SHWEEAIN_AUTH_ISSUER=http://localhost:58080/realms/shweeain` and `adb reverse tcp:58080 tcp:58080`; migrations applied, services started and stopped again. Sign-in reached Keycloak and opened Chrome; cancelling left the app signed out. Not done: signing in and onboarding on the device. Chrome's first-run screen accepts Google's terms (the owner's to complete), and there is no local test user: the realm requires e-mail verification and has no mail server (K-82).

**Approved:** the owner approved Phase 12 on 2026-12-20 (commit `682376f`).

**Open decisions:** SMS provider D-09 with the abuse controls in K-78; legal and Myanmar review of the declarations (K-77); type change after publishing (K-80, publish phase).

**Lessons:** a refresh racing sign-out can write tokens back, so guard async auth work with a session counter; never call an external sender inside a database transaction that may be retried; limits stored on a row the user can delete are no limits; a placeholder replica row must respect deletion tombstones; new tables inherit default privileges, so repeat REVOKEs in later migrations; Riverpod overrides can be given only once per container (pass test doubles as `pumpApp` parameters).

**Next session should:** start the next phase when the owner says so. Before the device sign-in check (K-82), the owner completes Chrome's first-run screen on the emulator and creates a synthetic local Keycloak user with a verified e-mail.
## Session 2026-12-18 (15) — Phase 10 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 04. Phase 10 (Tenant Mobile Search Experience) with the owner's scope decisions (map deferred, core filters, local stack plus fakes, details plus share): API client, search data and state, results, MRT picker, filters, sort, listing detail, share, en/my strings, Android `INTERNET` and debug-only cleartext. Code and security reviews run; all 3 high and all medium findings fixed or tracked (docs/reviews/PHASE_10_REVIEW.md).

**Tests:** analyze and format clean, 158/158 tests (8 golden images, unchanged by the fixes), repo checks pass. CI not run (K-08).

**Android:** debug APK built (NDK r30, K-60; Kotlin incremental compilation off after `share_plus` failed to compile, K-74) and run on `Pixel_10a` with `SHWEEAIN_API_BASE_URL=http://10.0.2.2:5110`: search screen and "No connection", because the gateway is not running.

**Local stack (2026-12-19, owner approved):** three user-secrets copied; migrate, import-location, import-reference, seed-listings, publish-location; indexer, Core.Api, Search.Api, gateway healthy. The app on the emulator showed the 5 synthetic listings, detail, MRT picker and distances, matching direct API calls. Fixed from the device: "1 months of rent" and the off-screen selected distance chip; 158/158 tests. `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET` is empty in `.env`, so Core.Api ran with `KeycloakAdmin__Enabled=false` (K-72). Run Core.Tools from its own folder.

**Approved:** the owner approved Phase 10 on 2026-12-19 (commits `9a8d14e`, `d1a3ada`).

**Open decisions:** map provider (K-66); public detail API minimisation (K-70); more filters (K-71); Myanmar copy (K-61).

**Lessons:** in Riverpod 3 a notifier's `ref.mounted` stays true across rebuilds, so async work must compare a build generation; the server refuses price sorts without a basis and fills in a 1 km distance when none is sent, so a fake API must apply the server's rules or such bugs pass the tests; Dart's JSON parser is not recursive; widget tests never compile Android code, so build the APK after adding a plugin; Kotlin incremental caches break across Windows drives; PowerShell expands `${...}` in double-quoted replacement strings.

**Next session should:** start the next phase when the owner says so: 12 Advertiser Onboarding, 19 Public Website and SEO, or the search map follow-up (K-66, needs a provider decision). The owner should add `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET` to `.env` (K-72).
## Session 2026-12-18 (14) — Phase 04 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 11; owner installed Flutter 3.50.3 and moved the Android SDK to `C:\Android\Sdk` (K-01 resolved). Phase 04 (Mobile Design System) with the owner's scope decisions (downloads allowed, gold + deep teal, five tabs + gallery, Material 3 with iOS touches): `apps/mobile`, tokens, Myanmar typography, themes, components, en/my strings, shell, gallery, Android/iOS hardening, `ci-mobile.yml`. Code and security reviews run; both high and all medium findings fixed or tracked (docs/reviews/PHASE_04_REVIEW.md).

**Tests:** `flutter analyze` clean, format clean, 92/92 tests (5 golden images, checked by eye), repo checks pass. CI not run (K-08).

**Android:** owner installed NDK r30; Flutter asks for 28.2, so the build takes `-P shweeainNdkVersion` (K-60, README). Debug APK built, installed and run on the `Pixel_10a` emulator: tabs, Myanmar + dark, gallery, dialog all correct, no errors in the log. iOS needs a Mac (K-03).

**Open decisions:** approval of Phase 04; Myanmar copy and the Latin-digit choice (D-20, K-61); brand app icon (K-63).

**Lessons:** Flutter 3.50 moved Material to `package:material_ui` and Cupertino to `package:cupertino_ui`. A `ThemeData` only gets font sizes inside `MaterialApp`; build text themes on `Typography.englishLike`. Noto Sans Myanmar is variable: set the `wght` axis with every weight. It has no `≈`: write words. iOS alert dialogs override text styles (pass complete `inherit: false` styles). Dialog actions must pop the dialog's navigator, not the tab's. `R` is a PowerShell alias (`Invoke-History`): never name a helper `R`.

**Approved:** the owner approved Phase 04 on 2026-12-18 (commits `87eba4c`, `f83bee7`).

**Next session should:** start the next phase when the owner says so. Phases whose dependencies are met: 10 (Tenant Mobile Search Experience, needs 04 and 09), 12 (Advertiser Onboarding, needs 11), 19 (Public Website and SEO).
## Session 2026-12-18 (13) — Phase 11 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 09; Phase 11 (Authentication and User Profiles) with the owner's scope decisions (full deletion flow, disabled social-login placeholders, blocks with the search filter, test-signed and real-Keycloak tests). JWT validation in BuildingBlocks; Profile module and API; account deletion worker with the Keycloak admin client; Listing account-closure commands; Search block replica and viewer filter; realm export, Compose and env checks; ADR-0011 (accepted with the approval). Code and security reviews run; the high and all medium findings fixed (docs/reviews/PHASE_11_REVIEW.md).

**Tests:** build 0 warnings (-p:CI=true), 496/496 tests (128 integration on fresh PostGIS, RabbitMQ and Keycloak 26.7 containers; the Keycloak image was already local), repo checks pass. CI not run (K-08).

**Not done:** running against the local stack. The owner must first: add `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET` to `.env` (Compose now refuses to start without it; `check-env.ps1` reports it), run `check-user-secrets.ps1 -Fix` (copies it to Core.Api `KeycloakAdmin:ClientSecret`), and re-import the realm or add the client by hand (K-50, infrastructure/docker/README.md). Then `Core.Tools migrate`.

**Open decisions:** approval of Phase 11 and ADR-0011; Sign in with Apple needs a Keycloak extension or another approach before Google can be enabled (K-49); still open K-33 with K-42, K-35, K-36, K-48.

**Lessons:** Keycloak marks login cookies `Secure`, so .NET's cookie container drops them over http (tests keep cookies themselves); with `registrationEmailAsUsername` the e-mail is the username; a client with `fullScopeAllowed` off needs scope mappings even for its own service-account roles; EF Core `FromSql` ignores complex-property column names (take the row lock in its own statement). The real-Keycloak test found the missing scope mapping, which unit tests could not.

**Approved:** the owner approved Phase 11 on 2026-12-18 (commit `10e3001`); ADR-0011 accepted with it.

**Toolchain:** the owner installed Flutter 3.50.3 and moved the Android SDK to `C:\Android\Sdk`; `flutter doctor` passes for Android (K-01 resolved 2026-12-18).

**Next session should:** start the next phase when the owner says so. Phases whose dependencies are met: 04 (Mobile Design System, now unblocked), 12 (Advertiser Onboarding), 19 (Public Website and SEO). Phase 10 waits on Phase 04.
## Session 2026-12-17/18 (12) — Phase 09 delivered locally (Claude Code, Windows)

**Done:** Phase 09 (Search Ranking and Performance) with the owner's scope decisions (k6 in Docker, direct bench seeder, benchmark before `base_score`, all sync operations). Lag metric, DLQ monitor and redrive, relay parking and unpark, reconciliation and in-place rebuild, caches, station radius guard (K-41), benchmark tooling and a 100k report. Three reviews; all high and medium findings fixed (reconciliation redesigned around "rewind", rebuild in place, visibility never parked). The benchmark found a pre-existing concurrency bug in `SqlSearchReadModel` (reader disposed twice), now fixed with a regression test.

**Tests:** build 0 warnings (-p:CI=true), 401/401 tests (112 integration on fresh PostGIS and RabbitMQ containers), migrations in sync, repo checks pass. CI not run (K-08). Benchmark: search p95 60 ms, count 43 ms, autocomplete 2.5 ms with caches off, 0 errors over 10 min (local workstation only, K-44).

**Not done:** running against the local stack; after deploying Phase 09 run `Core.Tools outbox-unpark listing` and `location` once (K-47). Index-sync latency under load not measured; CI benchmark job (K-44); worst-case location searches above budget (K-48).

**Open decisions:** approval of Phase 09; still open K-33 with K-42, K-35, K-36.

**Lessons:** never dispose an Npgsql data-source reader twice (the second dispose drains a pooled connection someone else holds); short smoke runs do not show concurrency bugs; give every k6 request a fixed `name` tag (cursor URLs explode the metric series); keep one API log per benchmark run. The bench container `shweeain-bench-postgres` is left running for inspection (`docker rm -f shweeain-bench-postgres` removes it).

**Approved:** the owner approved Phase 09 on 2026-12-18 (commit `24f2a33`).

**Next session should:** start the next phase when the owner says so. Phase 10 (Tenant Mobile Search Experience) waits on Phase 04, blocked by K-01; phases whose dependencies are met: 11 (Authentication and User Profiles) and 19 (Public Website and SEO). Consider K-48 before launch.

## Session 2026-12-17 (11) — Phase 08 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 07; Phase 08 (Advanced MRT and Geospatial Search) with the owner's scope decisions (location events; area on postal rows; copied postal points; autocomplete now). Location outbox and events, dataset v2 with `areaKey`, shared outbox relay in BuildingBlocks (`ListingOutboxRelay.cs` removed, recoverable from `e98840e`), search replica and station distances, location filters, `nearest_mrt`, `nearestStation`, transit endpoints. Code, security and search reviews run; findings fixed or tracked (docs/reviews/PHASE_08_REVIEW.md).

**Tests:** build 0 warnings (-p:CI=true), 378/378 tests (104 integration on fresh PostGIS and RabbitMQ containers), Location and Search migrations in sync, repo checks pass. CI not run (K-08).

**Not done:** running against the local stack. Order there: `Core.Tools migrate`, `import-location data/seed/location/synthetic-location-v2.json`, `publish-location` (once, for data imported before Phase 08), then Core.Api (both relays) and Search.Indexer (infrastructure/docker/README.md). Owner runs `check-user-secrets.ps1 -Fix` first.

**Open decisions:** approximate public point for search and listing pages (K-33 with K-42, release blocker); still open: K-35, K-36.

**Lessons:** a context with a retrying execution strategy refuses user transactions: run outbox batches through `CreateExecutionStrategy().ExecuteAsync`. The configuration binder appends to array defaults: keep array options nullable with a code default. Unsorted expected lists of v7 GUIDs from one millisecond make flaky asserts. Exact distances and fine scores leak positions: round what the API returns.

**Approved:** the owner approved Phase 08 on 2026-12-17 (commit `3dbdbde`).

**Next session should:** start Phase 09 when the owner says so (ranking and performance: EXPLAIN/latency evidence for the location queries and autocomplete, reconciliation and rebuild, K-37, K-39, K-41, K-43).

## Session 2026-12-17 (10) — Phase 07 delivered locally (Claude Code, Windows)

**Done:** owner approved Phase 06; Phase 07 (Core Search Engine) with the owner's scope decisions (full sync path now; non-location filters now; any-room matching; query-time score). New projects Search.Application, Search.Infrastructure, Search.Indexer and Search.Tests; Core outbox relay; shared RabbitMQ connection; search schema and migrations; search and count endpoints on Search.Api. Code, security and search reviews run and their findings fixed or tracked (docs/reviews/PHASE_07_REVIEW.md).

**Tests:** build 0 warnings (-p:CI=true), 341/341 tests (95 integration on fresh PostGIS and RabbitMQ containers; Testcontainers.RabbitMq added with owner approval), migrations in sync, repo checks pass. CI not run (K-08).

**Not done:** running the relay and indexer against the local stack. Search.Indexer now has its own user-secrets store: the owner runs `pwsh ./scripts/check-user-secrets.ps1 -Fix` once, then `Core.Tools migrate` (now includes the search schema), Core.Api and Search.Indexer (infrastructure/docker/README.md).

**Open decisions:** K-35 (read-only role for Search.Api), K-36 (GET form of the search API), stale-freshness cap semantics (SEARCH_RANKING as built); still open from before: K-33, K-32 area link.

**Lessons:** RabbitMQ.Client 7 has no `IAutorecoveringConnection`; use `CloseReason.Initiator`. A passive declare of a missing queue closes its channel: probe with a throwaway channel. Two hosts with a `Program` class in one test project need an `extern alias`. Npgsql's `Down` for a removed extension drops it: keep shared extensions out of rollback.

**Approved:** the owner approved Phase 07 on 2026-12-17 (commit `e98840e`).

**Next session should:** start Phase 08 (Advanced MRT and Geospatial Search) when the owner says so, starting with the postal → area link (K-32); optionally run the relay and indexer against the local stack first (owner runs `check-user-secrets.ps1 -Fix`).

## Session 2026-12-17 (9) — Phase 06 delivered locally (Claude Code, Windows)

**Done:** Phase 06 (Property, Room and Listing domain) with the owner's scope decisions (Reference module for rules and amenities; read-only API). New modules Reference and Listing (Domain/Application/Infrastructure) hosted by Core.Api; schemas eference and listing through EF migrations; GET /listings/v1/listings/{id}; Core.Tools import-reference and seed-listings; reference seed v1 (rules pending legal review). Code, security and search reviews done and fixed (docs/reviews/PHASE_06_REVIEW.md).

**Tests:** build 0 warnings (-p:CI=true), 248/248 tests (61 integration on a fresh PostGIS container), migrations in sync with the model, repo checks pass. CI not run (K-08).

**Not done:** migrate/import/seed against the running local stack (owner runs pwsh ./scripts/check-user-secrets.ps1 -Fix once; then migrate, import-location, import-reference, seed-listings).

**Open decisions:** K-33 (address precision for landed/shophouse listings, before real listings); K-32 multi-room filter semantics and the postal → area link (before Phase 07 contract tests); legal review of rules (K-29).

**Lessons:** PowerShell edit scripts must match the file's line endings (LF vs CRLF); dotnet ef … --no-build checks the last build, so rebuild after adding a migration. Never let one commit emit two events with the same aggregate version.

**Approved:** the owner approved Phase 06 on 2026-12-17 (commit `8f5d424`).

**Next session should:** start Phase 07 (Core Search Engine: outbox relay, indexer, read model) when the owner says so; resolve K-32 (postal → area link, multi-room filters) before the indexer contract tests. Optionally load the synthetic data into the local stack first (owner runs `check-user-secrets.ps1 -Fix`).
## Session 2026-12-17 (8) — Phase 05 delivered locally (Claude Code, Windows)

**Done:** Phase 05 (Country, Location and MRT master data), uncommitted until the Phase 05 commit on `feature/shweeain-foundation`. Location module (Domain/Application/Infrastructure) hosted by Core.Api; schema `location` via 2 EF Core migrations; `ShweEain.Core.Tools` (`migrate`, `import-location`); synthetic dataset in `data/seed/location`; endpoints `GET /location/v1/countries/{code}` and `/postal-codes/{code}`. Code and security reviews done (`docs/reviews/PHASE_05_REVIEW.md`); all critical/high/medium findings fixed except the postal rate limit (K-25, blocker before real data). Npgsql moved 11 → 10.0.4 for the EF provider.

**Tests:** build 0 warnings (`-p:CI=true`), 156/156 tests, including 39 integration tests on a fresh `postgis/postgis` container initialised with `01-init.sh` (needs Docker; Ryuk disabled, K-27). Repo checks pass. CI not run (K-08).

**Not done:** migrate/import against the running local stack. The owner needs to run `pwsh ./scripts/check-user-secrets.ps1 -Fix` once (adds the Core.Tools migrator password), then the two commands in `data/seed/location/README.md`. Search Architect review deferred to Phase 07 (only the nearby query is search-facing).

**Lessons:** EF commands must never reach another project's database: the design-time factory uses port 1 on purpose. In scripts, `[IO.File]` uses the process directory, not `Set-Location`.

**Approved:** the owner approved Phase 05 on 2026-12-17 (commit `de1f43c`).

**Next session should:** start Phase 06 (Property, Room and Listing domain) when the owner says so. Optionally load the synthetic data into the local stack first (owner runs `check-user-secrets.ps1 -Fix`). Open: K-24…K-28, D-08 (data licence), D-20 (Myanmar names review), D-04, D-21, K-22.

## Session 2026-12-17 (7) — Phase 03 smoke test (Claude Code, Windows)

**Done:** With owner permission, pulled `postgis/postgis:17-3.5` (PostgreSQL 17.5, PostGIS 3.5.2) and pinned it by digest (`5b126cb`). The owner created `infrastructure/docker/.env` and set the service user-secrets. Smoke test passed: all containers healthy; init script created the extensions, schemas and least-privilege roles (grants checked in a rolled-back transaction); Keycloak realm imported; Core.Api and Search.Api `/health/ready` = 200; gateway forwards to both services and all three export traces and logs to the collector. Fixes found on the way: the `.env` reader in the helper scripts cut values at `#` (now `scripts/EnvFile.psm1`, Compose rules); added `scripts/check-user-secrets.ps1 -Fix`; gateway dev port moved 5100 → 5110 because another local project (Merchora) listens on 5100.

**Tests:** build 0 warnings, 35/35 tests, repo checks pass. Smoke-test evidence in IMPLEMENTATION_STATUS (Phase 03 row 10). CI still not run (K-08).

**State left running:** the ShweEain Docker stack (`docker compose down` in `infrastructure/docker` stops it and keeps data). Services were stopped.

**Approved:** the owner approved Phase 03 on 2026-12-17.

**Next session should:** start the next phase the owner chooses: Phase 04 (needs Flutter, K-01) or Phase 05 (master data; depends only on 03). Open decisions: D-04 (GitHub repository and `main`), D-21 (object storage), K-22 (permission settings).

## Session 2026-12-16 (6) — Phase 02 approved; Phase 03 delivered locally (Claude Code, Windows)

**Done:** Recorded the Phase 02 approval (`77d0fd4`). Phase 03: .NET 10 solution `src/ShweEain.slnx` (BuildingBlocks.Hosting, BuildingBlocks.Infrastructure, Gateway, Core.Api, Search.Api, five test projects), shared build settings, `global.json`, Docker Compose stack with init script, Keycloak realm and OTel collector config, `scripts/check-env.ps1`, CI workflows `ci-dotnet` and `codeql`, Dependabot for NuGet and compose. Code Reviewer and Security Reviewer agents reviewed the work; fixes applied (`docs/reviews/PHASE_03_REVIEW.md`).

**Tests:** `dotnet build src/ShweEain.slnx -p:CI=true`: 0 warnings, 0 errors (Debug and Release). `dotnet test`: 35/35 pass. `scripts/check-repo.ps1` passes. `docker compose config` valid; init script passes `bash -n`; realm JSON parses; `check-env.ps1` tested on scratch files (placeholders, reuse, short password rejected; valid file accepted). **Not run:** the stack itself (PostGIS image not downloaded, K-12) and all CI workflows (no remote, K-08).

**Blockers:** Owner permission to pull `postgis/postgis:17-3.5` for the smoke test. D-04 (main branch, GitHub repository). Owner decision on `.claude/settings.json` hardening (K-22). D-21 (object storage).

**Next session should:** with permission, pull the PostGIS image, have the owner create `.env`, run `check-env.ps1`, `docker compose up -d`, confirm all containers healthy, set user-secrets, and confirm `/health/ready` = 200 for Core.Api and Search.Api (checklist item 10). Then request Phase 03 approval. Phase 04 (Flutter) is blocked by K-01.

## Session 2026-12-16 (5) — Phase 01 approved; Phase 02 delivered locally (Claude Code, Windows)

**Done:** The owner approved Phase 01 (Q-1…Q-4 as proposed). Committed the approval and review fixes as `3b34a13`. Phase 02: added `.gitignore`, `.gitattributes`, `.editorconfig`, 13 agents in `.claude/agents/`, `.claude/settings.json`, `CONTRIBUTING.md`, `scripts/check-repo.ps1`, `.github/workflows/repo-checks.yml` and `.github/dependabot.yml`. Updated CLAUDE.md §6.

**Tests:** `pwsh ./scripts/check-repo.ps1` passes (66 files, 13 agents). A self-test on a scratch copy with 7 injected faults (agent name mismatch, Edit on a read-only agent, invalid settings JSON, tracked env file, broken link, fake access key, missing required file) detected all 7 and exited 1. The CI workflow has never run (no remote).

**Blockers:** No `main` branch and no GitHub remote (D-04). Flutter not installed (K-01, blocks Phase 04).

**Next session should:** after owner approval of Phase 02 (and D-04 if given: create `main`, create the private GitHub repository, push, and confirm CI passes), start Phase 03 (Docker Compose infrastructure, .NET 10 solution skeleton, gateway, health checks, CodeQL).

## Session 2026-12-16 (4) — Phase 01 self-review and fixes (Claude Code, Windows)

**Done:** Committed Phase 00 + Phase 01 drafts as `c2f70f3` on `feature/shweeain-foundation` (first commit; `main` has no commits; nothing pushed). Reviewed the Phase 01 drafts (`docs/reviews/PHASE_01_DESIGN_REVIEW.md`, 17 findings) and, on the owner's instruction, applied every fix. Main changes: fixed reference time and score generation in search cursors; diversity cap dropped; `price_period` (monthly only) added; deposit amount derived from months; occupancy cap checked per property inside the publish transaction; block and viewed data replicated into the search schema; alerts match through `search.listing_indexed` with the same SQL predicate builder; precomputed `base_score`; location inputs combine with OR (Q-6); HDB minimum lease for all arrangements; `offer_key` defined; `410 Gone` for ended public listings; state-machine gaps closed.

**Build/test results:** None. Documentation only.

**Blockers:** Owner approval of Phase 01 (open Q-1…Q-4). D-01 (master instructions in the repository) still open.

**Next session should:** on approval, mark Phase 01 complete and start Phase 02.

## Session 2026-12-16 (3) — Phase 00 approved, Phase 01 drafted (Claude Code, Windows)

**Done:** The owner approved Phase 00 in chat. The agreement is now v1.0 Approved, ADR-0001…0009 are Accepted and decisions D-01…D-20 are adopted as recommended. Drafted all twelve Phase 01 design documents (see the Phase 01 checklist in IMPLEMENTATION_STATUS). Updated the RTM, the roadmap and the changelog. SYSTEM_ARCHITECTURE and SEARCH_ENGINE_DESIGN now point to the Phase 01 documents where those refine them.

**Design changes from Phase 00 worth reviewing:** (1) the search read model deletes hidden listings instead of flagging them, with a version guard so late events cannot bring them back; (2) `room_types` is an array because one offer can cover several rooms; (3) unknown lease terms are an explicit exception to the "unknown never matches" rule (Q-1); (4) contact details are revealed only through an authenticated, logged call.

**Build/test results:** None. Phase 01 contains no code.

**Blockers:** Owner review of Phase 01 and answers to Q-1…Q-5. First commit (D-04) not yet authorised. Master instructions not yet saved (D-01), so the 25 search scenarios cannot be mapped rule by rule.

**Next session should:** apply the owner's Phase 01 review. With approval, mark Phase 01 complete and start Phase 02 (repository foundation: first commit, `.claude/agents`, .NET solution skeleton, CI skeleton).

## Session 2026-12-16 (2) — Phase 00 environment check (Claude Code, Windows)

**Done:** Ran the session-start checklist. Phase 00 is still **awaiting owner approval**: the agreement's approval section (§15) is unsigned and the ADRs are Proposed. So Phase 01 was not started. Ran `scripts/check-dev-environment.ps1` on the Windows host and recorded the results.

**Files changed:** IMPLEMENTATION_STATUS.md, KNOWN_ISSUES.md (K-01, K-02, new K-07), SESSION_HANDOVER.md. New: `docs/implementation/ENVIRONMENT_CHECK.txt` (script output).

**Build/test results:** None. No code yet.

**Blockers:** Owner approval of Phase 00 and decisions D-01…D-20. First commit (D-04) not authorised. Flutter not installed.

**Next session should:** after approval, set the agreement to v1.0 Approved and the ADRs to Accepted. Make the first commit if authorised. Then start the Phase 01 design documents (list below).

## Session 2026-12-16 — Phase 00 kickoff (Claude, Cowork)

**Done:** Inspected the empty project folder (no Git). Checked tools (VM only). Reviewed competitors and Singapore rental rules from public pages. Drafted the full Phase 00 documentation set, plus CLAUDE.md, AGENTS.md and the Windows environment-check script.

**Files created:** README.md, CLAUDE.md, AGENTS.md, scripts/check-dev-environment.ps1, docs/** (see CHANGELOG).

**Build/test results:** None. No code yet.

**Blockers:** Owner approval of Phase 00. Windows tool inventory unknown. Git not initialised.

**Next session should:**
1. Read the owner's approval and any changes, then update PROJECT_AGREEMENT to v1.0 (Approved) and set the ADRs to Accepted.
2. Get the output of `scripts/check-dev-environment.ps1` and update IMPLEMENTATION_STATUS and KNOWN_ISSUES.
3. With authorisation: `git init`, first commit on `main`, then create `feature/shweeain-foundation`.
4. Start Phase 01: BOUNDED_CONTEXTS, DOMAIN_MODEL, DOMAIN_EVENTS, DATABASE_DESIGN, SEARCH_FILTER_SPECIFICATION, API_DESIGN, SECURITY_ARCHITECTURE, THREAT_MODEL, DEPLOYMENT_ARCHITECTURE.
