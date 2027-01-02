# Implementation Status

Last updated: **2026-12-27** · Current phase: **Phase 22, Mobile Beta, Android part: in progress** · **Phase 18, AI Advertisement Assistant: approved by owner 2026-12-25** (off until the owner adds a key) · Areas in Room Wanted ads and the app's search: **merged 2026-12-25 with pull request 30** at the owner's request, tried in the app (A-52) · Dependency updates (PostGIS 17-3.6, Mailpit 1.35.1, K-176): **Approved by owner 2026-12-25**, merged with pull request 31, local stack upgraded · Amenities in Room Wanted ads: **Approved by owner 2026-12-25** · Phase 20 follow-up (bulk actions): **Approved by owner 2026-12-25**, merged with pull request 27 (tried in the portal, A-50) · Phase 20 follow-up (appeals): **Approved by owner 2026-12-25**, merged with pull request 26 (address for suspended people not chosen; trying it, A-49, still open) · Amenities on the website: **Approved by owner 2026-12-25** · Phase 20 follow-up (statistics page): **Approved by owner 2026-12-25**, merged with pull request 24 (tried in the portal, A-48) · Phase 20 follow-up (settings page, ad rules): **Approved by owner 2026-12-25**, merged with pull request 23 (trying it in the portal, A-47, still open) · Amenities in the app: **Approved by owner 2026-12-25**, merged with pull request 22 (Myanmar names and the ad form step on a device still to be confirmed by the owner) · Phase 20 follow-up (master data editing): **Approved by owner 2026-12-25** (settings, statistics and appeals open, K-144) · Phase 21 (quality, last part): **Approved by owner 2026-12-25** (app against real services K-185, search scenarios D-01) · Phase 21 (performance): **Approved by owner 2026-12-25** (measured on a workstation only, K-184) · Phase 21 (disaster recovery): **Approved by owner 2026-12-24** (daily run, second copy and timed restore need hosting, K-180) · Phase 21 (accessibility): **Approved by owner 2026-12-24** (no screen-reader pass on a device, K-179) · Phase 21 (Myanmar sign-in and e-mails): **Approved by owner 2026-12-24** (Myanmar texts are drafts, D-20; sign-in in Myanmar run on the Android emulator 2026-12-24, not on a phone, K-16) · Phase 21 (data export and account deletion in the app): **Approved by owner 2026-12-24** (CI not run, K-08; local stack upgraded 2026-12-24, export and deletion request run signed in on the emulator 2026-12-24; rest K-100; contact address K-169) · Phase 21 (privacy and retention): **Approved by owner 2026-12-24** (CI not run, K-08; migrations not on the local database, K-100) · Phase 21 (security hardening): **Approved by owner 2026-12-24** (CI not run, K-08; local stack not upgraded, K-100) · Phase 20: **Approved by owner 2026-12-21** (CI not run, K-08; real-realm portal run and local migrations not done, K-100; staff onboarding procedure K-138) · Phase 17: **Approved by owner 2026-12-21** (CI not run, K-08; local-stack migration, signed-in and device run not done, K-100; hub through the gateway and backplane, K-131; report moderation Phase 20, K-130) · Phase 16: **Approved by owner 2026-12-20** (push off until Firebase, K-122; CI not run, K-08; local-stack migration, signed-in and device run not done, K-100; 60 s alert target not measured, K-121) · Phase 15: **Approved by owner 2026-12-20** (CI not run, K-08; local-stack migration, signed-in and device run not done, K-100; legal review of roommate terms C-12, K-116) · Phase 14: **Approved by owner 2026-12-20** (CI not run, K-08; local-stack migration, signed-in and device run not done, K-100; retention of deleted ads K-107) · Phase 13: **Approved by owner 2026-12-20** (CI not run, K-08; device run and signed-in local run not done, K-100; key ring protection K-101) · Phase 19: **Approved by owner 2026-12-20** (CI not yet run, K-08; site stays noindex until K-85, K-89 and a domain, D-02; Myanmar web strings K-92) · Phase 12: **Approved by owner 2026-12-20** (CI not yet run, K-08; device sign-in not yet done, K-82; SMS provider D-09 / K-78; declaration texts are drafts, K-77; badge meaning K-79) · Phase 10: **Approved by owner 2026-12-19** (CI not yet run, K-08; local-stack run done 2026-12-19, K-72; map deferred, K-66; more filters K-71) · Phase 04: **Approved by owner 2026-12-18** (CI not yet run, K-08; Myanmar copy review D-20, K-61; iOS not built, K-03) · Phase 11: **Approved by owner 2026-12-18** (CI not yet run, K-08; local-stack run not yet done; realm re-import K-50; Apple sign-in K-49) · Phase 09: **Approved by owner 2026-12-18** (CI not yet run, K-08; local-stack run not yet done; worst-case location searches K-48) · Phase 08: **Approved by owner 2026-12-17** (CI not yet run, K-08; local-stack run not yet done; open decisions K-33 with K-42) · Phase 07: **Approved by owner 2026-12-17** (CI not yet run, K-08; local-stack run not yet done; open decisions K-35, K-36) · Phase 06: **Approved by owner 2026-12-17** (CI not yet run, K-08; local-stack seed not yet run; open decisions K-32, K-33) · Phase 05: **Approved by owner 2026-12-17** (CI not yet run, K-08; local-stack import not yet run) · Phase 03: **Approved by owner 2026-12-17** (CI not yet run, K-08) · Phase 02: **Approved by owner 2026-12-16** (CI not yet run, K-08) · Phase 01: **Approved by owner 2026-12-16** · Phase 00: **Approved by owner 2026-12-16**

## Phase 22 checklist: Mobile Beta, Android part (ADR-0028)

Owner decisions (2026-12-26): Android first; buys a domain; server prepared now and rented later; simple icon; AI help off in the first test.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | App icon and store banner | Done, owner may ask for changes | `docs/store/google-play` |
| 2 | Signed release build | Done: the owner created the upload key 2026-12-26; build 5 (1.0.0) is signed with it and checked (signature, addresses, permissions), installed on the owner's device. Build 7 uploaded to Google Play by the owner 2026-12-27 | `scripts/android` |
| 3 | Test server | **Running since 2026-12-26** (DigitalOcean, Singapore); backup, second copy and a practice restore done; alerts by e-mail **on since 2026-12-26** (43 checks passed; the test e-mail reached the owner); a restore onto a new server is prepared and tried here with invented data (2026-12-28), on a rented server open (K-196) | SESSION_HANDOVER, DISASTER_RECOVERY section 7 |
| 4 | Limits by the visitor's own address | Done | `TrustedProxyTests` |
| 5 | Store texts, data safety answers, privacy notice | English texts and data safety answers entered in Play Console by the owner 2026-12-27, not sent for review; Myanmar text: owner's review open | `docs/store` |
| 6 | Real MRT stations, towns and postal codes | Done, tried in the app with real postal codes 2026-12-26 | `AddressLookupTests`, ADR-0029 |
| 7 | Release app against the real server | Done by the owner on a tablet: register, post, approve, search, message; faults found in the ad form fixed. Build 5 tried by the owner on a phone: everything worked (K-197) | `post_test.dart`, `messaging_test.dart` |
| 8 | Privacy page | Built in both languages, tests passed (website 59 unit and 80 browser, app 738, Keycloak 21); **online since 2026-12-26**, linked from the footer and the registration pages; open: whether the operator name shown is a registered business, Myanmar review, lawyer | `pages.spec.ts`, `KeycloakTests`, `data_sources_test.dart` |
| 9 | Screenshots, upload, closed test (12 testers, 14 days) | Screenshots chosen by the owner; internal testing runs since 2026-12-27 on two devices; **closed test open**, terms of use first (K-200) | `docs/store/google-play/screenshots`, `scripts/store` |
| 10 | iPhone | **In progress**: runs on the owner's iPhone, sign-in, notifications, icon; test with outside people started 2027-01-01 (Apple approved build 2; the group has build 4, the same app code as Android version 27, at most 10 people); room links and notification pictures work on the owner's iPhone. Sender address registered at Apple (owner, 2027-01-01). E-mail to a hidden address works (owner, same day). Open: completed deletion with a real Apple account, Apple's logo (K-49), store address for the update message, App Store review | `IOS_HANDOVER.md` |
| 11 | Phone notifications on Android | Done: server on since 2026-12-26; confirmed by the owner 2026-12-27 on a vivo V21e and a Redmi Pad 2 Pro: arrive with the app closed, a tap opens the chat, none after signing out. App 749 tests, .NET 1,180 | K-122, PUSH_SETUP |
| 12 | Terms of use and content rules | Built and tested 2026-12-27; wording approved by the owner the same day; server and website updated 2026-12-27 (`7002343`), pages checked from outside, GitHub checks passed; build 8 on the Redmi since 12:41 the same day; build 9 confirmed by the owner on both devices the same day ("Not now" not mentioned separately); **open:** the privacy notice names the stored acceptance since 2026-12-27, wording approved by the owner, online the same day (K-200); lawyer (C-06) | ADR-0031, `TermsApiTests`, `terms_test.dart`, `pages.spec.ts` |
| 13 | Found by the owner in build 8: earlier messages missing after "Contact the advertiser", app version and signed-in account not shown | Built 2026-12-27, tests passed (app 769, .NET 1,213); server updated, build 9 from Google Play confirmed by the owner on the Redmi and the vivo the same day | K-201, `MessagingApiTests`, `messaging_test.dart`, `account_info_test.dart` |
| 14 | Staff portal: find published ads | Built 2026-12-27, tests passed (.NET, portal 117 unit and 100 browser); on the server, confirmed by the owner the same day | K-202, `AdminApiTests.Search`, `ads.spec.ts` |
| 15 | Report ads that are paused, rented or deleted | Built 2026-12-27, tests passed (.NET, app 772 + 14 skipped); committed and on the server since 2026-12-27; **not in the app from Google Play** (build 10); both Myanmar texts approved by the owner the same day | K-162, `AdminApiTests.HiddenAds`, `reports_test.dart`, `messaging_test.dart` |
| 16 | Data requests by e-mail; link for suspended members | Steps written (draft) and link built 2026-12-27; tests passed (.NET 1,217, portal 117 unit and 101 browser, website 60 unit and 91 browser); committed (`5482959`), server update not confirmed; real e-mail not tried; Myanmar texts of link, e-mail, page and reply 4 approved by the owner the same day; replies 1 to 3 not confirmed yet. The 1,221 noted earlier that day counted some tests twice | K-169, K-203, K-204, ADR-0032, `DATA_REQUESTS.md`, `AdminApiTests.DataLinks`, `MailTests` |
| 17 | App look, step 1 of 4: room cards and results page | Built 2026-12-27, app tests passed (773 + 14 skipped); **not tried on a phone, not in the app from Google Play** (build 10); four new Myanmar texts not yet confirmed by the owner. Owner went on to step 2 the same day | `listing_card.dart`, `search_page.dart`, `saved_test.dart`, `search_screens_test.dart` |
| 18 | App look, step 2 of 4: home page and one page for choosing a place | Built 2026-12-27, app tests passed (785 + 14 skipped); **not tried on a phone, not in the app from Google Play** (build 10); 14 new Myanmar texts not yet confirmed by the owner. Owner went on to step 3 the same day | `home_page.dart`, `place_page.dart`, `recent_searches.dart`, `home_test.dart` |
| 19 | App look, step 3 of 4: filter groups and MRT stations by line | Built 2026-12-27, app tests passed (789 + 14 skipped); needs no server update (`/transit/directory` is there since Phase 19); **not tried on a phone, not in the app from Google Play** (build 10); 5 new Myanmar texts not yet confirmed by the owner. Owner went on to step 4 the same day | `filters_page.dart`, `station_picker_page.dart`, `search_screens_test.dart` |
| 20 | App look, step 4 of 4: room page and empty pages | Built 2026-12-27, app tests passed (793 + 14 skipped); store screenshots renewed; **not tried on a phone, not in the app from Google Play** (build 10, after Google approved build 9); page, drawings and the 3 new Myanmar texts confirmed by the owner 2026-12-27 | `listing_detail_page.dart`, `key_facts.dart`, `long_text.dart`, `empty_picture.dart`, `golden_test.dart` |
| 21 | App remembers language and appearance (K-59) | Built 2026-12-27, app tests passed (798 + 14 skipped); read before the first page, at most 2 seconds; kept at sign-out; **not tried on a phone**; goes out with build 10 | `app_settings_store.dart`, `app_settings_store_test.dart` |
| 22 | Phone notifications with details and picture (FR-NTF-01) | Built 2026-12-29; .NET tests, website 84 unit and 118 browser tests passed; look tried on the emulator without Google; on the server since 2026-12-29 (`c5d8736`); texts approved by the owner the same day; a real push with a picture on the phones not reported yet | `PushTemplates.cs`, `PushDispatcher.cs`, `NotificationListingDirectory.cs` |
| 22 | Update message in the app: notice, and page for versions too old | Built 2026-12-29; .NET (all parts), app 410 + 453 tests and 21 new ones among them passed, script test passed; tried on the emulator against a stand-in server, both languages, "Update" opened Google Play there; server part online since 2026-12-29 (`3c1eb55`), not in a build for phones (needs build 20); texts confirmed by the owner the same day | `AppVersionTests`, `app_update_test.dart`, `app-version-test.sh`, K-210 |
| 22 | Website: own banner for posting a room | Built 2026-12-30; 104 unit and 151 browser tests passed; texts approved by the owner 2026-12-30; **on the server since 2026-12-30** (`3d54e3d`) | `PostBanner.tsx`, `banner.spec.ts` |
| 22 | Website feedback form with screenshot, staff page, erased after 180 days (K-215) | Built 2026-12-30; server 436 integration and all unit projects, website 104 unit and 137 browser, portal 120 unit and 110 browser tests and the synthetic backup drill passed; website and API tested separately, not yet together with a real upload; texts approved by the owner 2026-12-30; **on the server since 2026-12-30** (`3d54e3d`) | `Feedback.cs`, `FeedbackService.cs`, `FeedbackEndpoints.cs`, migration `Feedback`, `FeedbackForm.tsx`, portal `feedback` pages |
| 22 | WhatsApp numbers confirmed by a message to us, WhatsApp button in ads (ADR-0033) | Built 2026-12-30; server 433 integration and all unit projects, app 412 + 472, website 103 unit and 127 browser tests passed, WhatsApp with a simulated Meta; emulator test (without WhatsApp) passed; **not tried with a real WhatsApp number (K-214), switched off, on the server since 2026-12-30** (`3d54e3d`). Needs the owner's Meta account and number | `WhatsAppChecks.cs`, `WhatsAppReplies.cs`, `WhatsAppEndpoints.cs`, `whatsapp_check.dart`, `listing_detail_page.dart`; `docs/operations/WHATSAPP_SETUP.md` |
| 22 | Website header and search like the app | Built 2026-12-30; 103 unit and 127 browser tests passed; looked at on phone and computer sizes, light and dark; **on the server since 2026-12-30** (`3d54e3d`) (the owner wants one server update after all optimizations) | `SearchBar.tsx`, `SearchForm.tsx`, `src/lib/place.ts`, `globals.css`, `src/app/images` |
| 22 | Chat actions: reply, copy, reactions, edit (15 minutes), delete for me and for everyone | Built 2026-12-30; server tests 430 integration and all unit projects, app 880, emulator test with the real services and the backup drill passed; **on the server since 2026-12-30** (`3d54e3d`). Buttons come with app version 20 | `MessagingService.cs`, migrations `MessageActions`, `MessageEditing`, `message_actions.dart`, `thread_page.dart`; API_DESIGN §15, ADR-0017 |
| 22 | End of ads by move-in date, question "still available?", page for ended ads (K-213) | Built 2026-12-30; all .NET parts, app 412 + 460, website 88 unit and 126 browser tests passed; looked at in both languages (drawn by the tests); emulator test passed; texts approved by the owner; **on the server since 2026-12-30** (`477fd39`, GitHub checks passed, live pages looked at; app part from build 20) | `Listing.EndOf`, `AskAvailabilityIfDue`, Listing migration `AvailabilityCheck`, `_Question` (app), `EndedListing.tsx` |
| 22 | HDB room ads pass when the owner lives elsewhere (K-212); room titles without the flat type | Built 2026-12-30; all .NET parts and app 412 + 456 tests passed; texts approved by the owner; emulator test passed; **on the server since 2026-12-30** (texts and title from build 20) | `ListingCompliance.CheckHdb`, `DescriptionTemplate` |
| 22 | Load test for the server (K-184) | Built 2026-12-30; full trial on the development computer with 2 processors and the three safety stops tried; **on the server 2026-12-30: quick up to 200 visitors at once** with 5,000 ads; two website copies and cheaper pages on the server since 2026-12-30; load test not repeated with them | `infrastructure/server/load-test.sh`, `PHASE_22_LIVE_SERVER.md` |
| 22 | Help, safety and contact page on the website, link in the app | Built 2026-12-29; website 85 unit and 125 browser tests, app 411 + 456 tests passed; looked at in both languages; texts approved by the owner; **on the server since 2026-12-29**, both pages checked live | `/{lang}/help`, `apps/web/src/i18n/help.ts`, `ShareLinks.help` |
| 22 | The chat in the app is offered on every room ad (K-211) | Built 2026-12-29; all .NET parts and app 411 + 456 tests passed; page looked at in both languages (drawn by the tests); emulator test passed; texts approved by the owner; **on the server since 2026-12-29** | `Listing.SetContactChannels`, Listing migration `ChatAlwaysOffered` |
| 22 | The chat in the app is offered on every room request (K-211) | Built 2026-12-29; all .NET parts and app 411 + 456 tests passed; form looked at in both languages (drawn by the tests); emulator test passed; text approved by the owner; **on the server since 2026-12-29** | `WantedAd.WithChat`, Wanted migration `WantedChatAlwaysOffered`, `ContactChannelsPicker` |
| 22 | Honest contact badge (K-79): only for a contact confirmed with a code, shown and offered by the ad | Built 2026-12-29; .NET (all parts), app 410 + 456 tests, website 84 unit and 119 browser tests, portal 120 + 104 and the emulator test passed; pages looked at in both languages (drawn by the tests); texts approved by the owner; on the server since 2026-12-29 (`0c97b2c`) | `AdvertiserService.VisibleContacts`, Search migration `ContactChannels`; no ad has the badge until codes can be sent (D-09); K-211 found |
| 22 | Fewer rights for the account service at Keycloak; limit on copying ads (K-54, K-141, K-87) | Built 2026-12-29; .NET tests passed (Core integration 186 + 95 + 143, all unit projects), among them the real scripts against a real Keycloak and a list of refused actions; portal 120 unit and 104 browser tests passed; on the server since 2026-12-29 (`3c1eb55`); live: 24 quick sitemap requests, the last ones refused with 429, ad pages went on; `limit-account-admin.sh` ran there the same day ("Done", reported by the owner) | `limit-account-admin.sh`, `add-staff.sh`, `remove-staff.sh`, `KeycloakTests`, `ListingApiTests`, `SearchApiTests` |
| 22 | Daily limit on address lookups for all members (K-25, K-156, K-198) | Built 2026-12-27; .NET tests passed (1,218), alert script 46 checks passed, alert query tried on the local database; on the server since 2026-12-27 (`6db476f`, all GitHub checks passed); a new postal code in the app not reported as tried yet | `OneMapAddressSource.cs`, `AddressLookupTests.cs`, `check-server.sh` |
| 22 | Ready for testers: store pictures renewed, list of what testers try | 2026-12-28: 8 pictures per language made again (new search bar text, tab "Postal code"), not uploaded; the owner read the Myanmar list and changed point 8; build 18 has "Light theme" and "Dark theme" in the Myanmar app (app tests: 408 and 427 passed, two reference pictures renewed), tried on the emulator | `docs/store/google-play/screenshots`, `docs/store/TESTER_CHECKLIST.md` |
| 22 | App test on an emulator against the real services (K-185) | Built 2026-12-27; passed on the `Pixel_10a` emulator; 2026-12-28: search near a postal code added, passed with the code of build 17 (debug build) | `scripts/e2e/run.mjs`, `apps/mobile/integration_test/app_test.dart` |
| 22 | More search filters in the app (K-71) | Built 2026-12-27; app tests and the emulator test passed; not tried on a phone; the owner confirmed the three new Myanmar texts 2026-12-27 | `filters_page.dart`, `search_filter.dart` |
| 22 | The same filters and an area choice on the website (K-71) | Built 2026-12-27; unit and browser tests passed; on the server since 2026-12-27 (`644299d`), checked from outside: all filters and the areas are there and the results change with them; the owner confirmed the Myanmar text of `formAreaWhole` 2026-12-27 | `SearchForm.tsx`, `MoreFilters.tsx`, `search-params.ts` |
| 22 | Swipe through a room's photos on the cards on the website | Built 2026-12-28; 65 unit and 99 browser tests passed (one without JavaScript); tried with the live ads by touch gesture and mouse; on the server since 2026-12-28 (`9ebe693`, GitHub checks passed), checked from outside | `PhotoStrip.tsx`, `ListingCard.tsx`, `Photos.tsx`, `photos.ts`; ad page too since 2026-12-28 (`dde1d66`, on the server) |
| 22 | Limit in front of the website, with a page to wait on (K-85) | Built 2026-12-28; website tests passed (81 unit, 116 browser; the new browser tests three times in a row); wait page looked at as a picture in both languages; Myanmar text confirmed by the owner 2026-12-28; on the server since 2026-12-28 (`d3f6802`, all 3 GitHub checks passed). Live check: 140 quick page requests with made-up addresses in the header: 120 answered, 20 refused; wait page in both languages; robots.txt, background requests and the app API went on; pages opened again after a minute | `limit.ts`, `proxy.ts`, `limit.test.ts`, `limit.spec.ts`, `docker-compose.yml` |
| 22 | Request limits per website visitor (K-85) | Built 2026-12-28; tests passed (.NET 1,246, website 70 unit and 113 browser, the browser tests three times in a row); committed 2026-12-28, on the server the same day; live check: 60 station pages on the website, then the API refused the same address after 57 direct calls (limit 120), so both count for one visitor; two real visitors at once not tried | `visitor.ts`, `api.ts`, `docker-compose.yml`, `visitor.spec.ts`, `GatewayRoutingTests.cs` |
| 22 | Address of landed houses, shophouses and "Other property" hidden (K-33) | Built 2026-12-28; tests passed (.NET 1,243, app 819 + 16 reference pictures, website 67 unit and 109 browser); committed 2026-12-28, on the server the same day (all 5 live ads answer with the new field; none is a landed house or shophouse, so the hiding itself is seen in tests only); changed Myanmar text in the ad form confirmed by the owner 2026-12-28 | `Property.cs` (`MayBeSingleHome`), `ListingService.cs`, `ListingApiTests.cs`, `listing_detail_page.dart` |
| 22 | Search near a postal code in app and website (K-71, FR-SRCH-01) | Built 2026-12-28; tests passed (.NET 1,238, app 818 + 16 reference pictures renewed, website 67 unit and 108 browser); pages looked at as pictures in both languages, not tried on a phone; committed 2026-12-28, on the server the same day (live website, both languages: search near 018956 and an unknown code answered as expected); in app build 17 (2026-12-28), tried on the emulator with live data; new Myanmar texts confirmed by the owner 2026-12-28 | `LocationService.cs`, `SqlSearchReadModel.cs`, `postal_picker.dart`, `SearchForm.tsx` |
| 22 | Registrations nobody confirmed are deleted after 7 days (K-206) | Built 2026-12-28; tests passed (.NET 1,231, two of them against a real Keycloak; website 65 unit and 100 browser); on the server since 2026-12-28 (`21c8d60`; core healthy, privacy row online in both languages); first clean-up run not seen yet; GitHub checks were still waiting; Myanmar text of the new privacy row confirmed by the owner 2026-12-28 | `UnconfirmedAccountCleanup.cs`, `KeycloakIdentityAdmin.cs`, `ProfileModule.cs`, `privacy.ts` |
| 22 | Sign in with Google, our side (K-49, FR-ACC-02) | Built 2026-12-28; switched on on the server the same day (`44d2c6f`, GitHub checks passed); button and way to Google checked from outside. 24 Keycloak tests passed (3 new, with a second realm in Google's place); switch-on script tried on a Keycloak with the server's older settings; website 65 unit and 100 browser tests passed. **Signing in with a real Google account not tried yet**, and only for the test users listed at Google until the owner publishes it there; Myanmar texts confirmed by the owner 2026-12-28 | `google-sign-in.sh`, `shweeain-realm.json`, `KeycloakTests.cs`, `privacy.ts` |
| 22 | Sign-in pages in the look of the app | Built 2026-12-28, look approved by the owner; looked at in a trial Keycloak 26.8.4 (sign-in, wrong password, register, reset, new password, staff code, sign-out; English and Myanmar, light and dark, 320 to 760 wide); 21 Keycloak tests passed; accessibility check clean except one label of Keycloak's own staff page; live on the server since 2026-12-28 (looked at in both languages); signing in on a phone with it not confirmed yet; GitHub checks of `1b991fc` passed | `infrastructure/keycloak-themes/shweeain/login` |
| 22 | "No photo available" for ads without photos (app and website) | Built 2026-12-28; tests passed (app 828 + 16 reference pictures renewed, website 65 unit and 100 browser); in app build 16; live on the website since 2026-12-28, checked in both languages; GitHub checks of `c7ec742` passed; Myanmar text confirmed by the owner 2026-12-28 | `listing_photo.dart` (`NoPhoto`), website `NoPhoto.tsx` |
| 22 | Staff remove one photo from an ad (K-205) | Built 2026-12-28; tests passed (.NET 1,222, portal 120 unit and 104 browser, app 828 + 16 skipped); server updated by the owner 2026-12-28 (core healthy, portal answers; GitHub checks of `676f7c6` passed); the owner removed the photos of four live ads with the button, gone from the ads and the search; the notice on a phone not checked yet; Myanmar texts confirmed by the owner 2026-12-28 | `ModerationEndpoints.cs`, `Listing.cs`, portal `listings/[id]/photos/[photoId]` |
| 22 | "Blocked people" page in the app: see and undo blocks (K-134) | Built 2026-12-28; tests passed (.NET 1,219, app 828 + 16 skipped); page looked at in both languages in test pictures only; on the server since 2026-12-28 (`387a2a6`; only `core` was renewed); **not tried on a phone**; Myanmar texts confirmed by the owner 2026-12-28 | `blocked_people_page.dart`, `blocks.dart`, `ProfileEndpoints.cs`, `blocked_people_test.dart` |
| 22 | Room links to the website open in the Android app | Built 2026-12-28; app tests 814 passed + 16 skipped; build 13 tried on the emulator; fingerprints on the server, verified by Android on the emulator; tried by the owner on a phone (2026-12-28: "links work") | `LinkActivity.kt`, `link_opener.dart`, `link_source.dart` |
| 22 | Large photos with zoom on the room page in the app | Built 2026-12-28; app tests 810 passed + 16 skipped; build 12 tried on the emulator with a live ad and by the owner on a phone (2026-12-28: "photos work") | `photo_viewer.dart`, `listing_detail_page.dart` |
| 22 | Pinned chats and starred messages in the app | Built 2026-12-30; all .NET tests, app 891 passed + 16 skipped, emulator test (does not touch pins or stars) passed; looked at in both languages, light and dark, in test pictures; on the server since 2026-12-31 (`6efe43d`), in app version 22, works on the phone (owner, 2026-12-31), texts approved by the owner 2026-12-31 |
| 22 | Search filter "For gender" and "Male only" / "Female only" on room cards, app and website | Built 2026-12-31. All .NET tests, app 895 passed + 16 skipped, website 108 + 156; and the emulator test (does not use the filter) passed. Texts approved by the owner the same day. On the server since 2026-12-31 (`45b8607`, index rebuilt; filter tried live on the website address and with app version 23 on the emulator; GitHub checks passed), works on the owner's phones (version 23, 2026-12-31) |
| 22 | Cover photo in chat notifications, picture fields for the iPhone | Built 2026-12-31; server 450 integration tests and all module suites, website 108 + 156 passed. On the server since 2026-12-31 (`443bf47`, `web` and `core`; no migration; GitHub checks passed; photo address checked live), not yet seen on a phone; iPhone needs an extension in the app | `NotificationTests`, `MyListingApiTests`, `pages.spec` |
| 22 | iPhone branch combined with the Android branch | Merged on the PC 2026-12-31 (`feature/phase-22-ios` at `253c525`). App 926 passed + 16 skipped with all pictures unchanged, website 108 + 156 passed; the emulator test passed | shared changes: `loading.dart`, `above_keyboard.dart`, `large_text.dart`, `typography.dart`, `firebase_push_source.dart` |
| 22 | Phone notifications show the beginning of a chat message, with a switch to turn it off | Built 2026-12-31. All .NET tests, app 895 passed + 16 skipped, website 108 + 156 passed; the emulator test (does not cover notifications) passed. Texts approved by the owner. On the server since 2026-12-31 (`c0439ac`); message text and switch work on the owner's phones (version 24) | `PushDispatcher`, `PushTemplates`, `MessagingService.NewestUnreadAsync`, migration `MessageTextInPushes`, `inbox_page.dart`; ADR-0017, T-82 |
| 22 | "For gender" (Male, Female, Both) in Post, on the ad page, the website and the portal; terms of use version 2 | Built 2026-12-31 at the owner's wish, before the lawyer's answer (C-12, K-216). All .NET tests, app 894 passed + 16 skipped, website 108 + 155, portal 120 + 110 and the emulator test passed. On the server since 2026-12-31 (`6efe43d`; live pages looked at, all 8 GitHub checks passed), in app version 22, works on the phone (owner, 2026-12-31), texts and terms wording approved by the owner 2026-12-31 |
| 22 | Sign in with Apple (K-49) | Built 2026-12-30; all 39 sign-in tests passed (11 of them new, with a stand-in for Apple), website 108 unit and 154 browser tests passed; button looked at in both languages and dark; texts approved by the owner 2026-12-30; **on the test server and switched on 2026-12-30; the owner signed in with a real Apple account.** Not tried: a hidden address, e-mail through Apple's relay, an iPhone app |
| 22 | English pages without the Myanmar font | Built 2026-12-30; website 108 unit and 154 browser tests passed; the word was compared with the browser's own text; page 5 KB larger, font of 165 KB saved; on the server since 2026-12-30, measured there: English pages load no font |
| 22 | Smaller photos on the website's room cards | Built 2026-12-30; website 108 unit and 152 browser tests passed; photos of the search page 356 → 175 KB, home page 297 → 151 KB (new version on the own PC with the live rooms); on the server since 2026-12-30, measured there: search page 171 KB, home page 147 KB; a photo took 0.2-0.8 s the first time and under 0.1 s after that (one visitor, from outside) |
| 22 | Typing with the phone held sideways; iPhone branch merged (`6df4d7f`) | Built 2026-12-31; app 960 + 16 skipped, picture tests included; server 458 integration tests and 15 module suites, website 108 unit and 156 browser tests, portal 120 unit and 110 browser tests and the emulator test passed; looked at on the Android emulator (place search, filters), a chat only in a test; version 27 works on both of the owner's phones (2026-12-31) | `page_scaffold.dart`, `above_keyboard.dart`, `thread_page.dart` |
| 22 | "For gender" filter directly below the room type (open from the start in the app) | Built 2027-01-01; 960 app tests, 108 website unit and 156 browser tests passed; on the server since 2027-01-01 (`ddfa0f4`) and in app version 28 | `filters_page.dart`, `MoreFilters.tsx` |
| 22 | Couples, air-con use and floor in room ads; search filter "Couples welcome" (K-207) | Built 2027-01-01, texts approved by the owner; server 463 integration tests and 15 module suites, app 967 passed + 16 skipped, website 108 unit and 157 browser tests, portal 120 unit and 110 browser tests and the emulator test (does not answer the new questions) passed; on the server since 2027-01-01 (`ddfa0f4`, index rebuilt, live pages and GitHub checks fine); app version 28 built, filter tried on the emulator against the live server, not tried on a real phone yet | `RentalOffer.cs`, `wizard_page.dart`, `filters_page.dart`, `MoreFilters.tsx` |
| 22 | Website: several stations and areas at once (K-71) | Built 2027-01-01; 107 unit and 157 browser tests passed; on the server since 2027-01-01 (`1db096b`) | `SearchForm.tsx`, `SearchBar.tsx`, `place.ts` |
| 22 | Search quicker with many visitors (K-184) | Built 2027-01-01; 463 integration tests and 15 module suites passed; 800 visitors at once with 100,000 ads: 150 ms instead of 714 ms on the development computer; on the server since 2027-01-01 (`1db096b`), not measured there | `SqlSearchReadModel.cs`, `SearchModule.cs`, `PHASE_22_LIVE_SERVER.md` |
| 22 | Reports: more urgent reasons, "Danger or threat", 48 hours for the rest (D-15) | Built 2027-01-01; server tests as above, app 967 passed and 16 skipped, portal 120 unit and 110 browser tests passed; on the server since 2027-01-01 (`1db096b`); app version 29 works on both of the owner's Android phones (owner, 2027-01-02) | `Administration.cs`, `report_sheet.dart`, `thread_page.dart` |
| 22 | Security check of everything since Phase 21, with fixes (T-115 to T-118, K-220); setting `SEARCH_ENGINES` for the launch day | Built 2027-01-02; 465 integration tests and 15 module suites, website 109 unit and 158 browser tests, portal 120 unit and 110 browser tests passed; Caddyfile valid; on the server since 2027-01-02 (`394e49a`), app unchanged | `ClientAddress.cs`, `preview.ts`, `next.config.ts`, `Caddyfile` |
| 22 | App: map on each ad and map of the results, OneMap (K-66, ADR-0034) | Built 2027-01-02; all .NET suites, website 113 unit and 159 browser tests, app 425 + 595 tests passed; emulator test passed (map step included); needs the server update, then version 33; not tried on a phone; OneMap's written answer open (K-227) | `place_map.dart`, `results_map_page.dart`, `map_config.dart`, `SqlSearchReadModel.cs` |
| 22 | Website: similar rooms, station on a map; portal: delete feedback, fields for the days of ads (K-213, K-215) | Built 2027-01-02; 478 integration tests and 15 other server suites, website 113 unit and 159 browser, portal 121 unit and 114 browser tests passed; needs a server update with migration `AdRuleDays`; texts approved by the owner | `SimilarRooms.tsx`, `similar.ts`, `AdRules.cs`, `FeedbackService.cs` |
| 22 | App: suggested answers in the chat; what the ad says under a ready-made question (K-226) | Built 2027-01-02; app 998 passed and 16 skipped; no server change; texts approved by the owner; comes with version 32 | `reply_suggestions.dart`, `thread_page.dart` |
| 22 | App: photos two at a time with "Try again"; similar rooms under an ad; nearest station on a map; last rooms without internet (K-224, K-225) | Built 2027-01-02; app 991 passed and 16 skipped; tried in a release build on the emulator; no server change; texts approved by the owner; comes with version 31 | `post_state.dart`, `listing_detail_page.dart`, `room_store.dart` |
| 22 | Errors of the app reported to our server; nearest MRT on every ad page; an ad opens at once; photos kept on the phone for 3 days (K-223, K-224, T-119) | Built 2027-01-02; 473 integration tests and 15 module suites, app 980 passed and 16 skipped, website 109 unit and 158 browser tests, portal 120 unit and 113 browser tests passed; tried in a release build on the emulator; on the server since 2027-01-02 (`db1b629`); app version 30 works on both of the owner's Android phones (owner, 2027-01-02) | `AppErrorService.cs`, `error_reporter.dart`, `photo_store.dart`, `NearestStation.tsx` |
| 22 | Ads and room requests with a likely name of a person wait for a moderator (`name_in_text`, K-89, K-222) | Built 2027-01-02; 466 integration tests and 15 module suites, app 967 passed and 16 skipped; no false hit in the 2,158 texts of the app; on the server since 2027-01-02 (`db1b629`); the app's own words for it come with version 30 |
| 22 | App Store: preparation for sending | Draft 2027-01-01; nothing sent to Apple | `docs/store/app-store/SUBMISSION.md` |
| 22 | Launch plan and ready-made support replies | Approved by the owner 2027-01-01; names of buttons compared with the app; nothing of the plan carried out, Phase 23 not started | `docs/operations/LAUNCH_PLAN.md`, `docs/operations/SUPPORT_REPLIES.md` |
| 22 | E-mail to staff when ads, requests, reports, appeals or website messages wait in the portal (K-219) | Built 2027-01-01, texts approved by the owner; server 460 integration tests and 15 module suites passed; first real e-mail arrived the same day; on the server since 2027-01-01 (`6ac9985`, services healthy, GitHub checks passed) | `StaffNoticeService.cs`, `Core.Api/Mail/StaffNoticeMail.cs` |
| 22 | E-mails when account deletion is asked for and done | Built 2026-12-31, texts approved by the owner; integration tests 463 and 15 module suites, app 937 + 16 skipped, website 108 unit and 156 browser tests passed; not sent through the real mail service yet; on the server since 2026-12-31 (pages checked, GitHub checks passed) (K-218) | `Core.Api/Mail/DeletionMail.cs` |
| 22 | Filter for offensive content; iPhone branch merged | Built 2026-12-31; integration tests 462 and 15 module suites, app 937 + 16 skipped with picture tests, website 108 unit and 156 browser tests passed; merged app looked at sideways on the emulator (home, room, account, signed out); words and texts approved by the owner 2026-12-31; on the server since 2026-12-31 (pages checked) (K-217) | `Core.Api/Moderation/OffensiveWords.cs` |
| 22 | Apple parts: end the Apple sign-in with the account, button, iPhone room links, iPhone update message | Built 2026-12-31; integration tests 460 and 15 module suites, app 927 + 16 skipped, website 108 unit and 156 browser tests passed; the end of the sign-in only against a stand-in for Apple; texts and button approved by the owner 2026-12-31; on the server since 2026-12-31 (pages checked); Apple's logo open (K-49) | `keycloak-providers/end-apple-sign-in`, `app-links.ts`, `AppVersionEndpoints.cs`, `app-version.sh` |
| 22 | "18h ago" after the listing date (app and website) | Built 2026-12-30; app tests 887 passed + 16 skipped, website 105 unit and 152 browser tests passed; website on the server since 2026-12-30; in app version 21 (emulator test passed 2026-12-30), **not tried on phones yet**; texts approved by the owner 2026-12-30 |
| 22 | Ready-made first questions in the app's chat; website header inside the content width | Built 2026-12-30; app tests 886 passed + 16 skipped, website 104 unit and 151 browser tests passed; looked at in both languages, dark and with double text size; header on the server since 2026-12-30, questions in app version 21, **not tried on phones yet**; texts and header approved by the owner 2026-12-30 |
| 22 | Text position (Roboto in the app) and header picture on the home page | Built 2026-12-27 after the owner's trial of build 10 ("trial works"); app tests 803 passed + 14 skipped, all reference pictures redrawn with the phone's real font; build 11 looked at on the emulator, not tried on a phone | `typography.dart`, `pubspec.yaml`, `home_banner.dart` |
| 22 | Swipe through a room's photos on the cards in the app | Built 2026-12-27; tests passed (.NET 1,218, app 802 + 14 skipped, emulator test with a real swipe between two photos); on the server since 2026-12-27 (`9a03243`, GitHub checks passed), all live ads carry their photo lists and every photo answers; in the trial of build 10 (owner 2026-12-27: "trial works"); reaches testers with the next Google Play build. Server: migration `ListingPhotoIds`, then `rebuild-search-index` once | `listing_card.dart`, `search_screens_test.dart`, `SearchApiRoleTests` |

## Phase 18 checklist: AI Advertisement Assistant (ADR-0027, FR-AI-01, FR-AI-02)

Owner decisions (2026-12-25, D-10): Claude, model Opus 5.6, off until the owner adds a key; US$5 a month, 5 requests a day per member, both changeable in the portal; room ads only.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Server: write, translate, make easier to read; allow-list of what is sent; checks on the answer; daily limit and monthly budget | Done | `ShweEain.Ai.Tests` (31), `AdminApiTests.Ai`, architecture test |
| 2 | Claude adapter | Built, **not tried against the real service** | `ClaudeTextProviderTests` against a fake HTTP answer; no key, no paid call |
| 3 | Data export, account deletion, erasure after 90 days | Done | `AdminApiTests.Ai` |
| 4 | Portal: on/off, budget, requests a day, this month's cost | Done | `settings.spec.ts`, `ad-rules.test.ts`; not tried signed in against the real services |
| 5 | App: AI card with notice and review, list of unanswered questions (without AI), both languages | Done | `post_test.dart`, accessibility tests |
| 6 | Tests | Done | .NET 1,172 (357 integration), coverage ≥ 80 % per required project; portal 117 unit and 93 browser; app 722. Backup drill with synthetic data passed. Website unchanged, not rerun |
| 7 | Try it in the app with sample texts (A-53) | Done | 2026-12-25, Android emulator, real local services, `Ai:Provider=Sample`, by Claude Code: asked, checked and took over a text; one record with tokens and cost and without text |
| 8 | Add a key and judge real texts in both languages | **Open** | Owner; first C-06 and C-08 |
| 9 | Review the new Myanmar texts (D-20) | **Open** | Owner |
| 10 | Owner approval | Done | 2026-12-25 |

## Areas checklist (K-114, K-71, FR-WNT-01, FR-SRCH-01)

Owner decisions (2026-12-25): a room matches near a chosen station or in a chosen area; also in the app's room search; regions and towns only; at most 5 in one ad.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Search: public list of regions and towns (the area filter itself is from Phase 08) | Done | `SearchApiTests` |
| 2 | Room Wanted: stored, checked, shown, exported, matched with the listing's town and region | Done | `WantedMatcherTests`, `WantedEventsTests`, `WantedApiTests` |
| 3 | App: area picker in the search and in the request form, both languages | Done | `search_screens_test`, `search_data_test`, `wanted_test`, accessibility and golden tests |
| 4 | Portal: shown to moderators | Done | `bulk.spec.ts` |
| 5 | Tests | Done | .NET 1,125 (342 integration), coverage ≥ 80 % per required project; portal 115 unit and 92 browser; app 701; website 57 unit and 72 browser; backup drill with synthetic data passed |
| 6 | Try it in the app (A-52) | Done | 2026-12-25, Android emulator, real local services, done by Claude Code at the owner's request: station (2 rooms) or region (1 room) gave 3 rooms; a request saved with a region and a town shows both and kept its amenities; "Find rooms like this" searched with both areas |
| 7 | Review the new Myanmar texts (D-20) | **Open** | Owner |

## Amenities in Room Wanted ads checklist (K-114, FR-WNT-01)

Owner decisions (2026-12-25): a ticked amenity is nice to have and never leaves a room out; at most 10 for each ad.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Server: stored, checked against the amenity list, shown, exported; not in the search filter | Done | `WantedAdTests`, `WantedEventsTests`, `WantedApiTests` |
| 2 | App: tick them in the form, see them on the request, both languages | Done | `wanted_test.dart`, accessibility tests |
| 3 | Portal: shown to moderators | Done | `bulk.spec.ts` |
| 4 | Tests | Done | .NET 1,122 (341 integration), coverage ≥ 80 % per required project; portal 115 unit and 92 browser; app 690; website 57 unit and 72 browser; backup drill with synthetic data passed. |
| 5 | Try it in the app (A-51) | Done | 2026-12-25, Android emulator, real local services, done by Claude Code at the owner's request: a request with 3 amenities was saved with them and shows their names; the search copy has no amenity filter; "Find rooms like this" ran with price and date only |
| 6 | Owner approval | Done | Approved 2026-12-25 |

## Phase 20 follow-up checklist: bulk actions (K-144, ADR-0026)

Owner decisions (2026-12-25): review queues only; reject only; same people as single decisions; at most 20 at a time.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Rejecting several listings or Room Wanted ads on the server | Done | `AdminApiTests` (bulk), 4 tests |
| 2 | Portal: tick boxes, confirmation page, result | Done | `bulk.spec.ts`, `bulk.test.ts`, axe and 320 px tests |
| 3 | Tests | Done | .NET 1,119 (340 integration), coverage ≥ 80 % per required project; portal 115 unit and 91 browser; app 689; website 57 unit and 72 browser; backup drill with synthetic data passed. Not tried signed in against the real services |
| 4 | Try it in the portal (A-50) | Done | 2026-12-25, real local services, done by Claude Code at the owner's request with synthetic requests: two Room Wanted ads rejected together, one audit entry and one notice for each, "Not approved" in the app; with one deleted in between, the other was still rejected and the portal said so. The listing queue was not tried (same code) |
| 5 | Owner approval | Done | 2026-12-25 |

## Phase 20 follow-up checklist: appeals (K-144, ADR-0025)

Owner decisions (2026-12-25): removed ads in the app, suspensions by e-mail; a different person decides; 30 days, once for each decision.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Appeals on the server: rules, table, member and staff endpoints, notices, export, retention | Done | `AppealTests`, `AdminApiTests` (appeals), `ListingDomainTests`, `WantedAdTests` |
| 2 | Portal: list, decision, record an e-mail, dashboard | Done | `appeals.spec.ts`, axe and 320 px tests |
| 3 | App: reason, request and result, in both languages | Done | `appeals_test.dart`, accessibility tests of both screens |
| 4 | Address for suspended people on the sign-in page | Done, no address set | `KeycloakTests`; the owner has to choose the address |
| 5 | Tests | Done | .NET 1,115 (336 integration), coverage ≥ 80 % per required project; portal 113 unit and 83 browser; app 689; website 57 unit and 72 browser; backup drill with synthetic data passed. Not tried signed in against the real services |
| 6 | Try it with two staff accounts (A-49) | Done for ads | 2026-12-25, real local services, done by Claude Code at the owner's request with synthetic requests: appeal sent in the app, listed in the portal, and refused to the moderator who had removed the ad. a second moderator accepted it: the ad came back hidden with its old end date, the member was told and showed it again. A second appeal was declined by the first moderator: the ad stays removed and the member was told. Not tried: appeal by e-mail after a suspension |
| 7 | Owner approval | Done | 2026-12-25 |

## Amenities on the website checklist (K-188)

Same rules as in the app: a room must state every chosen amenity; what is not ticked is "Not stated", never "no".

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Amenities on the ad page, by group, in both languages | Done | `pages.spec.ts` |
| 2 | Filter on the search page, kept in the URL and on the next pages; works without JavaScript | Done | `pages.spec.ts`, `search-params.test.ts` |
| 3 | Tests | Done | Website 57 unit and 72 browser (axe, small screens and double text size included); with the real local services the filter found the same 3 of 6 ads as Search.Api. Server, app and portal unchanged, not rerun |
| 4 | Owner approval | Done | 2026-12-25 |

## Phase 20 follow-up checklist: statistics page (K-144, ADR-0024)

Owner decisions (2026-12-25): stations, lines and areas only; ads and reports too; numbers below 10 hidden; admin and super admin; 13 months.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Anonymous daily counts in Search.Api, deleted after 13 months | Done | `SearchStatisticsTests`, `AdminApiTests` (statistics), `SearchApiRoleTests` |
| 2 | Ads, rentals and reports per day; one answer for the portal | Done | `AdminApiTests` (statistics), `StatisticsPeriodTests` |
| 3 | Portal page | Done | `statistics.spec.ts`, axe and 320 px tests |
| 4 | The website's MRT pages are not counted | Done | `pages.spec.ts` |
| 5 | Tests | Done | .NET 1,093 (329 integration), coverage ≥ 80 % per project; backup drill with synthetic data passed; portal 113 unit and 76 browser; website 56 unit and 64 browser. App unchanged, not rerun. In one of two full portal runs the accessibility check of `/listings` failed once; the rule was not recorded and it did not recur in 33 repeats |
| 6 | Try it in the portal (A-48) | Done | 2026-12-26, real local services, signed in by the owner, done by Claude Code: 18 searches, one area with 10, smaller numbers hidden, 6 room ads, 3 Room Wanted ads, no reports; all equal to the database for 7 days, 30 days and December. A month that is not offered is refused with an explanation. Not tried there: other staff and a stopped Search.Api (automated tests) |
| 7 | Owner approval | Done | 2026-12-25 |

## Phase 20 follow-up checklist: settings page (K-144, ADR-0023)

Owner decisions (2026-12-25): ad rules only, for room ads and Room Wanted ads; admin and super admin; review cannot be turned off in the portal.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Versions in `admin.ad_rules`, API, audit entry in the same transaction | Done | `AdminApiTests` (settings) |
| 2 | Rules apply without a restart; other instances follow; not ready before they are read | Done | `AdminApiTests`, `HealthTests` |
| 3 | Portal page | Done | `settings.spec.ts`, `ad-rules.test.ts`, axe and 320 px tests |
| 4 | App takes the photo limit from the server (K-96) | Done | App `post_test` |
| 5 | Tests | Done | .NET 1,074 (326 integration), coverage ≥ 80 % per project; backup drill with synthetic data passed; app 665; portal 113 unit and 71 browser. Website unchanged, not rerun |
| 6 | Try it in the portal (A-47) | Done | 2026-12-25, real local services, done by Claude Code at the owner's request with synthetic requests: Room Wanted ads set to 14 days and review of every ad; a new ad waited for review and then got 14 days, the ad already online kept its end date, the audit log showed old and new values; rules set back. Not tried: rules for room ads, another role |
| 7 | Owner approval | Done | 2026-12-25 |

## Amenities in the app checklist (K-67, K-94)

Owner decisions (2026-12-25): the app only (ad form, ad page, filter); optional; Myanmar names drafted here and reviewed by the owner.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Public amenity list | Done | `ListingApiTests`, `AdminApiTests` (hidden ones stay named) |
| 2 | Ad form step, ad page section, filter, saved searches | Done | App `amenities_test`, golden images, accessibility tests |
| 3 | Myanmar names (`reference-v3.json`) | Drafted, **owner review open** | 15 amenities, 3 groups |
| 4 | Tests | Done | .NET 1048/1048 (313 integration); app 664; portal 108 unit and 66 browser. synthetic backup drill passed with `reference-v3`. Website unchanged, not rerun |
| 5 | Try it on a device (A-46) | Partly done | Emulator with the real local services, 2026-12-25: filter (air conditioning and Wi-Fi: 3 of 6 ads, as in the database) and ad page. **Open:** the ad form step while signed in (owner) |
| 6 | Owner approval | **Approved 2026-12-25** | |

## Phase 20 follow-up checklist: master data editing (K-144)

Owner scope decisions (2026-12-25): MRT, areas and amenities now; settings, statistics and appeals later. Admin and super admin change, the others look. Design: ADR-0022.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Admin API for stations, lines, areas and amenities, with conflicts, checks and audit log | Done | `MasterDataEndpoints`, `LocationEditor`, `AmenityEditor`; `AdminApiTests` (master data) |
| 2 | Edits reach search in the right order; imports do not silently undo them | Done | Same tests, with the real search event processor |
| 3 | Narrow database rights | Done | Migrations `PortalEditing`; `SchemaAndRoleTests`, `AdminApiTests` |
| 4 | Portal pages, read-only for moderators and support | Done | `master-data.spec.ts`, `master-data.test.ts`, axe and 320 px checks |
| 5 | Tests | Done | .NET 1046/1046 (311 integration); portal 108 unit and 66 browser. App and website unchanged, not rerun |
| 6 | Try it in the real portal with a real sign-in | Done 2026-12-25 | Owner added a Myanmar station name (A-44); it is in the audit log and in the local search data |
| 7 | Owner approval | Done | Approved in chat 2026-12-25 |

## Phase 21 checklist: quality

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Whole journeys through gateway, Core.Api, Search.Api, Search.Indexer, database and broker | Done | `JourneyTests`: posting, review, search, alert, chat, report, removal; room request, suspension and return |
| 2 | Coverage of Domain and Search projects at least 80 % (NFR-MNT-01), checked in CI | Done; CI not run yet | `scripts/coverage.mjs`; every required project between 88 and 98 % |
| 3 | Errors and logs reveal nothing secret (K-20) | Done | `ErrorResponseTests`, `JourneyTests` |
| 4 | Acceptance tests written down, with what stays to be done by hand | Done | `docs/testing/ACCEPTANCE_TESTS.md`; the 25 search scenarios wait for D-01 |
| 5 | Problem found and fixed: a changed retry delay stopped all alert and report events | Done | K-186; `BrokerPermissionsTests` |
| 6 | Tests | Done | .NET 1035/1035 (300 integration), app 649, portal 100 unit and 50 browser. Website unchanged since its run in the performance part (56 and 64) |
| 7 | The app against the real services, automatically | **Open** | K-185 |
| 8 | Owner approval | Done | Approved in chat 2026-12-25, with K-185 and D-01 still open |

## Phase 21 checklist: performance

Evidence: `docs/testing/PERFORMANCE_REPORTS/PHASE_21_PERFORMANCE.md` (local workstation, 100k synthetic listings).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Search, count, autocomplete within target, through the gateway | Done locally | p95 48 / 39 / 1.5 ms, 10 min, 0 errors, 0 duplicates |
| 2 | Heavy station searches within target | Done | K-48: 126 and 94 ms |
| 3 | New and paused ads reach search within 5 s | Done locally | p95 33 and 45 ms |
| 4 | Saved-search matching within 60 s | Done locally | p95 2.5 s with 10,000 saved searches; push not included |
| 5 | Compressed API answers | Done | `GatewayRoutingTests` |
| 6 | Smaller Myanmar font on website and sign-in pages | Done | 785 → 169 KB, same look in Chromium |
| 7 | Tests | Done | .NET 1027/1027 (294 integration), website 56 unit and 64 browser tests. App and portal unchanged, not run |
| 8 | Real server, phones and networks | **Open** | K-184 |
| 9 | Owner approval | Done | Approved in chat 2026-12-25, with K-184 still open |

## Phase 21 checklist: disaster recovery

Owner decisions (2026-12-24): at most 24 hours lost, better if the hosting offers it; backups kept 14 days; a second, encrypted copy; practice with a copy of the local data.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Encrypted backup of both databases, photos and key ring; damage and age check | Done | `scripts/backup/backup.sh`, `check-backups.sh`; wrong inputs tried by hand |
| 2 | Restore into an empty stack, refused otherwise | Done | `scripts/backup/restore.sh`, drill |
| 3 | Core.Tools: `outbox-replay`, `photos-export`, `photos-import`, `photos-verify` | Done | `RecoveryTests` |
| 4 | Drill with synthetic data, also in CI | Done locally; CI not run yet | `drill.sh --synthetic`: 78 tables, owners, permissions, row counts, key ring and photo equal |
| 5 | Drill with a copy of the local stack | Done 2026-12-24 | `drill.sh`: 78 and 101 tables, 6 ads, 9 photo files equal; search index in step; Keycloak starts on the restored accounts. Nobody signed in to the restored copy |
| 6 | Runbook | Done | `docs/operations/DISASTER_RECOVERY.md`, ADR-0021 |
| 7 | Tests | Done | .NET 1019/1019 (293 integration), 0 warnings. App, website and portal unchanged, not run |
| 8 | Daily run, alert, second place, timed restore | **Open, needs hosting** | K-180 |
| 9 | Owner approval | Done | Approved in chat 2026-12-24, with the hosting-dependent parts (K-180) still open |

## Phase 21 checklist: accessibility

Scope: what a measurement of every screen of the app, the website and the admin portal found (2026-12-24). Target: WCAG 2.2 AA and text up to 200 % (NFR-ACC-01).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | App: at 150 % text and more, fixed bars and notices scroll with the page (room, chat, room requests, edit ad; K-146) | Done | `accessibility_test` |
| 2 | App: no cut-off app text and no overflow at 200 % text (titles, field labels, inbox, room request form) | Done | `accessibility_test` (320 × 640, English and Myanmar). Titles written by users may still be shortened in lists and app bars |
| 3 | App: screen readers say who wrote a chat message | Done (one new Myanmar draft text, D-20) | `accessibility_test` |
| 4 | Website: heading order on the result and station pages | Done | axe with WCAG 2.2 and best practices in `pages.spec` |
| 5 | Portal: wide tables scroll in their own box, so pages do not scroll sideways at 320 px | Done | `a11y.spec` |
| 6 | Sign-in pages (Keycloak theme) | Checked once, nothing to fix | axe WCAG 2.2 and 320 px on sign-in, registration and forgotten password, both languages |
| 7 | Tests | Done | Flutter 649/649 (322 in `accessibility_test`) and analyzer clean; website Vitest 56/56, Playwright 64/64; portal Vitest 100/100, Playwright 50/50. .NET unchanged, not run. CI not run on this branch |
| 8 | TalkBack and VoiceOver on a device | **Not done** | K-179 |
| 9 | Owner approval | Done | Approved in chat 2026-12-24, with the screen-reader pass (K-179) still open |

## Phase 21 checklist: Myanmar sign-in pages and e-mails

Owner decisions (2026-12-24): only the sign-in pages and their e-mails now, accessibility later (K-146 stays open); Myanmar Unicode only (D-12); the owner reviews the Myanmar texts (D-20); the admin portal stays English.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Keycloak theme `shweeain`: sign-in, registration, password, one-time-code, sign-out pages and account e-mails in Myanmar | Done (draft texts) | `KeycloakTests`; pages looked at in phone size in a temporary Keycloak 26.8.4 |
| 2 | The app opens the sign-in page in its own language; the portal always in English | Done (run on the Android emulator, not on a phone) | `auth_test`, `oidc-client.test` |
| 3 | Review file with all 1,087 Myanmar texts | Done; review by the owner open (D-20) | `scripts/myanmar-review.mjs` |
| 4 | Theme on the local Keycloak | Done 2026-12-24 (steps in `infrastructure/docker/README.md`) | Page checked in both languages; the owner signed in from the app in Myanmar on the emulator. No account e-mail sent from this stack yet; the e-mails are covered by `KeycloakTests` |
| 5 | Tests | Done | Core integration tests 289/289 (17 in `KeycloakTests`), Flutter 327/327 and analyzer clean, portal Vitest 100/100 and Playwright 39/39. Other .NET projects and the website unchanged, not run again locally. CI passed on `bc3ecb8` (merged as pull request 19) |
| 6 | Owner approval | Done | Approved in chat 2026-12-24, with the text review (D-20) still open |

## Phase 21 checklist: data export and account deletion in the app

Owner decisions (2026-12-24): sign in again for both; one ZIP with data, own messages and photos; an open urgent report delays the deletion at most 30 days; an information page on the website.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Export API and recent sign-in (K-159, K-55) | Done | `AdminApiTests` (export), `SavedApiTests`, `KeycloakTests` |
| 2 | Urgent reports delay the deletion (K-160 a) | Done | `AdminApiTests` (export), `ProfileTests` |
| 3 | "Your data" in the app, English and Myanmar | Done (Myanmar draft, D-20; run on the Android emulator, not on a phone or iPhone) | `account_data_test`, `auth_test` |
| 4 | Account deletion page on the website | Done (contact address missing, K-169) | `pages.spec`, `config-seo.test` |
| 5 | Code and security reviews, and tests | Done | PHASE_21_DATA_EXPORT_REVIEW.md; .NET 1010/1010 (build 0 warnings); Flutter 318/318, analyzer clean; website Vitest 51/51 and Playwright 45/45. Portal unchanged, not run again. CI not run (K-08) |
| 6 | Owner approval | Done | Approved in chat 2026-12-24; ADR-0020 accepted. Still open: K-100, K-167 to K-170 |

## Phase 21 checklist: privacy and retention

Owner decisions (2026-12-24): account deletion erases ads, reported ones stay until their case is erased; deleted ads 90 days, ended ads 1 year; chats 1 year, closed cases 2 years; a one-way code of a suspended person's address for 2 years.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Account deletion erases ads, history, property and photos; report cases hold ads (K-51, K-52) | Done | `AdminApiTests` (retention), `ProfileApiTests`, `MediaTests` |
| 2 | Retention job with a configured period per kind of data (K-107, K-118, K-130, K-133) | Done | `AdminApiTests` (retention), DATABASE_DESIGN §6 |
| 3 | Published outbox rows deleted after 7 days (K-127) | Done (K-165) | `SearchPipelineTests` |
| 4 | Returning suspended people recognised (K-142) | Done (gaps K-160) | `AdminApiTests` (retention), `BlockedIdentityOptionsTests`, `KeycloakTests` |
| 5 | Code and security reviews, and tests | Done | PHASE_21_RETENTION_REVIEW.md; .NET 998/998 (build 0 warnings); portal Vitest 96/96 and Playwright 37/37. Flutter unchanged, not run again. CI not run (K-08) |
| 6 | Owner approval | Done | Approved in chat 2026-12-24; ADR-0019 accepted. Still open: K-100, K-159 to K-166 |

Account deletion and data export in the app: see the checklist above. Migrations applied to the local database 2026-12-24.

## Phase 21 checklist: security hardening

Owner scope decisions (2026-12-21): security hardening only; refuse staff who have no one-time code; round the location of all listings. Not in this phase: privacy and retention, localisation and accessibility, quality, performance and DR.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Staff refused without a one-time code in every client; no reset by e-mail (K-138) | Done (realm re-import, K-145) | `KeycloakTests` (11, real Keycloak 26.7) |
| 2 | RabbitMQ user per service (K-18) | Done (K-155 open) | `BrokerPermissionsTests` (7) |
| 3 | Read-only database role for Search.Api (K-35) | Done | `SearchApiRoleTests` |
| 4 | Rounded listing locations (K-42) | Done (K-33 partly) | `PublicPointGridTests`, `SearchPublicPointTests` |
| 5 | Postal lookup behind sign-in with limits (K-25) | Done (K-156 before real data) | `LocationApiTests` |
| 6 | Encrypted unit-number key ring (K-101) | Done | `UnitNumberKeyRingTests` (6) |
| 7 | Admin portal hardening (K-148, K-149) | Done (mock provider only, K-157) | Vitest 96/96, Playwright 37/37 |
| 8 | Code and security reviews, and tests | Done | PHASE_21_REVIEW.md; .NET 984/984 (build 0 warnings); Flutter 301/301; portal Vitest 96/96 and Playwright 37/37. CI not run (K-08) |
| 9 | Owner approval | Done | Approved in chat 2026-12-24. Still open: K-100, K-154 to K-158 |

## Phase 20 checklist

Owner scope decisions (2026-12-21):
- **Portal:** a separate Next.js admin app (BFF) with its own Keycloak client requiring MFA, never through the public gateway.
- **Scope:** trust and safety first: moderation with reasons and notices, report queue, account lookup, suspensions, audit log, basic counts. Master data, configuration and analytics later.
- **Suspension:** full (profile, Keycloak disabled and signed out, content hidden, messaging stopped), reversible, reason required, audited.
- **App:** Report buttons on listing and Wanted detail.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Admin module: report cases, suspensions, hash-chained append-only audit log (FR-ADM-04) | Done | `ShweEain.Admin.*`, migration `AdminInitial` (grants, triggers); `AdminTests` (37); DATABASE_DESIGN §5b; ADR-0018 (Proposed) |
| 2 | Admin API `/admin/v1` (not routed by the gateway) and member reports `/reports/v1` | Done | `AdminEndpoints`, `ModerationEndpoints`, Wanted moderation; `AdminApiTests` (8); gateway tests; API_DESIGN §16 |
| 3 | Moderation with reason codes and notices; message reports in the queue (K-98, K-130) | Done | Notification `moderation_notice`; ingestion test from the outbox payload |
| 4 | Full suspension across Profile, Listing, Wanted, Messaging and Keycloak | Done (5-minute token window, K-140) | `AccountStandingService`, `AdminAccountActions`; suspension integration test; Keycloak enable/disable test |
| 5 | Admin-only MFA tokens; Keycloak `shweeain-admin` client and flow (K-102, T-61) | Done (enrolment procedure, K-138; realm re-import, K-145) | `Authentication.cs` `AcceptedRoles`; `AuthenticationTests`; `KeycloakTests` (real TOTP sign-in) |
| 6 | Admin portal `apps/admin` | Done (mocks only; real-realm run not done, K-100) | Vitest 61/61, Playwright 26/26, build, lint, typecheck |
| 7 | App: Report sheet and moderation notices; 37 strings | Done (Myanmar review D-20; device run K-100) | `reports_test.dart` (21), goldens; Flutter 301/301 |
| 8 | Code and security reviews, and tests | Done | docs/reviews/PHASE_20_REVIEW.md; K-136…K-149, T-87…T-97. **.NET 920/920** (build 0 warnings); **Flutter 301/301**; portal 61 + 26. CI not run (K-08) |
| 9 | Owner approval of Phase 20 | Done | Approved in chat 2026-12-21 (commit `342dc8a`); ADR-0018 accepted. Still open: K-100, K-136…K-149 |

## Phase 17 checklist

Owner scope decisions (2026-12-20):
- **Architecture:** a Messaging module in Core.Api with a SignalR hub through the gateway; the app falls back to refreshing.
- **Subjects:** listings and Room Wanted requests (closes K-117); blocks both ways.
- **Contact:** an advertiser's verified, consented channels revealed on tap, signed in, rate-limited.
- **Sharing:** website links and QR codes; app links built but off.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Ad-linked conversations with history, unread counts, read receipts, hiding (FR-MSG-01) | Done | `ShweEain.Messaging.*`, migration `MessagingConversations`; `MessagingTests`, `MessagingApiTests`; API_DESIGN §15; ADR-0017 (Proposed) |
| 2 | Block and report, spam and rate limits (FR-MSG-02) | Done (moderation queue Phase 20, K-130) | Verified email, daily limits, rate limits, blocks after the row lock, report limits; unit and integration tests |
| 3 | Consent-based contact reveal (FR-MSG-03) | Done (no Messenger channel in Profile) | `RevealContactAsync`, `MessagingContacts`; reveal tests (consent, offered kinds, limit, blocks, own listing) |
| 4 | Live updates: SignalR hub, WebSockets only, token in header, connection limits | Done (one instance, K-131) | `MessagingHub.cs`; hub test over a direct WebSocket; `HubConnectionLimiterTests` |
| 5 | Message push: `messaging.message_received`, `messages` preference, outside inbox and cap | Done (push off until Firebase, K-122) | Notification changes, migration `NotificationMessages`; `NotificationTests` |
| 6 | Room Wanted Message button (closes K-117) | Done | `WantedService.FindMessageTargetAsync`; app test |
| 7 | App: Messages tab and badge, conversations, thread, new conversation, contact sheet, share link and QR, app-link parser (off), Messages switch; 60 new strings in English and Myanmar | Done (device run not done, K-100; Myanmar review D-20) | `lib/features/messages/**`, `lib/core/share/**`, `lib/core/routing/app_links.dart`; `messaging_test.dart` (27 tests, incl. accessibility en/my light/dark), `share_and_links_test.dart` |
| 8 | Code and security reviews, and tests | Done | docs/reviews/PHASE_17_REVIEW.md: all major and medium findings fixed; rest tracked K-130…K-135, T-79…T-86. **.NET 862/862** (build 0 warnings; 204 Core integration tests); **Flutter 277/277**, analyzer clean. Not run: local-stack migration and signed-in run, emulator, gateway WebSocket, CI (K-08, K-100, K-131) |
| 9 | Owner approval of Phase 17 | Done | Approved in chat 2026-12-21 (commit `12c9d6d`); ADR-0017 accepted. Still open: K-100 (local-stack and device run), K-130…K-135 |

## Phase 16 checklist

Owner scope decisions (2026-12-20):
- **Scope:** full: saved rooms synced, saved searches with alerts, an inbox with preferences, device registration, expiry reminders as notifications.
- **Push:** an FCM adapter behind `Push:Enabled`, off until the owner creates a Firebase project; no cost incurred.
- **Alerts:** instant or daily, a daily cap, quiet hours 22:00–08:00 Singapore time.
- **Matching:** saved-search and request matching in Search; advertisers alerted about new requests that fit.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Saved rooms synced to the account, unavailable ones kept and marked (FR-TEN-01) | Done | `SavedEndpoints.cs`, `SqlAlertStore`; `SavedApiTests`; API_DESIGN §13 |
| 2 | Saved searches: named, validated, limited, instant or daily, alerts on/off (FR-SRCH-17) | Done | Search migration `SavedSearchAlerts`; `SavedApiTests` (validation, limit, dedupe, account deletion) |
| 3 | Alert matching in Search.Indexer through the search SQL, blocks both ways, one alert per search and listing, `alert.matched` through an outbox | Done (60 s target not measured, K-121) | `AlertMatcher.cs`; `SavedApiTests`, `NotificationTests` (end to end over RabbitMQ); ADR-0016 (Proposed) |
| 4 | Room Wanted matching moved to Search: Wanted outbox and events, request replica, wanted-matches endpoint, batch endpoint, advertiser alerts (closes the scan part of K-114) | Done | Wanted migration `WantedOutbox`; `WantedApiTests`, `WantedEventTests`, `WantedEventsTests` |
| 5 | Notification module: inbox, preferences, devices, consumer with retry and dead-letter queue, dispatcher with quiet hours, daily cap and digest, localised templates (FR-NTF-01) | Done | `ShweEain.Notification.*`, migrations `NotificationInbox`, `NotificationPushClaims`; `NotificationTests` (8 integration tests), `ShweEain.Notification.Tests` (29); API_DESIGN §14 |
| 6 | Push: FCM HTTP v1 adapter behind a switch | Built, off (K-122) | `PushSenders.cs`; assertion, token endpoint and error-classification unit tests. No Firebase project, SDK or device test |
| 7 | App: heart on the detail, Saved tab (rooms, searches), save search, inbox with unread bell, notification settings; 54 strings in English and Myanmar | Done (device run not done, K-100; Myanmar review D-20) | `lib/features/saved/**`, `lib/features/notifications/**`; `saved_test.dart` (10 tests); goldens updated for the new icons |
| 8 | Code and security reviews, and tests | Done | docs/reviews/PHASE_16_REVIEW.md: 2 high and all mediums fixed except token proof (K-126); rest tracked K-121…K-129, T-71…T-78. **.NET 810/810** (build 0 warnings; 195 Core integration tests); **Flutter 245/245**, analyzer clean. Not run: local-stack migration and signed-in run, emulator, CI (K-08, K-100) |
| 9 | Owner approval of Phase 16 | Done | Approved in chat 2026-12-20 (commit `a91c6de`); ADR-0016 accepted. Still open: K-100 (local-stack and device run), K-121…K-129, Firebase project for push (K-122) |

## Phase 15 checklist

Owner scope decisions (2026-12-20):
- **Scope:** full (API, app, matching).
- **Visibility:** signed-in users only; no name or contact value; contact with messaging in Phase 17.
- **Preferences:** lifestyle items from reference data only, no protected attributes.
- **Lifecycle:** the same as listings (live unless flagged; validity, expiry and repost from configuration).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Wanted module (Domain, Application, Infrastructure): one `WantedAd` aggregate for four kinds, structured criteria, lifecycle with review, repost cooldown, soft delete, expiry worker; schema `wanted`, ADR-0015 (FR-WNT-01) | Done | `ShweEain.Wanted.*`, migration `InitialWanted`; `WantedAdTests`, `WantedTextTests` (36 unit tests); architecture test (no module knows Wanted) |
| 2 | Lifestyle reference data (dataset v2, 10 everyday habits, retired items still named) | Done (Myanmar names D-20, legal review C-12, K-116) | Reference migration `LifestyleOptions`, `reference-v2.json`; `ListingTests` (import, privileges) |
| 3 | Wanted API: browse (keyset), detail, matching for one's own live listing, own ads with commands, moderation; strict bodies, read limits, email verification (API_DESIGN §12) | Done | `WantedEndpoints.cs`; `WantedApiTests` (12 integration tests: privacy, review, validation, lifecycle, matching, existing tenant, account deletion, cursor, strict bodies, protected-attribute terms, other users, resubmit limit) |
| 4 | Matching with the search filter semantics in reverse (FR-WNT-02) | Done (scan bounded by `MatchScanLimit`, K-114) | `WantedMatcher.cs`; `WantedMatcherTests`; integration matching test |
| 5 | Roommate ads: roommate wanted, existing tenant (own live listing), group; privacy controls (FR-RMT-01) | Done (blocking K-115; contact Phase 17, K-117) | Kind rules in `WantedAd`; existing-tenant integration test; `WantedVocabularyTests` |
| 6 | App: browse with kind filter, detail, "find rooms like this", my requests with commands and repost, post and edit form, matching requests from My ads; 98 strings in English and Myanmar | Done (device run not done, K-100) | `lib/features/wanted/**`, router; `wanted_test.dart` (11 tests); Search goldens updated for the new app-bar icon |
| 7 | Code and security reviews | Done | docs/reviews/PHASE_15_REVIEW.md. Invisible characters, strict bodies, protected-attribute screening, resubmit limit, closure race, email checks, read limits, paging and filter race fixed. Rest tracked (K-114…K-120) |
| 8 | Tests and checks | Done | **.NET 762/762** (build 0 warnings; 183 Core integration tests); **Flutter 235/235**, analyzer clean. Not run: local-stack migration and signed-in run, emulator, CI (K-08, K-100) |
| 9 | Owner approval of Phase 15 | Done | Approved in chat 2026-12-20 (commit `ae93a77`); ADR-0015 accepted. Still open: K-100 (local-stack and device run), K-114…K-120, legal review C-12 |

## Phase 14 checklist

Owner scope decisions (2026-12-20):
- **Scope:** full (API, app, history and statistics).
- **Statistics:** daily view and share counts, no personal data, the advertiser's own views excluded.
- **Edits:** re-checked; flagged edits go to review.
- **Reminders:** shown in the app now; push in Phase 16.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Lifecycle with configurable validity, expiry reminder (`listing.expiry_reminder_due`) and expiry (FR-LST-07) | Done (push delivery Phase 16) | `Listing.cs`, maintenance worker; `ManagementTests`, `MyListingApiTests` (reminder once, shown in My Ads) |
| 2 | My Ads API: list with allowed commands, edit (version-checked, screened, flagged edits held), pause, resume, mark rented, confirm availability, archive, resubmit, soft delete, share count, statistics (FR-LST-08) | Done | `MyListingEndpoints.cs`, `ListingService.Management.cs`; API_DESIGN §11; ADR-0014 (Proposed) |
| 3 | Repost with confirmation of rent, basis and move-in date, cooldown in every state, one live ad per offer, history (FR-LST-09) | Done | `Listing.Repost`; unit and integration tests; app repost in 3 taps (OBJ-3) |
| 4 | Revision and publication history, append-only (FR-LST-10) | Done | `listing_history`, migration `ListingManagement`, privilege test |
| 5 | Daily view and share statistics without personal data, per-client view limit | Done (approximate, K-108) | `ListingStats.cs`, `ListingStatsFlusher`; `ManagementTests`, `ViewClientKeyTests`, `MyListingApiTests` |
| 6 | App: My ads list, manage screen (actions, share, 30-day chart, history), repost dialog, edit in the wizard with locked offer identity | Done (device run not done, K-100) | `lib/features/my_ads/**`, `wizard_page.dart`; `my_ads_test.dart` (17 tests, incl. Myanmar at 2× text); 87 new strings in English and Myanmar (drafts, K-61) |
| 7 | K-97, K-103 (b), K-106 | Done | KNOWN_ISSUES resolution notes; integration and app tests |
| 8 | Code and security reviews | Done | docs/reviews/PHASE_14_REVIEW.md. Review bypass by state cycling, room copying (K-97), cooldown bypass, approval of unseen edits, view inflation and flush loss fixed. Rest tracked (K-107…K-113) |
| 9 | Tests and checks | Done | **.NET 708/708** (build 0 warnings; 168 Core integration tests); **Flutter 224/224**, analyzer clean; no vulnerable NuGet packages. Not run: local-stack migration and signed-in run, emulator, CI (K-08, K-100) |
| 10 | Owner approval of Phase 14 | Done | Approved in chat 2026-12-20 (commit `d19bbe2`); ADR-0014 accepted. Still open: K-100 (local-stack and device run), K-107…K-113 |

## Phase 13 checklist

Owner scope decisions (2026-12-20):
- **Full scope:** listing write API, media and the app wizard.
- **Review:** listings go live except flagged ones, which are held (`Listing:ReviewMode`, minimal approve/reject API until Phase 20).
- **Storage:** an S3 interface with local MinIO (opt-in `storage` profile).
- **Images:** SkiaSharp on the server, image_picker in the app.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Listing drafts: JSON document, version-checked autosave, check, publish in one transaction; limits, retention and maintenance from configuration | Done | `ListingService.Drafts.cs`, `DraftDocument.cs`, `DraftEndpoints.cs`; `DraftTests`, `DraftApiTests` (15 tests); API_DESIGN §10 |
| 2 | Review on publish (`Flagged`/`All`/`None`): content screen, duplicates (photo hash; same address, arrangement and rent), first listing; minimal moderation API | Done (duplicates partial, K-95; portal Phase 20, K-98) | `ModerationEndpoints.cs`; review and moderation integration tests |
| 3 | Unit number encrypted (Data Protection), owner only, erased on account deletion (FR-LST-12, K-30) | Done (key protection K-101) | `UnitNumbersAndMaintenance.cs`; `DraftTests`, `DraftApiTests` |
| 4 | Media module: upload through the API, SkiaSharp re-encoding to 3 JPEG variants with no metadata, S3 storage (MinIO locally), served with access control, clean-up; ADR-0013 | Done | `ShweEain.Media.*`; `MediaTests` (33), `MediaStorageTests` against MinIO, `DraftApiTests` |
| 5 | Photos in the public listing detail and search (`coverPhotoId`, `photoCount`) | Done | Search migration `ListingCoverPhoto`; `IndexingTests`; listing API test |
| 6 | App: Post tab, drafts list, 9-step wizard (postal lookup and MRT, progressive disclosure, autosave with conflict reload, photos with reorder and cover, bilingual template, preview, check, publish), photos on listing detail | Done (amenities not asked, K-94; device run not done, K-100) | `lib/features/post/**`; `post_test.dart`; 152 new strings in English and Myanmar (drafts, K-61) |
| 7 | Code and security reviews | Done | docs/reviews/PHASE_13_REVIEW.md. Image-processing DoS fixed. Pinning, clean-up stall, moderator photo access, unit-number erasure and the text screen fixed. Rest tracked (K-101…K-106) |
| 8 | Tests and checks | Done | **.NET 670/670** (build 0 warnings; 155 Core integration tests); **Flutter 206/206**, analyzer clean; no vulnerable NuGet packages; local Core.Api run with migrations and throwaway MinIO. Not run: signed-in wizard on the local stack, emulator, CI (K-08, K-100) |
| 9 | Owner approval of Phase 13 | Done | Approved in chat 2026-12-20 (commit `23e01a1`). Still open: K-100 (device and signed-in local run), K-101 (key ring protection), K-102…K-106 |

## Phase 19 checklist

Owner scope decisions (2026-12-20): public pages only (anonymous search, listing pages, MRT landing pages,
sitemap and robots, app links; web sign-in and the BFF later); npm packages and Playwright with Chromium allowed;
URLs `/my/...` (first) and `/en/...` with hreflang and `/` choosing from the browser; the site address comes from
configuration and the whole site is noindex until a production address is set (D-02); K-70 fixed now (public
listing address is street and building only).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | K-70: public listing response without block, postal code and map point | Done | `ListingEndpoints.cs`; `ListingApiTests` asserts the address fields; app fake updated; Flutter 192/192 |
| 2 | Search.Api: `GET /search/v1/transit/directory` (open stations, cached) and `GET /search/v1/sitemap/listings` (search visibility, `Search:SitemapPageSize` ≤ 25,000) | Done | `SearchApiTests` (closed and future stations left out, expired listing left out, past-end and negative pages), `SitemapServiceTests`; API_DESIGN §8 |
| 3 | Next.js 16 site in `apps/web`: home, search (query-string filters, cursor paging, noindex), listing pages, MRT index and station pages, both languages with hreflang, `/` language redirect | Done | Playwright `pages.spec.ts`; local-stack run (K-93) |
| 4 | SEO and privacy: metadata, canonical, Open Graph, sitemap index with pages and listings files, robots.txt; noindex everywhere until `SHWEEAIN_SITE_INDEXING=allow` with an https non-local address; removed and private listings 404 with noindex (410 not possible, K-86) | Done | Playwright `seo.spec.ts` (both configurations; removed listing after caching) |
| 5 | Security: nonce CSP, security headers, HSTS on https, escaped output, input allow-lists, bounded hard-expiry API cache | Done | `seo.spec.ts`, unit tests; SECURITY_ARCHITECTURE §9; THREAT_MODEL T-53…T-58 |
| 6 | Sharing and app links: Open Graph, share button (share sheet or copy), association files when configured | Done (app side open, K-84) | Playwright share test; unit tests for app links |
| 7 | Accessibility and responsive layout | Done | axe (WCAG 2.1 AA) on five pages, no sideways scrolling on a phone-sized screen, 44 px targets, skip link |
| 8 | Strings: shared with the app (checked by a test) plus website strings; Myanmar drafts | Done (draft, K-92) | `shared-strings.test.ts` |
| 9 | CI workflow `ci-web.yml` (lint, types, unit, build, Playwright); Dependabot npm | Done (not run, K-08) | `.github/workflows/ci-web.yml` |
| 10 | Code and security reviews | Done | docs/reviews/PHASE_19_REVIEW.md: two highs (stale cache, shared rate limit): first fixed, second mitigated and tracked as a blocker for indexing (K-85) |
| 11 | Tests and checks | Done | **.NET 565/565** (build 0 warnings); **web** ESLint and TypeScript clean, **Vitest 50/50**, **Playwright 41/41** (run twice); **Flutter 192/192**; repository checks pass. CI not run (K-08) |
| 12 | Owner approval of Phase 19 | Done | Approved in chat 2026-12-20 (commit `35c1456`). Still open before indexing: K-85, K-89, K-88, D-02; also K-84 (app side of app links), K-86, K-87, K-90, K-92 |

## Phase 12 checklist

Owner scope decisions (2026-12-18): sign-in plus onboarding in the app (Keycloak PKCE, system browser); the full
one-time-code flow behind a sender interface with no provider (Development logs the code; a Keycloak-verified e-mail
earns the badge until SMS, D-09); draft declaration texts in English and Myanmar, versioned, with recorded acceptance
and re-acceptance on a new version (legal D-19 and native review); CEA number format check, shown on listings as
"declared" (register check later).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Domain: advertiser type (owner / authorised tenant / agent), CEA format (agents only), declarations acceptance by version, contacts (phone, WhatsApp, Telegram, Viber) with E.164 / username normalisation, one-time codes (random, salted hash, constant-time compare, expiry, attempts, cooldown, daily caps per contact and per advertiser) | Done | `AdvertiserTests` (Profile.Tests 84) |
| 2 | Persistence: `advertiser_profile`, `contact_channel`, `declaration_acceptance`; deletion removes them; TRUNCATE revoked | Done | Migrations `AdvertiserOnboarding`, `AdvertiserSendLimits`; DATABASE_DESIGN Phase 12 notes |
| 3 | Versioned declarations (embedded JSON, effective date, validated at start); new version requires acceptance again | Done (draft text) | `AdvertiserTests` catalogue tests; `AdvertiserApiTests`. Legal and native review K-77 |
| 4 | API (API_DESIGN §9.1): declarations (public), advertiser, contacts, verification and confirm; strict bodies; problem codes; `profile-code` rate limit | Done | `AdvertiserApiTests` (incl. 503 without provider, 7th code request 429) |
| 5 | Code sender: interface; Development log sender only with the Development environment **and** `Advertiser:DevelopmentCodeLog`; otherwise 503 before anything is recorded; send committed first, then sent outside the lock | Done | `AdvertiserApiTests`, `A_failed_send_voids_the_code_but_still_counts`, `Without_a_provider_nothing_is_recorded`. Real provider D-09 (K-78) |
| 6 | Events and search: `profile.advertiser_changed` → `search.advertiser` replica → `advertiser_type` / `contact_verified` on indexed listings; republisher includes advertisers | Done | `ProfileEventTests`, `ProfileSearchTests` (through RabbitMQ), `The_republisher_also_writes_the_advertiser_snapshot` |
| 7 | Listing detail shows advertiser type, declared CEA number and the badge (never an ID or contact) via the Listing-owned `IAdvertiserDirectory` port (ADR-0011) | Done | `AdvertiserApiTests`, `ListingApiTests`; architecture tests (14) |
| 8 | App sign-in: `flutter_appauth` PKCE, secure storage for refresh/ID tokens, access token in memory with single refresh, bearer only to the API, 401 retry once, sign-out (local first, then Keycloak), session counter against refresh races | Done | `auth_test` (config, controller incl. races, API client) |
| 9 | App onboarding: Account sign-in section, advertiser profile (type + CEA, declarations, contacts, verify with code, readiness), listing detail advertiser row; en/my strings | Done | `advertiser_test` (incl. Myanmar at 200 % text); goldens `account_my_light*` updated by design (sign-in section). Myanmar copy draft (K-61, K-77) |
| 10 | Code and security reviews | Done | docs/reviews/PHASE_12_REVIEW.md: no critical; both highs fixed (SMS limits partly, rest K-78); mediums fixed or tracked (K-79 badge decision, K-80) |
| 11 | Tests and checks | Done | **.NET 559/559** (build 0 warnings); **Flutter 192/192**, analyze and format clean; repository checks pass. CI not run (K-08) |
| 12 | Emulator run against the local stack | Partly done (2026-12-20) | APK built with `SHWEEAIN_AUTH_ISSUER`, `adb reverse tcp:58080`; migrations applied; sign-in reached the local Keycloak and opened Chrome; cancel returned signed out without error. Sign-in and onboarding on the device wait for the owner (Chrome first-run terms, synthetic test user; K-82) |
| 13 | Owner approval of Phase 12 | Done | Approved in chat 2026-12-20 (commit `682376f`). Still open: K-82 (device sign-in), K-78 (before an SMS provider), K-79 (badge meaning), K-80 (type change after publish), K-77 (legal and Myanmar review), K-76 (CEA register) |

## Phase 10 checklist

Owner scope decisions (2026-12-18): map deferred to its own follow-up once a provider is chosen (K-66); core filter
set first (K-71); local stack plus fakes (API address from `--dart-define`, plain HTTP only in debug builds, tests
with fake responses); details plus share (contact button says "coming soon").

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | API client: address from build settings, `http` only in debug, timeouts, failure mapping (offline, timeout, 429, 404, 410, stale cursor, invalid, server), 2 MiB response cap, `Accept-Language` | Done | `search_data_test` (config, failures, TLS and socket errors, size limit, base path) |
| 2 | Search data: `SearchFilter` v1 JSON (only what is set, distance always with stations, refused sorts fall back), result and detail models with money in cents, unreadable items skipped and counted | Done | `search_data_test`; every sort × empty and full filter passes the server rules in the fake; contract test against `Search.Api/appsettings.json` (K-65) |
| 3 | Results: cards with price basis, station codes, straight-line distance, contact badge, lease note; paging without repeats; stale cursor; pull to refresh; no automatic retries or loops | Done | `search_screens_test` (incl. the filter-change race, which fails without the fix) |
| 4 | MRT picker: name or code search (debounced), whole lines, interchange, limits 30/10, distance chips with "Any (up to 2 km)" | Done | `search_screens_test` |
| 5 | Filters: price basis then amounts, min > max blocked, maximum deposit, no agent fee, room type, arrangement, property type, cooking, move-in date, live count, reset | Done | `search_screens_test`; Myanmar at 200 % text |
| 6 | Sort: best match, price (with a basis), lowest move-in, nearest MRT (with a station), newest | Done | `search_screens_test` |
| 7 | Listing detail: every fact with "Not stated", street and building only, removed and not-found pages, share (text only), contact "coming soon" | Done | `search_screens_test`; goldens `detail_*` |
| 8 | Strings en/my for all of the above | Done | `arb_test`. Myanmar copy is a draft (K-61) |
| 9 | Accessibility: guidelines in my/en × light/dark on search; 200 % text in Myanmar filters | Done | `search_screens_test` |
| 10 | Android: `INTERNET` in the release manifest; debug-only cleartext for `10.0.2.2`/`localhost` | Done | `platform_config_test`; merged manifest checked (share_plus adds no permission or exported component) |
| 11 | Android build and emulator run | Done (debug) | `flutter build apk --debug` (NDK r30, K-60; Kotlin incremental off, K-74); run on `Pixel_10a` with `SHWEEAIN_API_BASE_URL=http://10.0.2.2:5110`, first without a backend ("No connection"), then against the local stack (row 12) |
| 12 | Run against the local stack with synthetic listings | Done (2026-12-19) | Secrets copied, migrate/import/seed/publish, services healthy; emulator showed the 5 listings (incl. Myanmar-only title fallback), detail, MRT picker (Central, RD4/GR4), distance chips; results match direct API calls; server confirmed 400 for price sort without basis (review H1). Found and fixed: "1 months of rent" (singular wording, tested) and the selected distance chip off-screen (chips now wrap). Core.Api ran with the admin client off (empty secret in `.env`, K-72) |
| 13 | Map | Deferred by owner | K-66 |
| 14 | Code and security reviews | Done | docs/reviews/PHASE_10_REVIEW.md: no critical; all 3 high and all medium findings fixed or tracked |
| 15 | Tests and checks | Done | **158/158 tests** (8 golden images), analyze and format clean, repository checks pass. CI not run (K-08) |
| 16 | Owner approval of Phase 10 | Done | Approved in chat 2026-12-19 (commits `9a8d14e`, `d1a3ada`). Still open: K-66 (map), K-70 (public detail minimisation), K-71 (more filters), K-61 (Myanmar copy), K-72 (Keycloak admin secret in `.env`) |

## Phase 04 checklist

Owner scope decisions (2026-12-18): downloads allowed (pub.dev packages, Noto Sans Myanmar, Gradle and Android build
dependencies); gold + deep teal palette; five-tab shell with honest "coming soon" states plus a component gallery;
Material 3 with iOS touches.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Flutter app `apps/mobile` (Flutter 3.50.3, Riverpod 3.5, go_router 18.2; Material from `material_ui`) | Done | `flutter analyze` clean; format check clean |
| 2 | Design tokens: colours (light/dark, WCAG AA), spacing, radii, sizes, motion | Done | `design_tokens_test` (contrast pairs); docs/ui-ux/DESIGN_SYSTEM.md §2 |
| 3 | Typography with bundled Noto Sans Myanmar (OFL, variable font) and Myanmar line heights | Done | `design_tokens_test`; golden images in Myanmar (no clipping found) |
| 4 | Strings en/my (ARB, gen-l10n), language switch | Done | `arb_test` (parity, placeholders, Myanmar script, Latin digits, glyph coverage, no Zawgyi). Myanmar copy is a draft (K-61, D-20) |
| 5 | Light and dark themes, appearance switch | Done | `app_shell_test`; goldens light and dark |
| 6 | Components: price with basis, fact with "not stated", straight-line distance, verification badge, chips, listing card, empty state, confirmation dialog | Done | `components_test`; gallery |
| 7 | Five-tab shell with per-tab navigation, "coming soon" states, not-found page | Done | `app_shell_test` |
| 8 | Component gallery (debug and profile builds) | Done | `app_shell_test`; goldens |
| 9 | Accessibility: tap targets, labels, contrast in my/en × light/dark; 200 % text | Done | `app_shell_test` guidelines; `account_my_light_2x.png` |
| 10 | iOS touches: iOS transitions, adaptive switch, iOS alert with Myanmar-safe text | Done (tests only) | `app_shell_test` with iOS platform. Not built on iOS (K-03) |
| 11 | Android/iOS configuration: app ID `com.shweeain.app` (overridable), no backup, HTTPS only, deep linking off, release signing from `key.properties` only, Gradle checksum | Done | `platform_config_test` |
| 12 | CI workflow `ci-mobile.yml` (Flutter from its repository at a fixed tag; strings, format, analyze, tests without goldens) | Done, never run | K-08 |
| 13 | Android build and emulator run | Done (debug) | `flutter build apk --debug` with NDK r30 (K-60); installed and run on the `Pixel_10a` emulator (Android 37): tabs, Myanmar + dark, gallery, dialog closes and keeps the page; no errors in the log |
| 14 | Code and security reviews | Done | docs/reviews/PHASE_04_REVIEW.md: no critical; both high and all medium findings fixed or tracked |
| 15 | Tests and checks | Done | **92/92 tests** (87 + 5 golden images); repository checks pass. CI not run (K-08) |
| 16 | Owner approval of Phase 04 | Done | Approved in chat 2026-12-18 (commits `87eba4c`, `f83bee7`). Still open: D-20 / K-61 (Myanmar copy), K-60 (NDK argument), K-62 before release |

## Phase 11 checklist

Owner scope decisions (2026-12-18): the full account deletion flow now; social login as disabled placeholders; blocks
together with the search filter (K-40); both kinds of authentication tests (test-signed tokens and a real Keycloak
container from the local image `quay.io/keycloak/keycloak:26.7.0`).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Access-token validation in Core.Api and Search.Api (audience, `typ`, UUID `sub`, RS256, injected role claims removed, roles → permissions, HTTPS outside Development) | Done | `AuthenticationTests` (41 BuildingBlocks tests in total) |
| 2 | Realm: audience mapper, `shweeain-account-admin` service account (`manage-users` only, client scope mapping), Google disabled; Compose, `.env.example`, env and user-secrets checks | Done | `KeycloakTests` against Keycloak 26.7 with the checked-in realm: PKCE sign-in, PKCE enforced, audience and roles, ID and service tokens refused, admin client signs out and deletes, wrong secret fails. Existing local stacks need a re-import (K-50) |
| 3 | Profile module: profile on first use, settings, display names, blocks from a listing, outbox `profile.events` | Done | `DisplayNameTests`, `UserProfileTests`, `ProfileServiceTests`, `ProfileApiTests` |
| 4 | Account deletion: grace period, listings hidden at request (retried when it fails), worker with sign-out → close → identity delete → close → purge, backoff, `deleted_account` (410 afterwards) | Done | `ProfileApiTests`, `ProfileServiceTests`, `AccountClosureTests`, grant test; ADR-0011 (Accepted) |
| 5 | Search: block replica with version and tombstone, viewer filter from the token, uncached signed-in counts, 401 for invalid tokens, `publish-profile-blocks` | Done | `ProfileSearchTests` (writer ordering, API filter, pipeline through RabbitMQ including the account deletion), `ProfileEventTests`, `SearchCacheTests` |
| 6 | Profile API (API_DESIGN §9): strict bodies (16 KB, chunked-safe), per-user rate limits, error codes | Done | `ProfileApiTests` |
| 7 | Sign in with Apple | Not possible with stock Keycloak | K-49; Google stays disabled |
| 8 | `user_viewed` / `excludeViewed` | Not in scope | K-40 (with listing detail for signed-in users) |
| 9 | Code and security reviews | Done | docs/reviews/PHASE_11_REVIEW.md: no critical; the high and all medium findings fixed; the rest tracked (K-49…K-58, T-34…T-38) |
| 10 | Tests and checks | Done | Build 0 warnings (-p:CI=true); **496/496 tests** (128 integration on PostGIS, RabbitMQ and Keycloak containers); migrations generated from the model; repository checks pass. CI not run (K-08). Not run against the local stack |
| 11 | Owner approval of Phase 11 | Done | Approved in chat 2026-12-18 (commit `10e3001`); ADR-0011 accepted with it. Still open: K-49 (Apple), K-50 (realm re-import), K-54 before production |

## Phase 09 checklist

Owner scope decisions (2026-12-17): k6 in Docker; a direct benchmark seeder with 100k synthetic listings in a separate
database; benchmark first, build `base_score` only if query-time scoring misses the budget; all sync operations (lag
metric, DLQ redrive, relay parking, reconciliation and rebuild, count and station caches, K-41 radius guard).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Event-lag metric (`shweeain.event.lag`, replays labelled), processed counter, DLQ depth gauge and monitor, `Search.Indexer redrive` | Done | `IndexerMetricsTests`; `Redrive_moves_dead_lettered_messages_back_without_their_retry_headers` |
| 2 | Relay parking after `MaxAttempts` broker refusals (visibility rows never parked), `shweeain.outbox.parked`, `Core.Tools outbox-unpark` (closes the K-37 head-of-line item) | Done | `A_row_the_broker_keeps_refusing_is_parked_so_later_rows_go_out_and_unpark_releases_it` |
| 3 | `reconcile-search [--fix]` (index-first window merge; republish, rewind, hide orphans) and in-place `rebuild-search-index --confirm <database>@<host>`; republished events; audit line | Done | `ReconciliationPlannerTests`; `SearchOperationsTests` (reconcile, rewind, rebuild with tombstones) |
| 4 | Caches: counts and location resolution (30 s), station suggestions and lines (300 s), bounded, no empty or user-dependent entries | Done | `SearchCacheTests` |
| 5 | Station distance radius recorded in `search.index_setting`, background incremental adjustment, Search.Api readiness check (closes K-41) | Done | `The_indexer_recomputes_station_distances_when_its_radius_changes`; migration `IndexSetting` in sync |
| 6 | Benchmark seeder, k6 script, runner; 100k run with caches on and off; EXPLAIN per shape; report | Done | docs/testing/PERFORMANCE_REPORTS/PHASE_09_SEARCH_BENCHMARK.md: search p95 60 ms, count 43 ms, autocomplete 2.5 ms (caches off), 0 errors. Local evidence only (K-44); worst cases above budget (K-48) |
| 7 | `base_score` decision | Done | Query-time score kept (best match without location p95 80–99 ms); SEARCH_RANKING §4 as built (Phase 09) |
| 8 | Ranking: golden ordering test | Done | `SearchRankingTests`. Offline NDCG evaluation deferred to Phase 24 |
| 9 | Code, security and search reviews | Done | docs/reviews/PHASE_09_REVIEW.md: no critical; all high and medium findings fixed; rest tracked (K-44…K-48, T-32, T-33) |
| 10 | Concurrency bug found by the benchmark (reader disposed twice, corrupted pooled connections) | Done | Fixed in `SqlSearchReadModel`; `Concurrent_searches_never_share_a_connection` |
| 11 | Tests and checks | Done | Build 0 warnings (-p:CI=true); **401/401 tests** (112 integration on PostGIS + RabbitMQ containers); migrations in sync; repository checks pass. CI not run (K-08). Not run against the local stack |
| 12 | Owner approval of Phase 09 | Done | Approved in chat 2026-12-18 (commit `24f2a33`). Still open: K-48 worst-case location searches before launch |

## Phase 08 checklist

Owner scope decisions (2026-12-17): location data reaches Search through Location events (outbox, relay, indexer);
postal addresses name their area in a new dataset version (K-32); postal points are copied into the search schema
(Search never calls Location at query time); station autocomplete built in this phase.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Location outbox and four events written by each import (changed records only; version = import run ID); `Core.Tools publish-location` for a full refill; column grant for the relay | Done | `Postal_addresses_name_their_area_and_every_imported_record_has_an_event`, `Later_imports_publish_only_changed_records_and_republish_covers_everything` |
| 2 | Postal → area link: `postal_lookup.area_id`, dataset v2 with `areaKey`, unknown key rejected (closes K-32) | Done | Import tests; migration `LocationOutboxAndPostalArea` in sync |
| 3 | Shared `OutboxRelay<TContext>` (Listing and Location), batch inside the execution strategy | Done | Listing and location pipeline tests |
| 4 | Search replica (areas, lines, stations, station lines, postal points), version-checked; consumer queue `search.indexer.location` with retry and DLQ; strict event validation | Done | `LocationIndexingTests`; `Location_imports_reach_the_search_replica_and_set_listing_areas_and_distances` |
| 5 | Listing ↔ station distances (≤ 2 km + 0.5 m), recomputed on listing and station changes under advisory locks; listing area from postal point | Done | Station-moved and pipeline tests; migrations `SearchLocationReplica`, `ListingStationDistanceOrderedIndex` in sync |
| 6 | Location filters (stations, lines, distance options, areas with descendants, postal code, point, viewport), OR with viewport AND, resolution errors (400) | Done | `SearchLocationTests` (4 tests), filter validation cases |
| 7 | `nearest_mrt` sort, `nearestStation` in results (rounded distance, paired colours), proximity in best match | Done | Paging, mixed OR and API tests |
| 8 | `GET /search/v1/transit/stations` and `/lines` | Done | Autocomplete integration and API tests; input validation unit test |
| 9 | Code, security and search reviews | Done | docs/reviews/PHASE_08_REVIEW.md: no critical; 4 high and the medium findings fixed; rest tracked (K-41…K-43, T-31, K-25) |
| 10 | Tests and checks | Done | Build 0 warnings (-p:CI=true); **378/378 tests** (104 integration on PostGIS + RabbitMQ containers); migrations in sync; repository checks pass. CI not run (K-08). Not run against the local stack. No performance claim (K-39, K-43) |
| 11 | Owner approval of Phase 08 | Done | Approved in chat 2026-12-17 (commit `3dbdbde`). Still open: approximate public point (K-33 with K-42) before real listings |

## Phase 07 checklist

Owner scope decisions (2026-12-17): full sync path now (outbox relay → RabbitMQ → Search.Indexer with dedup, retry
and DLQ; reconciliation, rebuild and lag metric in Phase 09); non-location filters now (location, station distances,
`nearest_mrt` and the postal → area link in Phase 08); room filters match any room of an offer; best match scored at
query time against the cursor's `asOf`.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Core outbox relay (`ListingOutboxRelay`): `listing.outbox` → exchange `listing.events`, publisher confirms, mandatory, `FOR UPDATE SKIP LOCKED`, exponential backoff, settings `ListingOutbox:*` | Done | End-to-end pipeline test; broker-down test (commands succeed, rows wait) |
| 2 | Shared RabbitMQ connection in BuildingBlocks (one per process, reused unless closed by the app) | Done | Used by relay, indexer and readiness checks |
| 3 | Search.Indexer host: queues `search.indexer` / `search.indexer.visibility`, retry queues, DLQ, version-checked upsert/delete (`search.index_state`), strict snapshot contract, restart after broker cancel, readiness check | Done | Pipeline tests (publish → pause → resume; invalid → DLQ; failing → 2 retries → DLQ); contract tests against real outbox payloads; concurrent-writer test |
| 4 | Search schema (migrations `InitialSearch`, `SearchTrigramExtension`): `room_listing_index` (active rows only), `index_state`, CHECK constraints, GIN/GiST indexes, generated text columns; runtime role cannot write history or truncate | Done | Migrations in sync with the model; role-privilege tests; DATABASE_DESIGN §4 Phase 07 notes |
| 5 | Search.Application: filter model and validation (SEARCH_FILTER_SPECIFICATION §3.2–§3.9, §4), normalisation and hash, HMAC-signed keyset cursor with `asOf` and max age, search and count services, projection with derived deposit, cost estimates and completeness | Done | 58 unit tests (incl. indexer failure rules) |
| 6 | Read model queries: all non-location filters, 9 sorts with unknown values last, keyset pagination, count, keyword search (full text + indexable trigram `<%`), query-time best match | Done | Filter, boundary, pagination (9 sorts × 6 pages), unknown-last, best-match and score-stability integration tests |
| 7 | `POST /search/v1/listings` and `/count` (API_DESIGN §8): money as strings, no advertiser or address data, 400/409/413/415/429/503 problems, per-IP rate limits, statement timeout | Done | API integration tests through the real Search.Api host |
| 8 | Location filters, station distances, `nearest_mrt`, area link | Not in scope | Phase 08 (owner decision); delivered in Phase 08 |
| 9 | Reconciliation, rebuild, lag metric, DLQ alert and redrive | Not in scope | Phase 09 (K-37) |
| 10 | Architecture rules: Search never references Core, Listing, Location or Reference; those never reference Search; Search.Application knows no infrastructure | Done | 13 architecture tests |
| 11 | Code, security and search reviews | Done | docs/reviews/PHASE_07_REVIEW.md: no critical; 1 high and the medium code findings fixed; rest tracked (K-35…K-40, T-26…T-30) |
| 12 | Tests and checks | Done | Build 0 warnings (-p:CI=true); **341/341 tests** (95 integration on PostGIS + RabbitMQ containers); migrations in sync; repository checks pass. CI not run (K-08). Not run against the local stack (owner runs `check-user-secrets.ps1 -Fix` first). No performance claim (K-39) |
| 13 | Owner approval of Phase 07 | Done | Approved in chat 2026-12-17 (commit `e98840e`). Still open: Search.Api read-only role (K-35), GET form (K-36), stale-freshness cap semantics |

## Phase 06 checklist

Owner scope decisions (2026-12-17): regulatory rules and amenities as a small Reference module with a versioned seed
import; read-only HTTP API (commands in the application layer, write endpoints in Phases 11/13).

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Reference module (src/Services/Core/Modules/Reference): amenity categories, amenities, regulatory rules (country, property type, optional flat type / minimum area, value, effective dates, https source, legal review status); module API with in-process cache; shweeain_core read-only | Done | Unit tests for rule validity, matching (approved only, most specific wins, unknown area never matches a minimum-area rule) and cache expiry/invalidation; integration: core role cannot write 
eference |
| 2 | Versioned reference seed data/seed/reference/reference-v1.json and ShweEain.Core.Tools import-reference | Done | 3 categories, 15 amenities, 4 rules all pending (not enforced, K-29); re-import is a no-op (integration) |
| 3 | Listing domain: Property with rooms; Listing with rental offer (arrangement, price with basis, deposit/agent fee/utilities with explicit unknown, occupancy, lease terms, house rules, amenities), state machine, publication and repost history, domain events | Done | 67 unit tests (Listing and Reference) covering every transition and INV-01…09, INV-11 (INV-10: no unit number stored, K-30) |
| 4 | Compliance policies: occupancy cap across live offers + other residents (INV-06, unknown → flag, no approved rule → flag), HDB owner-staying and minimum lease from rule data (INV-07) | Done | Unit tests; integration with synthetic approved rules; seeded pending rules only flag (integration) |
| 5 | Application services: create property (postal lookup through the Location API), draft, change offer, submit, pause, resume, mark rented, confirm availability, repost (confirmed price/availability, cooldown from config), expire (batch, one transaction per listing), archive, delete draft; moderation service (approve with re-check, reject, remove with reason code) | Done | Integration tests as shweeain_core against PostGIS |
| 6 | Schema listing (migrations InitialListing, ListingPropertyForeignKey): CHECK constraints, INV-02 partial unique index, property row lock for INV-06, ersion concurrency, append-only history (FK RESTRICT, no runtime UPDATE/DELETE), outbox | Done | Concurrent submits (same offer; same property over the cap) publish exactly one; stale write rejected; history cannot be cascaded away; deviations in DATABASE_DESIGN §3 notes |
| 7 | Integration events in listing.outbox (envelope per DOMAIN_EVENTS §2, one event per commit, full snapshot for active listings, visibility priority for hide events) | Done | Outbox assertions in integration tests; relay and indexer are Phase 07 |
| 8 | GET /listings/v1/listings/{id}: 200 active, 404 draft/review/rejected/paused/unknown, 410 rented/expired/archived/removed; no advertiser, property, room IDs or review data | Done | 2 API tests through the real Core.Api host |
| 9 | Synthetic listings: ShweEain.Core.Tools seed-listings (5 listings on the synthetic postal codes; Development + localhost only) | Done (code) | Not run against the local stack (same blocker as Phase 05 row 10) |
| 10 | Architecture rules for Reference and Listing (domain/application isolation; other modules only through their application layer) | Done | 12 architecture tests |
| 11 | Code, security and search reviews | Done | docs/reviews/PHASE_06_REVIEW.md: no critical/blocking; 21 items fixed; rest tracked (K-31…K-34, T-23…T-25) |
| 12 | Tests and checks | Done | Build 0 warnings (-p:CI=true); **248/248 tests**; migrations in sync with the model; repository checks pass. CI not run (K-08) |
| 13 | Owner approval of Phase 06 | Done | Approved in chat 2026-12-17 (commit `8f5d424`). Open decision K-33 (address precision for landed/shophouse) before real listings |

Not in this phase (by design): write endpoints and authentication (11, 13); property edit commands and
property.updated (K-31); media (13); relay, indexer and search (07); unit number (K-30); real listings.

## Phase 05 checklist

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Location module (`src/Services/Core/Modules/Location`: Domain, Application, Infrastructure) hosted by Core.Api (ADR-0002) | Done | Domain has no framework dependencies; Application does not know Infrastructure (architecture tests) |
| 2 | Country configuration: currency, IANA time zone, default languages, postal-code format (data, not code), address format, active flag | Done | Unit tests: format from data, anchored match, unsafe patterns refused, "today" in the country's time zone |
| 3 | Areas (region → planning area → district), transit lines (MRT/LRT, colour, order), physical stations with lines and codes (interchange = one station), future (`opened_on`) and closed (`closed_on`) stations | Done | Unit tests for every invariant; integration: 4 interchanges, line order, open-on-date boundaries |
| 4 | PostgreSQL schema `location` via EF Core migrations (snake_case, PostGIS geography + GiST, CHECK constraints, deferrable per-line uniqueness); runtime role read-only | Done | 2 migrations; run as `shweeain_migrator` acting as `shweeain_owner` in tests; owner, DDL and DML denial tested |
| 5 | Versioned, idempotent dataset import (`ShweEain.Core.Tools import-location`): SHA-256 per version, same file = no-op, changed file needs a new version, older versions refused, whole file rejected on any error, records never deleted | Done | 13 import integration tests (incl. missing fields, swaps/shifts, hierarchy, postal normalisation) |
| 6 | Synthetic dataset `data/seed/location/synthetic-location-v1.json` (no real data, D-08) | Done | 1 country, 6 areas, 4 lines, 20 stations, 5 postal codes in the unallocated 99xxxx range |
| 7 | Public API `GET /location/v1/countries/{code}`, `GET /location/v1/postal-codes/{code}` (address + nearby open stations, straight-line distance, configurable radius/limit/default country), Problem Details with stable codes | Done | 13 API tests through the real host against PostGIS as `shweeain_core` |
| 8 | Code and security review | Done | `docs/reviews/PHASE_05_REVIEW.md`: 0 critical; 1 high + 6 medium fixed; low items fixed or tracked (K-24…K-28) |
| 9 | Tests and checks | Done | Build 0 warnings (`-p:CI=true`); **156/156 tests** (79 unit, 39 integration, 9 architecture, 29 other); repository checks pass. CI not run (K-08) |
| 10 | Import into the running local stack | **Not done** | Needs the migrator password in Core.Tools user-secrets (`check-user-secrets.ps1 -Fix`, owner runs it). Same commands are covered by the integration tests on a fresh PostGIS container |
| 11 | Owner approval of Phase 05 | Done | Approved in chat 2026-12-17 |

Not in this phase (by design): transit search endpoints and the station read model (Search, Phases 07–09);
`location.transit_station_changed` event (K-24); admin editing of master data (Phase 20); real data (D-08).

## Phase 03 checklist

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | .NET 10 solution `src/ShweEain.slnx`, shared build settings, central package versions, `global.json` (SDK 10.0.400) | Done | `Directory.Build.props` (nullable, analyzers `latest-recommended`, warnings as errors when `CI=true`), `Directory.Packages.props` (ASP.NET Core packages kept on 10.0.x) |
| 2 | `ShweEain.BuildingBlocks.Hosting`: Problem Details with correlation ID, `X-Correlation-Id` middleware (validated, forwarded downstream), `/health/live`, `/health/ready`, OpenTelemetry traces/metrics/logs (OTLP export when configured) | Done | 16 tests in `ShweEain.BuildingBlocks.Tests` (incl. invalid IDs replaced; health output leaks no exception details) |
| 3 | `ShweEain.BuildingBlocks.Infrastructure`: validated Postgres/RabbitMQ/Redis settings (no default host or password; start-up fails on missing values) and readiness checks | Done | Tests: missing password and bad ports stop start-up; start-up does not connect |
| 4 | YARP gateway with routes for search and core prefixes; destinations from configuration | Done | 9 tests in `ShweEain.Gateway.Tests` against a real stub service: forwarding, correlation ID end-to-end, unknown and `/admin` routes 404, health served locally |
| 5 | `Core.Api` and `Search.Api` hosts with readiness for their dependencies | Done | 2 + 2 tests: live 200 and ready 503 with the right checks when dependencies are unreachable |
| 6 | Architecture tests | Done | 6 tests (NetArchTest): building blocks don't depend on hosts; gateway and Hosting have no data clients; Core and Search don't reference each other; root namespace; a guard test proving rules can fail |
| 7 | Docker Compose: PostgreSQL 17 + PostGIS 3.5, Redis 7.4.10, RabbitMQ 4.3.4, Keycloak 26.7 (realm import, own database), OTel collector, MinIO (opt-in profile); least-privilege database roles; `scripts/check-env.ps1` | Done | Started and verified 2026-12-17 (row 10). PostGIS pinned by digest |
| 8 | CI: `ci-dotnet` (Release build with warnings as errors, tests, results artefact), `codeql` (C#), Dependabot for NuGet | Written, **not run** | Same commands pass locally: Release build 0 warnings; 35/35 tests (K-08) |
| 9 | Code and security review | Done | `docs/reviews/PHASE_03_REVIEW.md`: no critical or high findings; 16 fixed (incl. least-privilege database roles, Keycloak scope limits, TCP Postgres healthcheck, `.env` check script); 8 deferred with K-entries (K-18…K-23); settings change left to owner (K-22). After fixes: build 0 warnings, 35/35 tests, repo checks pass |
| 10 | Smoke test: stack up, all containers healthy, `Core.Api` and `Search.Api` `/health/ready` = 200 against it | Done 2026-12-17 | Postgres, Redis, RabbitMQ, Keycloak healthy; init script created 4 extensions, 12 schemas, 5 roles; role grants checked in a rolled-back transaction (9/9 as designed); realm imported (PKCE S256 offered); both services ready = 200; gateway on 5110 forwards (collector received 18 spans from 3 services for 6 requests); services refuse to start without passwords |
| 11 | Owner approval of Phase 03 | Done | Approved in chat 2026-12-17 |

Naming note: the shared library is `ShweEain.BuildingBlocks.Hosting` (HTTP defaults + observability) rather than the `Observability` name in `PROPOSED_REPOSITORY_STRUCTURE.md`, because it also carries health endpoints and error handling.

### Phase 03 decisions needed

| ID | Decision | Recommendation |
|---|---|---|
| D-21 | Long-term S3-compatible object storage, since MinIO no longer publishes maintained community images | Decide before Phase 13. For production, the hosting provider's managed object storage (D-16); locally, any S3-compatible image with an active release stream |

## Phase 02 checklist

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| 1 | Git repository and working branch | Done | `feature/shweeain-foundation`; commits `c2f70f3`, `3b34a13` |
| 2 | First commit on `main` | **Not done** | Needs owner authorisation (D-04, K-02) |
| 3 | `.gitignore`, `.gitattributes` (LF; CRLF for PowerShell/`.sln`), `.editorconfig` | Done | Repository root |
| 4 | 13 project agents in `.claude/agents/` | Done | Validated by `scripts/check-repo.ps1` (frontmatter, name, tools, read-only agents, guardrails) |
| 5 | `.claude/settings.json`: ask before push, merge, rebase, hard reset, clean, volume removal; deny reading or writing `.env` | Done | File committed |
| 6 | Conventions: `CONTRIBUTING.md` (branches, commits, review checklist) | Done | Repository root |
| 7 | Repository check script | Done | `scripts/check-repo.ps1`: passes on the repo (66 files, 13 agents). Self-test on a scratch copy with 7 injected faults: all 7 detected, exit 1. The self-test also found and fixed a bug (links in root-level Markdown files) |
| 8 | CI skeleton | Done, **not run** | `.github/workflows/repo-checks.yml` (repository checks + gitleaks), `.github/dependabot.yml`. No remote yet (K-08, K-09); CodeQL deferred to Phase 03 (K-10) |
| 9 | Owner approval of Phase 02 | Done | Approved in chat 2026-12-16 |

## Phase 01 checklist

| # | Deliverable | Status | Document |
|---|---|---|---|
| 1 | Bounded contexts and context map | Drafted | `docs/architecture/BOUNDED_CONTEXTS.md` |
| 2 | Domain model, lifecycle state machine, invariants | Drafted | `docs/architecture/DOMAIN_MODEL.md` |
| 3 | Integration events catalogue and envelope | Drafted | `docs/architecture/DOMAIN_EVENTS.md` |
| 4 | Database design (schemas, key DDL, indexes, retention) | Drafted | `docs/database/DATABASE_DESIGN.md` |
| 5 | Search filter specification (normative) | Drafted | `docs/search/SEARCH_FILTER_SPECIFICATION.md` |
| 6 | MRT search design | Drafted | `docs/search/MRT_SEARCH_DESIGN.md` |
| 7 | Search ranking | Drafted | `docs/search/SEARCH_RANKING.md` |
| 8 | Search performance plan | Drafted (targets only, nothing measured) | `docs/search/SEARCH_PERFORMANCE_PLAN.md` |
| 9 | API design standards and endpoint map | Drafted | `docs/api/API_DESIGN.md` |
| 10 | Security architecture | Drafted | `docs/security/SECURITY_ARCHITECTURE.md` |
| 11 | Threat model | Drafted | `docs/security/THREAT_MODEL.md` |
| 12 | Deployment architecture | Drafted (no infrastructure created) | `docs/architecture/DEPLOYMENT_ARCHITECTURE.md` |
| 13 | ADRs accepted | Done | ADR-0001…0009 Accepted 2026-12-16 |
| 14 | RTM updated | Done | Requirements with a design are now `Designed` |
| 15 | Self-review of Phase 01 | Done — 17 findings (7 high, 6 medium, 4 low), **all fixed in the documents** on owner instruction | `docs/reviews/PHASE_01_DESIGN_REVIEW.md` |
| 16 | Owner approval of Phase 01 | Done | Approved in chat 2026-12-16; Q-1…Q-4 adopted as proposed |

**Not in Phase 01 by design:** no code, no migrations, no infrastructure. The 25 mandatory search scenarios cannot be mapped rule-by-rule until the master instructions are saved in the repository (D-01).

### Phase 01 questions (resolved 2026-12-16: proposals adopted with the Phase 01 approval)

| ID | Question | Proposal | Source |
|---|---|---|---|
| Q-1 | Treat unknown lease terms as "no constraint" in the lease-duration filter? | Yes, labelled on the card | SEARCH_FILTER_SPECIFICATION §3.6 |
| Q-2 | "Include unknown values" toggle in filters? | Not in v1 | §9 |
| Q-3 | Default MRT distance when stations are selected | 1 000 m | §9 |
| Q-4 | Freshness half-life per arrangement | Single 7-day value in v1 | SEARCH_RANKING §6 |
| Q-5 | Max listings per advertiser per page (diversity) | **Withdrawn for v1** — conflicts with stable paging (review R-02) | SEARCH_RANKING §6 |
| Q-6 | Stations and areas together: AND or OR? | **Decided: OR** (owner, 2026-12-16) | SEARCH_FILTER_SPECIFICATION §3.1 |

## Phase 00 checklist (master instructions §38)

| # | Task | Status | Evidence |
|---|---|---|---|
| 1 | Inspect working directory | Done | `D:\DevOps\shweeain-platform` existed and was empty |
| 2 | Git repository present? | Done | Now initialised. Branch `feature/shweeain-foundation`, no commits, no remote (checked 2026-12-16). First commit awaits D-04 |
| 3 | Preserve existing work | Done | Nothing existed. Only new files added |
| 4 | Identify OS and tools | Done | Script run on Windows host, 2026-12-16 |
| 5 | Check .NET, Flutter, Git, Docker, Node | Done | See "Environment assessment". Flutter missing (K-01) |
| 6 | Record missing deps (no installs) | Done | KNOWN_ISSUES K-01 |
| 7 | Project Agreement v1.0 | Drafted | `docs/agreement/PROJECT_AGREEMENT.md` |
| 8 | Competitor feature matrix | Drafted (public pages only) | `docs/competitor-analysis/COMPETITOR_FEATURE_MATRIX.md` |
| 9 | Business requirements | Drafted | `docs/business-requirements/*` |
| 10 | MVP and future scope | Drafted | Agreement §13 |
| 11 | Architecture proposal | Drafted | `docs/architecture/SYSTEM_ARCHITECTURE.md`, ADRs 0001–0009 |
| 12 | Search engine design | Drafted | `docs/search/SEARCH_ENGINE_DESIGN.md` |
| 13 | Implementation roadmap | Drafted | `docs/implementation/IMPLEMENTATION_ROADMAP.md` |
| 14 | Requirements traceability matrix | Drafted | `REQUIREMENTS_TRACEABILITY_MATRIX.md` |
| 15 | Proposed repository structure | Drafted | `docs/agreement/PROPOSED_REPOSITORY_STRUCTURE.md` |
| 16 | Proposed Claude Code agents | Drafted | `docs/agreement/PROPOSED_CLAUDE_AGENTS.md` |
| 17 | CLAUDE.md instructions | Created | `/CLAUDE.md`, `/AGENTS.md` |
| 18 | Unresolved decisions | Listed | Below |
| 19 | Present for approval | Done | Owner approved Phase 00 in chat, 2026-12-16 |

**Still open after Phase 00 (owner actions, tracked as decisions):** trademark and domain checks, manual competitor verification, legal review.

## Environment assessment (2026-12-16)

Run `scripts/check-dev-environment.ps1` on the Windows host (Windows 11 Pro 10.0.26300, 24 logical cores, 31.3 GB RAM, 435 GB free on D:). Raw output: `docs/implementation/ENVIRONMENT_CHECK.txt`.

| Tool | Windows host | Needed for |
|---|---|---|
| Git | 2.55.0 | All phases |
| .NET SDK | 10.0.400 (also 9.0.316) | Backend, Phase 03+ |
| Docker / Compose | 29.6.2 / v5.3.1, engine running, WSL2 backend | Local infrastructure, Phase 02+ |
| Node.js / npm | v24.19.0 / 11.17.0 | Web and admin apps |
| pnpm | **Not found** | Optional |
| Flutter / Dart | Found 2026-12-18: Flutter 3.50.3 stable, Dart 3.14.3 (K-01 resolved). Android NDK r30 installed; Flutter asks for 28.2 (K-60) | Mobile app |
| Android Studio | Found. SDK at `C:\Android\Sdk` (API 37, build-tools 36), `ANDROID_HOME` and `JAVA_HOME` set, licences accepted, emulator `Pixel_10a` (2026-12-18) | Android builds |
| GitHub CLI (gh) | **Not found** | Optional (PRs) |
| PostgreSQL client (psql) | **Not found** | Optional; Docker provides it |
| Xcode (iOS builds) | **Not possible on Windows.** A Mac is needed for iOS builds and signing | Phase 22 |

## Owner decisions (recommendations adopted with Phase 00 approval, 2026-12-16)

The owner approved Phase 00 without changes, so each recommendation below is the working decision. Items that need an owner action (D-01 to D-04, D-08, D-16 to D-20) stay open until that action is done.

| ID | Decision | Recommendation |
|---|---|---|
| D-01 | Save master instructions verbatim in the repository | Yes: `docs/agreement/MASTER_INSTRUCTIONS_v1.0.md` |
| D-02 | Trademark search (IPOS) for TohEain / တို့အိမ် (new name, ADR-0030) | **Done 2026-12-26:** the owner searched IPOS and found nothing similar; TMview (without Singapore) has no such mark. A lawyer has not looked at it: do that before the public launch |
| D-03 | Register toheain.com | **Done 2026-12-26** by the owner at Cloudflare Registrar, paid until 2027-12-26. Server records must be "DNS only" there, never proxied (client addresses, ADR-0028) |
| D-04 | Initialise Git and create GitHub repo `shweeain-platform` (private?) | Private repository. `main` + `feature/shweeain-foundation` |
| D-05 | Approve modular architecture (ADR-0002) | Approve |
| D-06 | Approve PostgreSQL-only search (ADR-0003) | Approve |
| D-07 | Approve Flutter/Riverpod/GoRouter, .NET 10, Next.js, React admin | Approve. Consider building the admin portal in Next.js too (one web stack) |
| D-08 | Transit and geocoding data sources and licences (LTA DataMall, OneMap, data.gov.sg) | Confirm terms. Register API keys yourself. **Decided 2026-12-26 (ADR-0029)** |
| D-09 | SMS / phone verification provider | Defer. Email plus Google/Apple sign-in for the MVP |
| D-10 | AI provider and monthly budget cap | **Decided 2026-12-25:** Claude, model Opus 5.6, US$5 a month, 5 requests a day per member (ADR-0027). The key is not added yet |
| D-11 | Moderation mode: pre-publication review or post-publication | Auto-publish plus risk-based review queue |
| D-12 | Zawgyi input conversion | Detect and offer conversion. **Decided by the owner 2026-12-24: Myanmar Unicode only, no detection or conversion** |
| D-13 | Allow property agents in the MVP? | Yes, with a mandatory CEA registration number |
| D-14 | Lifecycle defaults (30 d / 3 d / 24 h) | Approve as configurable defaults |
| D-15 | Report-handling SLA | 24 h for reports of scam, danger, harassment and offensive content, 48 h for the rest (owner, 2027-01-01; before: 24 h for scam, 72 h for the rest) |
| D-16 | Hosting target and region | Singapore region. Single VM or managed Postgres to start |
| D-17 | Infrastructure budget and availability objective | Decide the budget, then confirm 99.9% |
| D-18 | Mac availability for iOS builds and signing; Apple and Google developer accounts. Owner 2026-12-26: both accounts as an individual, in the owner's own name; Google's verified 2026-12-27, Apple's ready 2026-12-30 (the owner's word). A new personal Google account needs a closed test with at least 12 testers for 14 days in a row before the app can be published | Owner 2026-12-29: has a MacBook to build on and will open the Apple developer account; model and macOS version not known yet |
| D-19 | Legal counsel for the compliance checklist | Engage before Phase 23 |
| D-20 | Bilingual copy review by a native Myanmar speaker | Engage at Phase 04. **The owner reviews the texts (2026-12-24)** in the file made by `scripts/myanmar-review.mjs` |

## Identified risks

| ID | Risk | Impact | Mitigation |
|---|---|---|---|
| R-01 | Very large scope for a small team | Delay | Search Alpha milestone first. Strict phase gates |
| R-02 | Cold start: no listings at launch | No adoption | Free posting, easy repost, sharing to Facebook and Telegram groups, community partners |
| R-03 | Network effect of the incumbent (ShweRooms) | Low switching | Superior search and freshness. Share links back to existing channels |
| R-04 | Regulatory non-compliance by advertisers | Legal and reputational harm | Rule data, declarations, moderation, legal review |
| R-05 | Scams and fake listings | Trust loss | Verification tiers, reporting, rate limits, duplicate detection |
| R-06 | Myanmar text search quality | Poor relevance | Structured filters first. Evaluate a tokeniser later |
| R-07 | iOS build needs macOS | Release blocked | Mac or cloud Mac CI (e.g. GitHub macOS runners) |
| R-08 | Operational complexity (Keycloak, RabbitMQ and so on) for one operator | Outages | Modular deployment, managed services where affordable, runbooks |
| R-09 | Data licensing for MRT and geocoding | Legal | Official sources with attribution |
| R-10 | AI cost overruns | Budget | Quotas, caching, template fallback |
