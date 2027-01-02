# Changelog

## [Unreleased] — 2026-12-26 · Mobile beta, Android part (Phase 22)
### Fixed
- The download by link for suspended members has the saved rooms and searches too (K-204).
- Staff portal: when saving is refused, what was typed stays in the form, in every form; confirmations are ticked anew. When somebody else saved first, the fields show the current values and below them what the form said (K-187, K-189).
- App: with large text on a small phone, the tab names "Messages" and "Account" no longer break in the middle of the word; titles of unread chats and notifications are bold in Myanmar too.
- App, map: the large map of an ad asked for the rooms of almost the whole country first (found and corrected with iPhone build 9; in Android versions 35 and 36). Turning the phone looks for the rooms that come into sight and keeps the ad or the chosen price there; a screen reader reads one full stop between the sentences below the map.
- App, map: a tap on an icon with several rooms always does something: it pulls them apart or opens their list (rooms in neighbouring squares stayed stuck; found with iPhone build 8, in Android version 33 too). The card of a room goes when a group is tapped; held sideways, the chosen price is whole.
- App with a screen reader: a chat message is one stop (who, text, time); a new message, the card of a tapped price on the map and the number of rooms are said when they appear; unread numbers are heard once; the map has a name; the gear in the notifications says "Notification settings" (K-179).
- The emulator test counts only when the test itself reported its end; `flutter drive` also ends well when the app is closed from outside (found 2027-01-02).
- App: on a phone held sideways the keyboard hid the text field, because title and tabs took the rest of the screen; they now step aside while typing. "Show rooms" no longer covers the station found, and dragging these pages closes the keyboard.
- App builds left `app_localizations.dart` unformatted, which failed the app check of `94b2b58` on GitHub; the release and emulator scripts now run `flutter gen-l10n` at the end. After any other build run it before a commit.

### Security
- Search: a map area (`viewport`) no longer finds landed houses, shophouses and other property, in results, the count and saved-search alerts; their ads name only the town, and moving the edges of the area showed in which 150 m square the home is (K-228, T-23, T-31).
- Search: the same homes are no longer found by a point or a postal code, and their nearest station is named without a distance in the search API, the app and the website. A station finds them within 1 km or not at all; the order "nearest" puts them last (K-229). The website must go on the server before or together with search.
- Website and portal: the address that resized photos and kept copies (`/_next/image`) is closed; pictures for shared links are drawn one at a time and have a lower limit (T-115).
- Limits for the WhatsApp address, for photos read from the API and for whole IPv6 networks (T-116, T-117); every API answer says `X-Content-Type-Options: nosniff`; the portal's sign-out address for Keycloak is closed to the internet (T-118).

### Changed
- New icon, two homes together, on Android, iPhone, website, shared links, sign-in page and in the store pictures (ADR-0030). The lawyer's trademark check is done (owner, 2027-01-02). On the iPhone the share buttons have Apple's share sign.
- App, Android: English text is in Inter (SIL OFL 1.1) instead of Roboto, which is no longer in the app. Myanmar text stays Noto Sans Myanmar, the iPhone keeps Apple's font. Google Play pictures made again (not uploaded).
- App: an ad opens at once with the photo, price and title from the results while the rest loads; photos stay on the phone for three days, so they show again without a download.
- Search engines: `SEARCH_ENGINES=allow` in the server's `.env` lets them show the website on launch day; empty means no, as before.
- Reports: harassment, offensive content and the new reason "Danger or threat" (ads, requests, chats) are urgent like scams: first in the staff portal and due within 24 hours; the others are due within 48 hours instead of 72. Migrations `ReportReasonDanger` (Admin, Messaging).
- Search is quicker when many people search at once: an area alone reads the ads once instead of twice, and one search uses one database process (K-184).
- Website: several stations and areas can be searched together. Each chosen place is a tag below the search bar with a ✕, and what is typed next is added; before, it took the place of the first (K-71).
- Search filters: "For gender" stands directly below the room type, and in the app it is open from the start; people overlooked it further down.

### Added
- App: the large map of an ad highlights the ad and shows the other rooms close by with their prices; a tap on a price shows its card, a tap on the card opens that ad, going back leads to the same map; "Search this area" works there too (ADR-0034).
- App: an ad shows the area of the room and its nearest station on a map inside the app, small in the page and on the whole screen after a tap; the results can be seen on a map with their prices, a card for each, and "Search this area" (ADR-0034; new packages `flutter_map` and `latlong2`). Map pictures are fetched four at a time, only for the place shown, and kept on the phone. Without positions from the server the old link to the browser stays.
- Search API: `approximateLocation` of an ad (centre of its 150 m square; `null` for landed houses, shophouses and other property) and `nearestStation.location`.
- Website: up to three similar rooms under an ad (same station, a quarter less to a quarter more, as in the app) and a link that shows the nearest station on a map.
- Staff portal: feedback from the website can be deleted for good; the audit log keeps who and when, not what was written.
- Staff portal, Settings: days after the move-in date, most days online (room ads and requests), days before we ask whether the room is still available, and days to answer. Needs migration `AdRuleDays`.
- App: each new message in a chat gets up to three answers to tap, for both people. They are chosen on the phone by words in the message (English and Myanmar), for an advertiser also from the ad; a tap only fills the field (K-226).
- App: a ready-made question that the ad already answers shows what the ad says.
- App: photos of an ad go up two at a time with "x of y"; photos that did not arrive wait with "Try again" and "Leave out", also after changing the step, and publishing waits for photos on their way.
- App: up to three similar rooms under an ad (same station, same way of paying, a quarter less to a quarter more). Not counted in the search statistics.
- App: "Show on map" beside the nearest station opens the station in Google Maps, never the home (K-225).
- App: without internet the home page shows the rooms of the last time with their time, and an ad from a list shows what is known (K-224).
- Errors inside the app are reported to our own server without saying whose phone it was, and listed in the staff portal under "App errors"; erased 90 days after they last happened. Privacy notice and the stores' data answers changed. Migration `AppErrors` (Admin), section `AppErrors`, `Retention:AppErrorDays` (T-119, K-223).
- The nearest MRT station is on every ad page, also when it was opened from a link, a notification or a chat, and on the website.
- Ads and room requests whose text seems to name a person wait for a moderator (`name_in_text`, setting `PersonNames`), in English and Myanmar. The app's hints ask members to leave names out.
- Launch plan and ready-made support replies in English and Myanmar (`docs/operations/`).
- App Store: checklist, notes for Apple's reviewer and rules for answering reports (`docs/store/app-store/SUBMISSION.md`), draft.
- Three optional details in room ads: couples (welcome, not possible), air-con use (any time, certain hours only) and floor (low, middle, high). Asked in Post, shown on the ad page in the app, on the website and in the staff portal, written by "Write it for me", and in the data download. Search filter "Couples welcome" under "People" in the app and on the website. Migrations `OfferMoreDetails` (Listing) and `OfferCouples` (Search); run `rebuild-search-index` once afterwards. Needs the server before the app (version 28) (K-207).
- Test instructions for the iPhone app in English and Myanmar (`docs/store/TESTER_IPHONE.md`).
- Staff get an e-mail when ads, room requests, reports, appeals or website messages wait in the portal: numbers and a link, no names or texts. Settings `StaffNotices`; on the server `ALERT_EMAIL`, `STAFF_NOTICE_MINUTES`, `STAFF_NOTICE_QUIET_FROM`, `STAFF_NOTICE_QUIET_UNTIL`. Migration `StaffNotices` (Admin) (K-219).
- Two e-mails about deleting an account: when it is asked for (dates, how to keep the account) and when it is done (Apple's guidance asks for that one). Website and app say that the second one comes (K-218).
- Filter for offensive words in English and Myanmar (setting `OffensiveWords`): ads and room requests with one wait for a moderator (`offensive_word_in_text`), a chat message with one is not sent or edited in (`messaging.message_offensive`). Privacy notice says so (K-217).
- App: why a message was not sent stands below the text until it is changed; before, a notice covered the text and the Send button.
- Deleting an account also ends its "Sign in with Apple" at Apple: Keycloak add-on `end-apple-sign-in`; Keycloak now keeps Apple's token for this purpose only; privacy notice changed (K-49). Run `apple-sign-in.sh on` once after the update.
- The Apple button is black on light pages and white on dark ones, in Apple's sizes.
- iPhone: room links open the app (`apple-app-site-association`, listing pages only), own version numbers (`ios` in `GET /profile/v1/app-versions`, `app-version.sh iphone …`) and update texts that name the App Store.
- Phone notifications of chat messages show the ad's cover photo alone, without writing on it, and none when the ad has no photo. The server also sends pictures in the form an iPhone needs.
- iPhone app: builds and runs on a real iPhone, with TohEain's icon and start screen, sign-in, notifications, website pages, version number and room links (once the website allows them).
- App on both systems: whole tab names with large text, the "Show … rooms" button stays above the keyboard, and screen readers hear "Loading" and that cards can be opened.
- Phone notifications of chat messages show the ad's title and the beginning of the message instead of "New message", never the sender. Switch "Show message text" in the app's notification settings, on by default; privacy notice changed (ADR-0017). Migration `MessageTextInPushes` (Notification). Needs the server before the app.
- Search filter "For gender" (Any, Male, Female) in the app and on the website: a room for both fits either choice, an ad that does not say is left out. Room cards say "Male only" or "Female only". Migration `OfferGender` (Search); run `rebuild-search-index` once afterwards. The app needs the new server before it can use the filter.
- Post: "For gender" with Male, Female or Both (one choice, optional), shown on the ad page in the app, on the website and in the staff portal. "Write it for me" begins the title with "Looking for a male / female roommate in …" for Male or Female, not for Both. Terms of use version 2 allow this one statement; members accept again. Migration `OfferForGender` (Listing). Needs the server first, then app version 22.
- Chat in the app: pin up to five conversations to the top of the list, and mark messages with a star to find them again under "Starred messages" (star at the top of the Messages tab); a tap opens the chat at that message. Only the person sees their pins and stars; both are in the data download. Migration `ChatPinsAndStars` (Messaging); settings `Messaging:MaxPinnedConversations`, `StarredPageSize`. Needs app version 22.
- Sign in with Apple: Keycloak add-on `apple-identity-provider` 1.18.0, button in both languages, `apple-sign-in.sh on|off`, privacy notice (K-49).
- Website: English pages no longer load the Myanmar font (165 KB) for the one word in the language link; the word is drawn. The font still loads as soon as a page shows Myanmar text.
- Website: room cards get their photos as WebP (`/photos/{id}/card`), the same pixels in about half the bytes; browsers without WebP get the JPEG. Measured on a phone-sized search page with the live rooms: photos 175 KB instead of 356 KB.
- App and website: in its first seven days an ad says how long ago it was posted, after the date ("Listed Dec 29, 2026 (18h ago)"); a repost starts the count again. The website's cards now show the listing date like the app's.
- App: ready-made first questions on the "New message" page (five about a room, three for a room request, in both languages). A tap puts one into the message, a second tap takes it out; the person can change it and sends it themselves.
- Website: on wide screens the coloured header, the town picture and the search band are as wide as the content, not the whole window.
- Website: our own banner "Post it free in the TohEain app" on the home page and after the rooms of the search page; it leads to the help page and counts nothing.
- Website: a feedback form in both languages (`/{lang}/feedback`, linked at the bottom of every page; topic, text, optional screenshot and e-mail address, no account), and a page "Feedback" in the staff portal to read it and mark it as done. Erased after 180 days with the screenshot. Migration `Feedback` (Admin), gateway route `core-feedback`, settings `Feedback:*` and `Retention:FeedbackDays` (K-215).
- Advertisers confirm a WhatsApp number by sending us a WhatsApp message, and ads that offer it get a WhatsApp button in the app; the website says that the advertiser answers there too. Off until the owner's Meta account is ready: settings `WhatsApp:*`, `docs/operations/WHATSAPP_SETUP.md` (ADR-0033, K-214).
- Chat in the app: a long press on a message offers six emoji reactions, reply (with the quoted message), copy, and "Delete for me" (the other person still sees it). Reactions appear live and send no notification. Your reactions are in the data download.
- Chat in the app: your own message can be edited for 15 minutes (marked "Edited") or deleted for everyone ("This message was deleted" stays). A report still shows staff every version; the privacy notice says so.
- Website: header and search like the app: its colours, logo and town picture, one search bar for station, area, postal code or words, and all other filters behind a button that says how many are in use. The home page shows the newest rooms.
- Ads and room requests end 30 days after posting or 7 days after the move-in date, whichever is later, at most 90 days after posting. Settings `DaysAfterMoveIn`, `MaxValidityDays` (K-213).
- Advertisers are asked every 14 days and on the move-in date whether the room is still available; without an answer in 7 days the ad is paused, and one tap brings it back. Migration `AvailabilityCheck`; settings `Listing:AvailabilityCheckDays`, `AvailabilityAnswerDays`, `AvailabilityCheckMinDays`. Buttons in the app from build 20.
- App and website show "Available now" once the move-in date has come. The website's page for an ended ad offers other rooms in the same town.
- The website runs as two copies on the server (`WEB_COPIES`), and its long station and area lists are made once instead of for every page (K-184).
- App: the picture at the top of the home page is about a quarter lower (100 instead of 132), so more of the first room shows.
- Load test for the server with invented ads in a closed copy: `infrastructure/server/load-test.sh` (K-184).
- Room ads in HDB flats pass when the owner does not live in the flat; the question must still be answered. New problem code `listing.owner_staying_required` in place of `listing.hdb_owner_must_stay` (K-212).
- App: "Write it for me" leaves the flat type out of a room's title when a station is known: "Common room near Serangoon".
- A gentle, read-only speed check of a running site (`tests/performance/live-check.mjs`) and the first report from the test server (K-184).
- Website: a page "Help and safety" (`/{lang}/help`) in both languages: finding and posting rooms, staying safe from scams, what to do after a scam, reporting and blocking, the account, and where to write. Linked in the footer and, from build 20, in the app's Account tab.
- Tenants can always write to the advertiser of a room ad in the app: the chat is part of every ad and no longer a choice; other contacts are extra (K-211). Existing ads get it with migration `ChatAlwaysOffered` (Listing). Room requests too: migration `WantedChatAlwaysOffered` (Wanted).
- The badge "Contact verified" is honest: it is now "Contact number confirmed" and only on ads that offer a contact the advertiser confirmed with a code and shows; a confirmed e-mail address no longer earns it. The ad page says that person and room were not checked. Until codes can be sent (D-09) no ad has it, the search filter for it is hidden, and the app says that tenants do not see unconfirmed contacts (K-79, K-211). Migration `ContactChannels` (Search).
- Security: the account Core.Api uses at Keycloak can no longer give roles or change staff accounts. Run `infrastructure/keycloak/limit-account-admin.sh` once on every server (`undo` takes it back). `add-staff.sh` protects new staff before they get a role; new `remove-staff.sh`. Role changes are kept in Keycloak's admin events for 90 days (K-54, K-141).
- Limit on opening ads (120 a minute, 3,000 a day per member or address) and on sitemap pages, which are now reused for 5 minutes; settings `ListingRateLimits:DetailsPerMinute`, `DetailsPerDay`, `Search:SitemapRequestsPerMinute`, `SitemapCacheSeconds` (K-87).
- App (from build 20): a notice when a newer version is in Google Play, with "Update" and "Not now", and a page in place of the whole app when a version is too old to be used. Anonymous `GET /profile/v1/app-versions`; settings `AppVersions:Android:NewestBuild` and `OldestBuild` (0 = say nothing), changed on the server with `infrastructure/server/app-version.sh`.
- Phone notifications say more: price with its basis, nearest MRT, title and picture of the room; which ad a message, reminder or decision is about and the day an ad expires; the daily summary names the first three rooms. Never who wrote a message or what it says. No app update needed. Privacy notice changed.
- Website: a picture for shared links (`/previews/{lang}/{id}.jpg`): cover photo, price with its basis, nearest MRT and logo; one of our own for ads without photos and for the other pages. The site name is in the preview. `robots.txt` lets the preview readers of social media in while search engines stay out. New `GET /search/v1/listings/{id}`; `sharp` is now a direct dependency of the website.
- App and website: the ad page shows when the ad was posted (or reposted), its ad number and, from 10 on, how often it was viewed (`Listing:PublicViewsFrom`). "My ads" shows the number; the staff portal finds an ad by it. Migration `ListingNumber`.
- App and website: "Search words" in the filters. Every word must be in the title, the town name or the name of an MRT station within 1 km; the words are shown above the rooms and removed with one tap (K-71). Server: town names are searched too, one shared word is no longer enough, and similar Myanmar words are no longer mixed up; `Search:KeywordSimilarity` 0.5.
- App: "My ads" and "My room requests" are rows with their names on the Post and Account tabs, no longer icons without a name.
- Sign in with Google for an address that already has an account: a clear page "Check your email" with "I opened the link, continue" and "Use my TohEain password instead", in place of Keycloak's page with only "Try Another Way"; it says when nothing was confirmed yet. Sign-in pages opened from an e-mail show their next step as a button.
- Server: `restore.sh` puts a backup onto a new server, for practice (cut off from the internet, no e-mails) or for real; `Core.Tools unit-numbers-verify`; setting `DELETION_WORKER_ENABLED` (K-196).
- App in Myanmar: the appearance choices are called "Light theme" and "Dark theme".
- For testers: a list of what to try (`docs/store/TESTER_CHECKLIST.md`); store pictures renewed; the emulator test searches near a postal code.
- Website: a limit of 120 pages and 600 photos and background requests a minute for each visitor, with a short page to wait on in both languages (K-85). Long lists of links no longer load every page behind them ahead.
- Website: the API's request limits count each visitor, no longer the whole website as one (K-85).
- Public ads of landed houses, shophouses and "Other property" show the town instead of street and building name, in app, website and API (K-33). Staff still see the full address.
- App and website: search near a postal code, for example of the workplace or school: within 1, 2, 3 or 5 km, the nearest rooms first, with the approximate distance on each room. New `POST /location/v1/search-points`, sort `nearest_point`, `distanceFromPointM`; settings `Location:OneMap:SearchersPercent`, `ADDRESS_LOOKUPS_SEARCH_PERCENT`. Migration `AddressLookupsBySearchers`.
- Registrations whose e-mail address nobody confirmed are deleted after 7 days (`Profile:UnconfirmedAccountDays`, 0 = never); the privacy notice says so.
- Sign in with Google, prepared and off: `infrastructure/server/google-sign-in.sh`, settings `GOOGLE_CLIENT_ID` and `GOOGLE_CLIENT_SECRET`, Myanmar texts, a sentence in the privacy notice. Fixed on the way: after Google everybody but staff would have been refused.
- Sign-in pages look like the app: its colours, logo and town picture, light and dark.
- App and website: ads without photos say "No photo available" where the photo would be.
- Staff portal: "Remove photo" takes one photo out of an ad with a reason; the ad stays, the member is told.
- App: "Blocked people" in the Account tab: who is blocked, shown by the conversation, and unblocking (K-134). `GET /profile/v1/me/blocks` has `conversation`.
- App (Android): links to a room on the website open in the app when it is installed; server setting `ANDROID_CERT_SHA256`.
- App: an icon on a room's photos shows them large over the whole screen: swipe, zoom with two fingers or a double tap, close with × or the phone's back button.
- Website: an icon on the ad page enlarges a photo in a window of a fixed size over the page; a click on the photo itself opens nothing. The arrows stay (pale) at the first and last photo, so one click too many no longer opens the photo or the ad.
- Website: the photos on the ad page can be swiped like on the cards (before: a grid).
- Website: large photos on the result cards that can be swiped, with arrows for a mouse and the position; up to three cards beside each other. Only the cover is fetched until somebody touches the photos.
- App: a header picture on the home page, drawn by the app itself: homes along an MRT line, with the search bar on its edge.
- App: Roboto (Apache 2.0) is part of the app. Android 17 does not offer it by name, so English text appeared in the Myanmar font and stood too high beside icons; letters now stand in the middle of their line in both languages.
- Database image `postgis/postgis:17-3.7` (PostgreSQL 17.12, PostGIS 3.7.0) for local services, server, tests and load test; an existing database needs `infrastructure/database/upgrades/postgis-17-3.7.sql` once.
- App: a room's photos can be swiped on the card in search results, home page and saved rooms, with the position ("2 / 5"). Search results have `photoIds` (migration `ListingPhotoIds`; run `rebuild-search-index` once afterwards).
- Website: the same search filters as the app, and a choice of region or town.
- App: search filters for bathroom, furnishing, bed, people moving in and sharing, smoking, visitors, pets, owner living there, advertiser type, contact verified and photos. "Find rooms" from a room request now also uses its group size and sharing limit.
- Tests: the real app on an Android emulator against the real services, with one command (`node scripts/e2e/run.mjs`).
- Server: one daily limit on new address lookups for all members together (`Location:OneMap:SearchesPerDay`, 500), with an e-mail alert at 80%.
- App: the chosen language and light or dark mode stay after the app is closed (K-59).
- App: room page with price first, a panel of key facts, "Read more" for long descriptions and facts in columns; own drawings on empty pages, with "Look for rooms" where there was no way on.
- App: filters in groups that open and close, ticked and summed up when in use; MRT stations listed by line, with "All stations of this line".
- App: home page with one search bar, "Continue your search" (last searches, kept on the phone only, removed at sign-out) and the newest rooms; one page for choosing MRT stations, lines or areas (now found by name) with recent and saved searches. The results moved to their own page.
- App: new room cards (large cover photo with photo count, heart on the card, larger price, facts with icons, listed date); the results show how many rooms were found.
- Real MRT and LRT stations and towns of Singapore; addresses of postal codes from OneMap when an account is set; source notice in app and website (ADR-0029).
- App: the postal code step says exactly what an ad shows of the address.
- Second copy of the backups on another computer: `fetch-backups.sh`, `send-backups.sh`.
- Suspended members can download or delete their data: staff find the account by e-mail address and send a link to it; new website page `/{lang}/my-data`, settings `DataLink` and `Email`, migration `DataLinks` (K-203, ADR-0032).
- Staff steps for personal data requests by e-mail (`docs/compliance/DATA_REQUESTS.md`, K-169).
- Reports: an ad that is paused, rented or deleted can still be reported by people who wrote about it or opened its contact details; "Report this ad" in the chat menu and on the page of a hidden ad (K-162).
- Privacy notice: names the record of accepted terms and declarations, the advertiser type and the CEA number (K-200).
- Staff portal: "Find ads" lists all ads by state, with search by words, link, ad ID or account ID (K-202).
- App: "Message in the app" opens the conversation already started about an ad, with its messages; the account tab shows the signed-in address and the app version (K-201).
- New app icon; scripts for the upload key and the signed Android release build.
- Test server for the beta in `infrastructure/server` (ADR-0028): https, generated secrets, staff and backup scripts. Running since 2026-12-26 on DigitalOcean, Singapore.
- Setting `Proxy:TrustedNetworks`: limits go by the visitor's own address behind a proxy.
- Privacy notice on the website (`/en/privacy`, `/my/privacy`), linked from the footer, the sign-in and registration pages and the app's account tab. The operator's name comes from `SHWEEAIN_OPERATOR_NAME`; without it there is no page.
- Terms of use and content rules (`/en/terms`, `/my/terms`), linked from the footer, the sign-in pages and the app. Members accept them in the app before they first post, upload or write; the server enforces it (`Profile:TermsVersion`, ADR-0031, migration `ProfileTerms`).
- Server: `check-server.sh` checks services, addresses, certificates, disk, memory, backups and stuck messages every 5 minutes and writes an e-mail about problems.
- Store screenshots in English and Myanmar, made by `scripts/store/screenshots.sh` with invented ads and drawn rooms.
- Drafts: Google Play listing, data safety answers, privacy notice.
- Phone notifications in the Android app (Firebase): permission after sign-in, a tap opens the right screen, none after signing out. Off until the owner's Firebase project is set up (`docs/operations/PUSH_SETUP.md`).
### Changed
- The data download is named TohEain (file name and README), no longer ShweEain.
- App: a conversation left open no longer marks new messages read while the app is in the background, and the app keeps no connection there.
- App: the notification settings explain phones that stop apps in the background, with a button to the phone's settings.
- Message notifications: a conversation that stays unread notifies again with the next message once 15 minutes have passed (`Messaging:NotifyAgainAfterMinutes`, migration `MessagingNotifiedTimes`). Messages of one conversation held back at night arrive as one notification.
- App, posting an ad: required questions are marked, the last page names every missing answer and leads to the question and back. One number out of range (such as a deposit of 500 "months"), or a long Myanmar title, stopped every later answer from being saved without saying so; both are fixed. An offer of a room now covers exactly one room, as the server requires, and rent choices that cannot be published are not offered.
- `scripts/backup/drill.sh --set` practises a restore with an existing backup set and the real key.
- Server: `scripts/backup/windows-second-copy.ps1` sets up the nightly backup and a second copy on a Windows computer.
- App: contacting yourself about your own ad now says so instead of "The message was not sent".
- App: the unit number could not be typed: the field emptied itself after every key until the number was complete. Found by the owner on a tablet.
- App: the codes of MRT lines (such as NSL) are no longer cut off in the station picker.
- **New name: TohEain (တို့အိမ်)** in app, website, portal, sign-in pages, e-mails and store texts; app ID `com.toheain.app` (ADR-0030). Existing Keycloak: add the new redirect by hand.
- Sign-in server: e-mail login and STARTTLS can be set. Search services no longer log every SQL statement.
- Backup can use the tool from its container (`SHWEEAIN_TOOLS_COMPOSE_SERVICE`).

## [Unreleased] — 2026-12-26 · Statistics: "not counted yet"
### Changed
- Staff portal: days before search counting began say "not counted yet" instead of "fewer than 10".

## [Unreleased] — 2026-12-26 · Draft list and last typed text in the app
### Fixed
- App: "Write it for me" left both titles empty, without a word, while "What are you renting out?" was not answered. It now takes the title from the kind of room, or says that more answers are needed and keeps the own title.
- App: text typed right before leaving the ad wizard is saved, and the draft list shows the current title.

## [Unreleased] — 2026-12-25 · AI help with room ads (Phase 18)
### Added
- App: AI can write title and description, translate between Myanmar and English, and make a text easier to read. The advertiser checks it before it is used. Off until an AI key is set on the server; the free template keeps working.
- App: the text step lists useful questions that are not answered yet (without AI).
- Portal: AI help on or off, monthly budget and requests per day, with this month's cost.
- `/ai/v1/status`, `/ai/v1/listing-text`, `/admin/v1/settings/ai`; settings `Ai` and `Retention:AiRequestDays`; schema `ai` (`03-ai-schema.sh` once on an existing database).

## [Unreleased] — 2026-12-25 · Up-to-date bell and own pages in the app
### Fixed
- App: the notification bell shows new notices without a restart, and the owner's room requests and ads show their current state when opened or shown again.

## [Unreleased] — 2026-12-25 · Nearest MRT for rooms found by area
### Changed
- Search: in a search with stations and areas, a room found only by its area shows its nearest MRT station within 2 km. The rooms found and their order stay the same.

## [Unreleased] — 2026-12-25 · PostgreSQL 17.11, PostGIS 3.6 and Mailpit 1.35.1
### Changed
- Local services and tests use `postgis/postgis:17-3.6` and `axllent/mailpit:v1.35.1`. Existing databases need `infrastructure/database/upgrades/postgis-17-3.6.sql` once (docker README).

## [Unreleased] — 2026-12-25 · Areas in Room Wanted ads and the app's search
### Added
- App: choose regions and towns in the room search and in a Room Wanted ad (up to 5). A room matches near a chosen station or in a chosen area.
- `GET /search/v1/areas`; `areaIds` and `areas` in the criteria of `/wanted/v1`; setting `Wanted:MaxAreas`; the staff portal shows the areas.

## [Unreleased] — 2026-12-25 · Amenities in Room Wanted ads (approved by owner 2026-12-25)
### Added
- App: tick up to 10 amenities you would like in a Room Wanted ad; owners see them on the ad. Rooms that do not state them still match.
- `preferredAmenityIds` in the criteria of `/wanted/v1`; setting `Wanted:MaxAmenities`; the staff portal shows them.

## [Unreleased] — 2026-12-25 · Rejecting several ads together (approved by owner 2026-12-25)
### Added
- Portal: tick up to 20 ads in a review queue and reject them together with one reason, after a confirmation page (ADR-0026).
- `POST /admin/v1/listings/reject` and `/admin/v1/wanted/reject`; `bulkLimit` in both queues; setting `Admin:BulkLimit`.

## [Unreleased] — 2026-12-25 · Appeals (approved by owner 2026-12-25)
### Added
- App: the owner of a removed ad or room request sees why it was removed and can ask once, within 30 days, that somebody else looks again (ADR-0025).
- Portal: page "Appeals", a form on the user page for appeals sent by e-mail, and open and overdue appeals on the dashboard. The person who made the decision cannot answer the appeal.
- Sign-in page: an address to write to for suspended accounts (`SUPPORT_EMAIL`, `APPEAL_DAYS`).
- Settings `Admin:AppealDays`, `Admin:AppealResponseHours`, `Retention:ClosedAppealDays`; gateway route `core-appeals`.
### Fixed
- Search.Api no longer reports an error when it is stopped twice at once.

## [Unreleased] — 2026-12-25 · Amenities on the website (approved by owner 2026-12-25)
### Added
- Website: "Amenities" on the ad page, and an amenity filter on the search page (`amenity` in the address).

## [Unreleased] — 2026-12-25 · Statistics page in the staff portal (approved by owner 2026-12-25)
### Added
- Portal page "Statistics" for admins: searches per day and the most searched stations, lines and areas, new ads, rentals and reports (ADR-0024); permission `statistics.view`; settings `SearchStatistics` and `Statistics`.
- `counted=false` on `POST /search/v1/listings`; the website's MRT pages use it.
### Security
- Only daily numbers are stored, never who searched or what they typed; search numbers below 10 are not shown.

## [Unreleased] — 2026-12-25 · Settings page in the staff portal (approved by owner 2026-12-25)
### Added
- Portal page "Settings" for admins: days online, repost wait, reminder, review, and the limits on drafts, photos and open ads (ADR-0023); permission `settings.manage`; setting `AdRules:RefreshSeconds`.
- `GET /listings/v1/limits`; the app shows the current photo limit.
### Changed
- The photo limit is checked when publishing and editing. Drafts can be saved with more photos, and an ad keeps the photos it has when the limit is lowered.

## [Unreleased] — 2026-12-25 · Amenities in the app (approved by owner 2026-12-25)
### Added
- App: optional "Amenities" step when posting and editing an ad, an "Amenities" section on the ad page, and an amenity filter that saved searches keep.
- `GET /listings/v1/amenities`; `reference-v3.json` with Myanmar names (drafts).
### Changed
- The draft check says which question an unknown or hidden amenity belongs to.

## [Unreleased] — 2026-12-25 · Master data editing in the staff portal (approved by owner 2026-12-25)
### Added
- Portal pages to add and correct MRT stations, lines, areas and amenities; permissions `masterdata.view` and `masterdata.manage` (ADR-0022).
- `--overwrite-edits` for `import-location` and `import-reference`.
### Changed
- An import that would undo a change made in the portal is refused and names the records.
- Names with control or direction characters are refused in datasets too.
### Fixed
- CI: warnings of the script check that stopped `restore-drill` before the drill; the portal's list pages were too wide at 320 px with Linux fonts. The 320 px test now also uses the wider text spacing of WCAG 1.4.12.
### Database
- Migrations `PortalEditing` (location, reference): `edited_at` and narrow write rights for the Core role. Run `migrate` before starting Core.Api.

## [Unreleased] — 2026-12-25 · Phase 21 Quality (approved by owner 2026-12-25)
### Added
- Tests of whole journeys across all services (`JourneyTests`), of error answers and of what logs contain.
- Coverage check in CI: at least 80 % in Domain and Search projects (`scripts/coverage.mjs`).
- Acceptance tests (`docs/testing/ACCEPTANCE_TESTS.md`).
### Fixed
- Changing `Notifications:RetryDelaySeconds` or `AdminEvents:RetryDelaySeconds` stopped alerts, message notifications or conversation reports on an existing broker (K-186).

## [Unreleased] — 2026-12-25 · Phase 21 Performance (approved by owner 2026-12-25)
### Changed
- Station searches sorted by best match or distance are about four times faster (K-48).
- Saved-search alerts are matched in seconds with 10,000 saved searches (K-121).
- The gateway compresses JSON answers (Brotli, gzip).
- Website and sign-in pages load a 169 KB Myanmar font instead of 785 KB.
### Added
- Benchmark options `-Reuse`, `-Gateway` and `-Sync`; `apps/web/scripts/measure-pages.mjs` and `pack-font.mjs`.
### Fixed
- First start of RabbitMQ on an empty volume (K-177).

## [Unreleased] — 2026-12-24 · Phase 21 Disaster recovery (approved by owner 2026-12-24)
### Added
- `scripts/backup`: encrypted backup, restore into an empty stack, age and damage check, restore drill (ADR-0021).
- Core.Tools commands `outbox-replay`, `photos-export`, `photos-import` and `photos-verify`.
- CI workflow `restore-drill`; runbook `docs/operations/DISASTER_RECOVERY.md`.
### Local setup
- Core.Tools needs `Media:S3:SecretKey`: `pwsh ./scripts/check-user-secrets.ps1 -Fix`.

## [Unreleased] — 2026-12-24 · Phase 21 Accessibility (approved by owner 2026-12-24)
### Added
- App: screen readers say who wrote each chat message.
- Accessibility tests for every app screen, and for narrow or zoomed windows on the website and in the portal.
### Changed
- App: with large text, buttons, notices and filters scroll with the page instead of covering it (K-146). Titles and field labels are no longer cut off.
- App: the budget and its price basis in a room request stand below each other.
- Website: result lists have a heading for screen readers.
- Admin portal: wide tables scroll in their own box.

## [Unreleased] — 2026-12-24 · Phase 21 Myanmar sign-in pages and e-mails (approved by owner 2026-12-24)
### Added
- Sign-in, registration, password, one-time-code and sign-out pages and the account e-mails in Myanmar (Keycloak theme `shweeain`, K-16). The texts are drafts (D-20).
- The app opens these pages in the language chosen in the app; people can still switch on the page.
- `scripts/myanmar-review.mjs`: an Excel file with every Myanmar text next to the English one, for the review.
### Changed
- Myanmar Unicode only: Zawgyi text is not detected or converted (D-12, ADR-0009).
- The admin portal always asks for the English sign-in page.
### Local setup
- Existing stacks need the steps "Myanmar sign-in pages" in `infrastructure/docker/README.md`.

## [Unreleased] — 2026-12-24 · Phase 21 Data export and account deletion in the app (approved by owner 2026-12-24)
### Added
- "Your data" in the app: download a copy, delete the account, or keep it while a deletion is planned (ADR-0020, K-159).
- `POST /profile/v1/me/export` and `GET /profile/v1/account-policy` (API_DESIGN §18).
- Website page `/my/account-deletion` and `/en/account-deletion`; settings `SHWEEAIN_PRIVACY_CONTACT`, `SHWEEAIN_DELETION_GRACE_DAYS`, `SHWEEAIN_DELETION_MAX_DAYS`.
- Admin portal: moderators see an ad's photos before they decide (K-174).
- App: cover photo on search cards and a photo counter on the ad's page (K-175).
- Website: cover photo on result cards and all photos on the ad's page (K-175).
### Changed
- Asking for deletion needs a sign-in within the last five minutes (K-55).
- An open urgent report delays the final deletion, at most 30 days after the request (K-160).
- Core.Api needs `Export:SearchApiBaseUrl`.
### Local setup and CI
- SeaweedFS replaces MinIO for local photo storage and tests (K-13); the `.env` names stay the same.
- CI actions updated to their Node 24 versions; Dependabot no longer offers PostgreSQL 18 or `@types/node` 26 (K-176).
- CodeQL action 4; Dependabot now also covers the admin portal (K-176).
- Local services: Keycloak 26.8.4, RabbitMQ 4.4.2, Redis 8.12.2, OpenTelemetry collector 0.167.0. Existing stacks need the steps in `infrastructure/docker/README.md`: Keycloak now requires the `kc-admin-api` scope for account administration.
### Fixed
- Posting an ad: rooms no longer disappear when one of their details is chosen (K-171).
- Posting works again at once after "Keep my account" (K-172).
- Posting an ad: the photo thumbnails no longer overlap (K-173).
- A valid postal code could be refused on a slow server (time limit of 100 ms, now 5 seconds).
- Website: the listing page no longer says that contacting advertisers is coming soon.

## [Unreleased] — 2026-12-24 · Phase 21 Privacy and retention (approved by owner 2026-12-24)
### Added
- Retention job in Core.Api (`Retention` section) that erases ads, chats, contact reveals, report cases and suspensions past their period (ADR-0019, DATABASE_DESIGN §6).
- People who deleted a suspended account are recognised by a one-way code of their address and suspended again; staff can lift it (`BlockedIdentity` section, K-142).
### Changed
- Deleting an account erases its ads with their history and photos; ads with a report case stay until the case is erased (K-51).
- Reports about a chat keep the ad it was about, and stay as evidence without the reporter when the reporter leaves.
- Published outbox rows are deleted after 7 days (K-127).
### Database
- Migrations `ListingErasure`, `WantedOwnerDeleted`, `MessagingRetention`, `MessagingReportSubject`, `AdminRetention`, `AdminCaseAbout`.

## [Unreleased] — 2026-12-24 · Phase 21 Security hardening (approved by owner 2026-12-24)
### Security
- Staff without a one-time code are refused by every client, and cannot reset a password by e-mail; set-up only through a super administrator's link (K-138).
- Separate RabbitMQ users for Core.Api and Search.Indexer; retries through a `.requeue` exchange per queue (K-18).
- Search.Api uses a read-only database role (K-35); a lock per user replaces its row lock on `user_block_state`.
- Search indexes the centre of a 150 m grid cell instead of the building point; the smallest point radius is 150 m (K-42).
- The postal-code lookup needs sign-in and is limited per member (K-25).
- The unit-number key ring is encrypted with a certificate, required outside Development (K-101).
- Admin portal: no ID token in URLs, single-use login transactions, sign-in limits, back-channel logout, dependency audit in CI (K-148).
### Local setup
- New `.env` values `RABBITMQ_CORE_PASSWORD`, `RABBITMQ_SEARCH_INDEXER_PASSWORD`, `POSTGRES_SEARCH_API_PASSWORD`; upgrade steps in infrastructure/docker/README.md. Migrations `PublicPointGrid` and `SearchApiRole`.

## [Unreleased] — 2026-12-21 · Phase 20 Administration and Moderation (approved by owner 2026-12-21)
### Local development (after approval)
- Mailpit mail catcher in Docker Compose (inbox port 58025) and the realm's mail settings, so registration and password reset work locally (K-151). Core.Tools starts again (K-150).
### Added
- Admin module in Core (`ShweEain.Admin.*`, schema `admin`, migration `AdminInitial`; ADR-0018 Proposed, API_DESIGN §16, DATABASE_DESIGN §5b): report cases with reports from listing and room-request detail and from conversations (`messaging.report_filed`), suspensions, and an append-only, SHA-256 hash-chained audit log (FR-ADM-04) with on-demand verification.
- Admin API `/admin/v1` (Core.Api only, not routed by the gateway): dashboard counts, listing and Wanted review queues with approve, reject and remove (reason codes, notices to the advertiser), report queue and decisions, account lookup, suspend and lift, audit log and verification. Member reports `/reports/v1/listings|wanted/{id}` (gateway route `core-reports`, replaces `core-moderation`).
- Full suspension: profile flag (member ports refuse posting, messaging, reports, alerts), listings paused and requests closed, Keycloak user disabled and signed out; reversible, reason required, audited. Migration `ProfileSuspension`.
- Moderation notices in the inbox (Notification kind `moderation_notice`, migration `NotificationModerationNotice`).
- Keycloak: confidential client `shweeain-admin` with an `admin browser` flow (password + TOTP at every sign-in, `acr=mfa`), scope-mapped to the four administrative roles. Compose needs `KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET`.
- Admin portal `apps/admin` (Next.js BFF on port 3001): server-side sessions, CSRF and Origin checks, strict CSP, dashboard, queues, report cases with evidence, account pages, suspension, audit log; Vitest and Playwright with a mock OIDC server and fake API; workflow `ci-admin.yml`.
- App: Report button and sheet on listing and room-request detail; moderation notices in the inbox; 37 new strings (English and Myanmar).
- Tests: `ShweEain.Admin.Tests` (37), `AdminApiTests` (8, incl. concurrent reports, tamper detection), Keycloak MFA and enable/disable tests, authentication theories, gateway routes; Flutter `reports_test.dart` and goldens.
### Changed
- Administrative roles count only on `azp=shweeain-admin` + `acr=mfa` tokens, which keep only administrative roles (closes K-102, T-61). Moderation moved from `/moderation/v1` to `/admin/v1`; reject and remove need a reason code.
- Members' deletion requests, cancellations and "sign out everywhere" are audited (K-55 partly).
- `KeycloakIdentityAdmin`: role lookup, enable/disable by read-then-write, request body rebuilt on the 401 retry.
### Security and fixes (Phase 20 review)
- Serialised reports per subject; staff accounts protected (super admin only; super admins not suspendable in the portal); suspended administrators refused at once; case views audited; reporters cannot decide their case; strict request bodies; verification limited. Details in docs/reviews/PHASE_20_REVIEW.md.

## [Unreleased] — 2026-12-21 · Phase 17 Messaging and Social Sharing (approved by owner 2026-12-21)
### Added
- Messaging module in Core (`ShweEain.Messaging.*`, schema `messaging`, migration `MessagingConversations`; FR-MSG-01, ADR-0017 Proposed): conversations about a live listing or an active Room Wanted request, one per subject and starter, with history, unread counts, read positions and hiding. API `/messaging/v1` (API_DESIGN §15), permission `messaging.use`. Messaging is free (BR-04).
- Safety and limits (FR-MSG-02): verified email and 20 new conversations a day to start; chat only where the advertiser or poster offers it; blocks both ways on start and send; block from a conversation; reports with copied evidence (one per message or conversation, 10 a day); per-user rate limits; message text screened for hidden characters in every Unicode plane.
- Contact reveal (FR-MSG-03): `POST /messaging/v1/listings/{id}/contact` returns the advertiser's verified channels marked to show on listings and offered by the listing, on tap, signed in, 20 listings a day; values never logged.
- Live updates: SignalR hub `/messaging/v1/hub` (WebSockets only, token in the header, closes on token expiry, connection limits) sending `message` and `read` events. Gateway route `core-messaging`.
- `messaging.message_received` v1 through `messaging.outbox`: one push ("New message") per unread burst, never the text; Notification kind `message_received` (not in the inbox, outside the daily cap) and a `messages` preference (migration `NotificationMessages`).
- Closes K-117: Room Wanted requests that offer in-app chat have a Message button.
- App: Messages tab with an unread badge, conversation list, thread with safety notice, read receipts, report and block, new-conversation screen; listing Contact sheet (message, or show contact details with copy); a minimal SignalR client over WebSocket with reconnect, catch-up and a polling fallback (`SHWEEAIN_MESSAGING_POLL_SECONDS`); share with the website link and a QR code when `SHWEEAIN_WEB_BASE_URL` is set (FR-SHR-01); a strict app-link parser that stays switched off (T-39); Messages switch in notification settings. 60 new strings in English and Myanmar (2 removed). Package `qr_flutter`.
- Tests: `ShweEain.Messaging.Tests`, `MessagingApiTests` (API, hub over WebSocket, limits, account deletion), `HubConnectionLimiterTests`, new Notification tests, the Messaging architecture rule; app `messaging_test.dart`, `share_and_links_test.dart`.
### Changed
- `ProfileService.BlockUserAsync` (blocks any user; `BlockAdvertiserAsync` delegates to it). `WantedService.FindMessageTargetAsync`.
- Settings: `Messaging`, `MessagingOutbox`.
- The listing page's Contact button no longer says "coming soon"; the share text adds the website link when configured.
### Security and fixes (Phase 17 review)
- Live connection: a generation guard so no socket outlives sign-out; catch-up after reconnect and on resume; state merges that never lose a message arriving during mark-read; dead connections detected.
- Report limits, connection limits, block checks after the row lock, reporting refused while closing, tightened database grants (also for `notification`'s migration history). Details in docs/reviews/PHASE_17_REVIEW.md.

## [Unreleased] — 2026-12-20 · Phase 16 Saved Rooms and Search Alerts (approved by owner 2026-12-20)
### Added
- Saved rooms synced to the account (FR-TEN-01): `/search/v1/saved-listings`, at most 500, rooms that are no longer live stay listed as unavailable for 90 days (ADR-0016, API_DESIGN §13).
- Saved searches (FR-SRCH-17): `/search/v1/saved-searches`, named, at most 10, instant or daily alerts with an on/off switch, the filter checked by the search validator.
- Alert matching in Search.Indexer (`AlertMatcher`): new listings are matched against saved searches through the search SQL, with blocks applied and own listings left out; one alert per saved search and listing; `alert.matched` v1 through `alert.outbox`. Schema `alert` (migration `SavedSearchAlerts`).
- Room Wanted matching moved to Search: `wanted.request_published` / `wanted.request_withdrawn` v1 through `wanted.outbox` (migration `WantedOutbox`), `search.wanted_request`, `GET /search/v1/listings/{id}/wanted-matches` over every active request (closes the scan limit of K-114), and alerts to advertisers when a new request fits one of their live listings.
- Notification module in Core (`ShweEain.Notification.*`, schema `notification`, migration `NotificationInbox`; FR-NTF-01): an inbox, preferences, device registration, a RabbitMQ consumer for `alert.matched` and `listing.expiry_reminder_due` with retry and dead-letter queue, and a push dispatcher with quiet hours (22:00–08:00 Singapore), a daily cap (10) and a daily digest (19:00). API `/notifications/v1` (API_DESIGN §14), routed by the gateway.
- Push: Firebase Cloud Messaging HTTP v1 adapter with service-account signing, behind `Push:Enabled` (off). No Firebase project exists yet (K-122).
- Permission `alerts.use` for every signed-in member.
- App: a heart on the listing detail, the Saved tab (rooms and searches), "Save search" on the results, an inbox behind a bell with an unread count, notification settings in Account. Push registration point without the Firebase SDK. 54 new strings in English and Myanmar.
- Tests: `SavedApiTests`, `NotificationTests`, new `WantedApiTests`, `ShweEain.Notification.Tests`, `WantedEventTests`, `WantedEventsTests`, the Notification architecture rule, app `saved_test.dart`.
### Changed
- `GET /wanted/v1/requests/matching` is replaced by `GET /wanted/v1/requests/batch?ids=` (at most 50 IDs); the app asks Search for the IDs first. The Phase 15 in-memory matcher is unused (K-124).
- Settings: `Alerts` (Search.Api and Search.Indexer), `Notifications`, `Push`, `WantedOutbox`; `Wanted:BatchLimit`.
### Security and fixes (Phase 16 review)
- Push dispatch claims, sends and settles in separate steps (no duplicate sends on a retry; migration `NotificationPushClaims`); the daily cap counts pushes, a digest once.
- Alerts honour blocks both ways; nothing is recorded for an account already deleted; a deleted saved search drops its unsent alerts.
- Pushes never show the saved search's own name; tokens must match the FCM format; only FCM's "unregistered" answer removes a device.
- Wanted-matches checks at most 2000 requests with its own rate limit; edited or reposted requests alert advertisers who now fit; request alerts reach one listing per advertiser.
- The app rebuilds per-account state (saved searches, inbox, preferences) on every sign-out and sign-in.

## [Unreleased] — 2026-12-20 · Phase 15 Room Wanted and Roommate (approved by owner 2026-12-20)
### Added
- Wanted module (`ShweEain.Wanted.*`, schema `wanted`, migration `InitialWanted`, ADR-0015): one `WantedAd` aggregate for room wanted, roommate wanted, existing tenant and group requests; structured criteria (stations, lines, distance, budget with basis, deposit, room facts, group size, sharing, move-in with flexible days, lease); lifecycle with review, repost cooldown, soft delete and an expiry worker (FR-WNT-01, FR-RMT-01).
- Wanted API (API_DESIGN §12): browse with keyset paging, detail, matching for one's own live listing (FR-WNT-02), own requests with commands, moderation queue. Signed-in only (`wanted.use`, `wanted.moderate`); answers carry no owner ID, name or contact value.
- Matching applies the search filter semantics in reverse (unknown never matches, lease unknown is no constraint, same basis and currency, deposit rules, group spaces, sharing, move-in, station distance and lines).
- Reference dataset v2: `lifestyle_option` with 10 everyday habits (no protected attributes; Myanmar names pending D-20).
- Protected-attribute terms (`Wanted:ReviewTerms`) send request text to a moderator (T-15).
- Settings: `Wanted` section (validity, cooldown, review mode, open-ads limit, distances, page size, match limits, maintenance, review terms) and `WantedRateLimits:ReadsPerMinute`.
- Listing: own live snapshot and batch live check for linked requests; Location: open stations, line codes and stations near a point.
- App: room requests from the Search tab (kind filter, detail, "find rooms like this"), My room requests from the Post tab (commands, repost with move-in date), the post and edit form (stations and lines, budget, room facts, lifestyle, text, contact channels), requests that fit a live listing from My ads. 98 new strings in English and Myanmar.
- Tests: `WantedAdTests`, `WantedMatcherTests`, `WantedTextTests`, `WantedApiTests`, `WantedVocabularyTests`, the Wanted architecture rule, privilege tests for `wanted_ad` and `lifestyle_option`, app `wanted_test.dart`.
### Security (Phase 15 review)
- Request text refuses invisible and control characters (T-66); bodies are read strictly (unknown fields and wrong types answer 400).
- Resubmitting respects the open-ads limit; posting and account closure share a lock; every write that shows an ad needs a verified email address.
- Reads are limited per user (30 a minute), including own ads, moderation and the lifestyle list (per IP).
- The app checks listing IDs from deep links and from requests before routing.

## [Unreleased] — 2026-12-20 · Phase 14 Advertisement Management and Reposting (approved by owner 2026-12-20)
### Added
- My Ads API (`/listings/v1/my-listings`, API_DESIGN §11): the advertiser's listings with the commands each allows; edit of a published listing (version-checked); pause, resume, mark rented, confirm availability, archive, resubmit; repost with confirmed rent, basis and move-in date; soft delete; revision and publication history; daily view and share statistics (FR-LST-07…10, ADR-0014).
- Edits of live listings go live at once unless the content screen flags them; flagged edits are held for review (`listing.held_for_review`, a visibility event for Search). Flagged edits of hidden listings are reviewed before the listing shows again. Approval keeps the original expiry.
- Expiry reminder: `listing.expiry_reminder_due`, raised once per validity `Listing:ExpiryReminderDays` (3) before expiry; shown in My Ads now, delivered as push in Phase 16.
- Listing migration `ListingManagement`: `listing_history` (append-only for the runtime role), `listing_daily_stat`, `deleted_at`, `expiry_reminder_at`, the `reinstated` publication kind.
- View counting on the public detail (not the advertiser's own views, at most `Listing:ViewsPerClientPerMinute` per client) and anonymous `POST /listings/v1/listings/{id}/shares`; counts are buffered and flushed (`StatsFlushSeconds`, `MaxPendingStats`, `StatsRetentionDays`). No viewer data is stored.
- Settings: `Listing:ExpiryReminderDays`, `RepostCooldownHours`, `ReviewMode`, `AvailableFromMaxDaysAhead`, `ViewsPerClientPerMinute`, stats settings, `ListingRateLimits:SharesPerMinute`.
- App: "My ads" (from the Post tab) with state, price, expiry and views; repost in three taps with a confirmation of rent, basis and move-in date; a manage screen with actions, share, a 30-day statistics chart and history; editing a published ad in the wizard (address, property, arrangement and rooms locked; Save with a held-for-review notice). 87 new strings in English and Myanmar.
- Tests: `ManagementTests`, `MyListingApiTests`, `ViewClientKeyTests`, indexing of held listings, the history privilege test, app `my_ads_test.dart`.
### Fixed
- K-97: publishing reuses the advertiser's property at the same home and matches its rooms instead of copying them.
- K-103 (b): draft creation and publishing take a per-advertiser advisory lock, so `Listing:MaxDrafts` cannot be raced.
- K-106: if publishing answers `listing.draft_not_found`, the app opens My ads and says the ad may already be there.
- The listing detail in the app sends the sign-in token when signed in.
### Security (Phase 14 review)
- Hiding an ad, editing risky content into it and reposting, resuming or resubmitting it now goes to review; ads under review cannot be edited.
- The repost cooldown applies in every state, so mark rented → repost cannot bump an ad more often.
- Move-in dates are bounded; the arrangement and rooms of a published ad cannot change, also through room indexes.
- Views are limited per client (IPv6 per /64); counts saturate instead of overflowing; counts are kept when a flush is cancelled at shutdown.
- The app no longer sends the decrypted unit number back with edits.

## [Unreleased] — 2026-12-20 · Phase 13 Advertisement Creation and Media (approved by owner 2026-12-20)
### Added
- Listing drafts: JSON documents of partial answers with version-checked autosave, a check that lists what is missing, and publish in one transaction (`/listings/v1/drafts`, API_DESIGN §10). Settings: `Listing:MaxDrafts`, `DraftRetentionDays`, `MaxPhotos`, maintenance worker.
- Review on publish: `Listing:ReviewMode` (`Flagged` by default, `All`, `None`). Risk reasons are contact details, a link or a unit number in the text, a possible duplicate, and a first listing. Held listings are approved or rejected through a minimal moderation API (`/moderation/v1/listings`, permission `listing.moderate`, realm role `moderator`).
- Unit number: normalised, encrypted with ASP.NET Data Protection, shown only to the owner (K-30 closed).
- Media module (`media` schema): photo upload through the API. Photos are re-encoded with SkiaSharp into 3 JPEG variants with EXIF and GPS removed. Storage is S3-compatible (AWSSDK.S3) behind an interface; without storage, photo calls answer 503. Photos are served by the API: public only while a live listing shows them. Unused photos are cleaned up. ADR-0013.
- The public listing detail has `photos`; search results have `coverPhotoId`, and `photoCount` now counts photos (Search migration `ListingCoverPhoto`).
- Account deletion also removes drafts and photos.
- App: "Post" tab with a drafts list and a 9-step ad wizard:
  - postal lookup with nearby MRT;
  - questions that appear only when they apply;
  - debounced autosave with conflict reload;
  - photos from the gallery (image_picker, compressed on the phone), with reorder and cover;
  - a bilingual description template;
  - preview, check and publish.
  - The listing detail shows photos.
  - Also added: iOS photo-library usage strings and 152 strings in English and Myanmar.
- Tests: `ShweEain.Media.Tests`, `DraftTests`, `DraftApiTests`, `MediaStorageTests` (S3 adapter against a throwaway MinIO container), architecture rule for Media, and app `post_test.dart`.
### Changed
- `API_DESIGN` §6: the planned pre-signed `/media/v1/uploads` is replaced by `POST /media/v1/photos` (ADR-0013).
- App API client: binary upload and download, and 422 answers mapped to a validation failure.
### Fixed
- The phone-number screen in listing text no longer flags dates (15.01.2027, 2027-01-15, 15-01-2027) or money amounts (1500000 ကျပ်). It now needs 8 or more digits, and every screen pattern runs without backtracking.
### Security (Phase 13 review)
- Image processing is bounded:
  - a lower pixel limit for formats decoded at full size;
  - shrinking before rotating;
  - a per-instance processing gate (`Media:MaxConcurrentProcessing`, 503 `media.busy`);
  - early `Content-Length` refusal;
  - uploads need an advertiser profile.
- Another user's photo IDs in a draft no longer keep the owner from deleting the photo.
- Clean-up pages through all old photos, so photos in use no longer stall it.
- Unit numbers:
  - start-up requires `DataProtection:KeysPath` outside Development;
  - undecryptable values are kept and logged;
  - unit numbers are erased on account deletion.
- Moderators can see photos of listings in review, cannot decide on their own listings, and every decision is logged.
- Draft responses are `no-store`. Photo variant names come from an exact list. Plain-http S3 endpoints are refused outside Development.
- App: signed-in requests never follow redirects; the API path check respects path boundaries; a half-typed unit number is not autosaved.

## [Unreleased] — 2026-12-20 · Phase 19 Public Website and SEO (approved by owner 2026-12-20)
### Added
- `apps/web`: Next.js 16 public website rendered on the server: home with search form, search results (filters in the query string, cursor paging), listing pages, MRT index and station landing pages, in Myanmar (`/my`, first) and English (`/en`) with hreflang; `/` picks the language from the browser
- Sitemap index (`/sitemap.xml`) with `/sitemaps/pages.xml` and `/sitemaps/listings-N.xml`, robots.txt, Open Graph metadata, share button, app-link association files when configured
- Noindex everywhere until `SHWEEAIN_SITE_INDEXING=allow` with an https production address; nonce Content-Security-Policy and security headers; bounded in-memory API cache with a hard expiry
- Search.Api: `GET /search/v1/transit/directory` and `GET /search/v1/sitemap/listings`; setting `Search:SitemapPageSize`
- Tests: Vitest unit tests, Playwright end-to-end tests (desktop and phone, axe) against a synthetic fake API; `ci-web.yml`; Dependabot for npm
- ADR-0012
### Changed
- Public listing detail: the address is street and building only; block, postal code and the map point removed (K-70 resolved)

## [Unreleased] — 2026-12-20 · Phase 12 Advertiser Onboarding (approved by owner 2026-12-20)
### Added
- Profile: advertiser type (owner, authorised tenant, agent), CEA number for agents (format-checked, shown as "declared"), versioned draft declarations in English and Myanmar with recorded acceptance, contacts (phone, WhatsApp, Telegram, Viber) with one-time-code verification behind a sender interface (Development logs the code; elsewhere 503 until a provider, D-09)
- API under `/profile/v1/me/advertiser`, `/me/contacts` and public `/profile/v1/declarations/current` (API_DESIGN §9.1); settings section `Advertiser`; rate limit `profile-code`
- Event `profile.advertiser_changed`; Search replica `search.advertiser` feeding `advertiser_type` / `contact_verified`; `publish-profile-blocks` also republishes advertisers
- Public listing detail: `advertiser { type, ceaNumber, ceaNumberStatus, contactVerified }`
- App: Keycloak sign-in (PKCE, system browser; `SHWEEAIN_AUTH_ISSUER`), secure token storage, Account sign-in section, advertiser profile screens (type and CEA, declarations, contacts, code verification), advertiser row on listing detail; packages `flutter_appauth`, `flutter_secure_storage`
- Migrations `AdvertiserOnboarding`, `AdvertiserSendLimits` (profile), `AdvertiserReplica`, `SearchTruncatePrivileges` (search)
### Changed
- `ApiClient`: authenticated calls (bearer only to the API origin, one refresh and retry on 401), PUT/PATCH/DELETE, conflict/unauthorized/forbidden/unavailable failures
- K-38 partly resolved (advertiser fields in the search index are real now)
## [Unreleased] — 2026-12-18 · Phase 10 Tenant Mobile Search Experience (approved by owner 2026-12-19)
### Added
- Search tab in `apps/mobile`: results from the search API with price basis, station codes and straight-line distance, paging, pull to refresh, honest empty and error states
- MRT picker (stations by name or code, whole lines, distance chips), filters (price with basis, deposit, agent fee, room type, arrangement, property type, cooking, move-in date) with a live count, sort
- Listing detail with "Not stated" for unknowns, street and building only, share (text only) and a "coming soon" contact button
- API client (`SHWEEAIN_API_BASE_URL`, `SHWEEAIN_COUNTRY`, `SHWEEAIN_CURRENCY`, `SHWEEAIN_SEARCH_PAGE_SIZE` build settings); packages `http`, `share_plus`
- 158 tests, including a fake API that applies the server's filter rules and a contract test against the Search.Api settings
### Changed
- Android: `INTERNET` permission in release builds; debug-only cleartext for the emulator host; Kotlin incremental compilation off (K-74)
- `ListingCard` shows station code pills, arrangement and an unstated lease; `VerificationBadge` has "Contact verified"
## [Unreleased] — 2026-12-18 · Phase 04 Mobile Design System (approved by owner 2026-12-18)
### Added
- Flutter app `apps/mobile` (Flutter 3.50.3, Riverpod, go_router): five-tab shell (Search, Saved, Post, Messages, Account) with "coming soon" states, language (phone / English / Myanmar) and appearance (phone / light / dark) settings, not-found page
- Design system (docs/ui-ux/DESIGN_SYSTEM.md): gold + deep teal tokens (WCAG AA), bundled Noto Sans Myanmar with Myanmar line heights, light and dark themes, components (price with basis, "not stated" facts, straight-line distance, verification badges, chips, listing card, empty state, Myanmar-safe confirmation dialog), gallery in debug and profile builds
- Strings in English and Myanmar (draft Myanmar copy, D-20)
- Android/iOS hardening: no backup, HTTPS only, deep linking off, release signing from `key.properties` only, Gradle checksum
- `.github/workflows/ci-mobile.yml`; 92 tests including accessibility guidelines and golden images
## [Unreleased] — 2026-12-18 · Phase 11 Authentication and User Profiles (approved by owner 2026-12-18)
### Added
- Keycloak access-token validation for Core.Api and Search.Api (`AddShweEainAuthentication`, section `Auth`): audience `shweeain-api`, `typ` Bearer, UUID `sub`, RS256, realm roles mapped to permissions (`user` → `profile.manage`); HTTPS metadata required outside Development
- Profile module (schema `profile`, migration `InitialProfile`): profile created on first use, display name, language, appearance, notification settings, marketing consent; blocks made from a listing; account deletion with `Profile:DeletionGraceDays` grace period, deletion worker (sign out, close listings, delete the Keycloak user, purge, `deleted_account` record) with retry backoff; outbox to `profile.events` (`profile.blocks_changed`, `profile.account_deleted`)
- Profile API under `/profile/v1/me` (API_DESIGN §9) with per-user rate limits (`ProfileRateLimits`)
- Search: `search.user_block` replica with versioned state and deletion tombstone (migration `UserBlocks`, queue `search.indexer.profile`); signed-in searches leave out blocked advertisers; invalid tokens get 401 `auth.invalid_token`
- Listing: account-closure commands (pause on request; drafts deleted and everything else archived on deletion)
- Realm: `shweeain-api` audience mapper, `shweeain-account-admin` service account (`manage-users` only), Google provider present but disabled; `KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET` in Compose and `.env.example`
- `Core.Tools publish-profile-blocks`; `check-env.ps1` checks `*SECRET*` variables and reports variables missing from `.env`; `check-user-secrets.ps1` covers `KeycloakAdmin:ClientSecret`
- ADR-0011 (Accepted with the Phase 11 approval): in-process module ports
- Tests: authentication (test-signed tokens and a real Keycloak 26.7 container), Profile unit and API tests, block replica and pipeline tests, grant test, architecture rules (496 in total)
### Changed
- Packages: `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.11; `Microsoft.Bcl.Cryptography` pinned to 10.0.16 (10.0.2 has advisory GHSA-jhxf-6qff-p2jg)
## [Unreleased] — 2026-12-18 · Phase 09 Search Ranking and Performance (approved by owner 2026-12-18)
### Added
- Event-pipeline operations: lag metric `shweeain.event.lag` (relay header `x-shweeain-occurred-at`; replays labelled), indexer processed counter, dead-letter queue gauge and monitor, `Search.Indexer redrive <queue> [max]`
- Relay parking: rows the broker keeps refusing are skipped after `<Outbox>:MaxAttempts` (visibility rows never), gauge `shweeain.outbox.parked`, `Core.Tools outbox-unpark listing|location`
- `Core.Tools reconcile-search [--fix]` and `rebuild-search-index --confirm <database>@<host>` (in place), events `listing.snapshot_republished` / `listing.hidden_republished`
- Search caches: counts and location resolution (30 s), station suggestions and line list (300 s), bounded by `Search:CacheMaxEntries`
- `search.index_setting` (migration `IndexSetting`): the station distance radius, adjusted in the background when it changes; Search.Api readiness check `search-station-radius`
- Benchmark tooling: `ShweEain.Search.Bench` seeder, `tests/performance/search/search-load.js`, `scripts/bench/run-search-bench.ps1`; 100k report in docs/testing/PERFORMANCE_REPORTS/
- Tests: planner, cache, metric, golden ranking, operations and concurrency tests (401 in total)
### Changed
- Best match stays scored at query time; `base_score` not built (benchmark decision)
### Fixed
- Search page reader was disposed twice, corrupting pooled connections under concurrent load (HTTP 500, pool exhausted); found by the benchmark
- `DatasetImportTests` counted outbox rows per version and broke once location events were republished
### Security
- Operator commands print their target and write an audit line; the rebuild requires the target named after `--confirm`
- Repairs never raise a recorded version; hidden listings keep their tombstones through reconcile and rebuild (T-03)
- Benchmark refuses non-loopback, unmarked or already-seeded databases; images pinned by digest; environment restored
- Phase 09 review: docs/reviews/PHASE_09_REVIEW.md

## [Unreleased] — 2026-12-17 · Phase 08 Advanced MRT and Geospatial Search (approved by owner 2026-12-17)
### Added
- Location outbox (`location.outbox`) and events `location.area_changed`, `transit_line_changed`, `transit_station_changed`, `postal_address_changed` written by each import; `Core.Tools publish-location` for a full refill
- Postal addresses name their area: dataset `synthetic-location-v2.json` (`areaKey`), `postal_lookup.area_id` (closes K-32)
- Search replica of areas, lines, stations and postal points; precomputed listing ↔ station distances; listing area from its postal code
- Location filters (stations, lines, `maxDistanceM`, areas with descendants, postal code, point, viewport), `nearest_mrt` sort, `nearestStation` in results, proximity in best match
- `GET /search/v1/transit/stations` (autocomplete) and `GET /search/v1/transit/lines`
- 37 new tests (unit and integration, incl. the MRT_SEARCH_DESIGN §7 cases and the location event pipeline)
### Changed
- The Listing outbox relay became a shared `OutboxRelay<TContext>` in BuildingBlocks (`ListingOutboxRelay.cs` removed); batches run inside the context's execution strategy
### Security
- Location inference limits: minimum viewport, shown distances rounded to 50 m, proximity rounded before scoring (T-31; approximate point still open, K-42)
- Location event names rejected with control or bidi characters; indexer messages over 256 KiB go to the DLQ unparsed
- Postal events carry postal code, point and area only

## [Unreleased] — 2026-12-17 · Phase 07 Core Search Engine (approved by owner 2026-12-17)
### Added
- Core outbox relay publishing `listing.outbox` to the `listing.events` exchange with publisher confirms (at least once, backoff when the broker is down)
- Search.Indexer service: snapshot and visibility queues, retry queues and dead-letter queues, version-checked upserts and deletes, strict snapshot contract
- Search schema (migrations `InitialSearch`, `SearchTrigramExtension`): `room_listing_index` with active rows only and `index_state`
- `POST /search/v1/listings` and `POST /search/v1/listings/count`: all non-location filters, 9 sorts with unknown values last, signed keyset cursors, query-time best match
- Core.Tools `migrate` now also migrates the search schema
- 93 new tests: unit (filters, cursor, projection, snapshot rules, indexer failure rules), integration (read model, API, pipeline with RabbitMQ, contract) and an architecture rule
### Security
- Per-IP rate limits and a statement timeout for search; error messages never echo input; keywords reject control characters
- Cursor signing key required outside Development/Testing; dead-letter headers carry no message text
- Search.Indexer has its own user-secrets store; the search runtime role cannot write the migrations history or truncate
- Phase 07 review: docs/reviews/PHASE_07_REVIEW.md
## [Unreleased] — 2026-12-17 · Phase 06 Property, Room and Listing Domain (approved by owner 2026-12-17)
### Added
- Reference module: amenity categories, amenities and regulatory rules (legal review status; only approved rules are enforced), module API with an in-process cache, versioned seed data/seed/reference/reference-v1.json (rules pending legal review)
- Listing module: Property with rooms; Listing with rental offer (arrangement, price with basis, deposit, agent fee, utilities, occupancy, lease terms, house rules, amenities), state machine, publication and repost history; invariants INV-01…09 and INV-11 (INV-10: no unit number stored yet)
- Occupancy cap across a property's live offers and HDB rules from rule data; unknown values or missing approved rules flag the listing instead of blocking
- Schema listing (migrations InitialListing, ListingPropertyForeignKey) with a partial unique index for one live listing per offer, a property row lock for occupancy checks, optimistic concurrency and a transactional outbox with one event per commit
- GET /listings/v1/listings/{id} (200 active, 404 not public, 410 no longer available)
- Core.Tools: migrate covers location, reference and listing; new import-reference and seed-listings (synthetic, Development + localhost only)
- 92 new tests: 67 unit (Listing and Reference), 22 integration against PostGIS, 3 architecture rules
### Changed
- Shared EnumText helper in BuildingBlocks.Infrastructure (snake_case enum text, CHECK constraint SQL)
### Security
- Runtime role read-only on eference; no writes to the listing migrations history; append-only publication and repost history (foreign keys RESTRICT)
- Listing text rejects control, bidirectional and invisible format characters (ZWJ/ZWNJ kept for Myanmar); removal reasons are codes
- Moderator commands separated from advertiser commands (ListingModerationService)
- Phase 06 review: docs/reviews/PHASE_06_REVIEW.md
## [Unreleased] — 2026-12-17 · Phase 05 Country, Location and MRT master data (approved by owner 2026-12-17)
### Added
- Location module (Domain, Application, Infrastructure) hosted by Core.Api: countries with currency, time zone, languages and postal-code format as data; areas; MRT/LRT lines; physical stations with line codes (interchanges), opening and closing dates; postal lookup
- PostgreSQL schema `location` through EF Core migrations (PostGIS points with GiST indexes, CHECK constraints, deferrable per-line uniqueness)
- `GET /location/v1/countries/{code}` and `GET /location/v1/postal-codes/{code}` (address and nearby open stations with straight-line distance; radius, limit and default country from configuration)
- `ShweEain.Core.Tools` with `migrate` and `import-location` (versioned, idempotent, all-or-nothing dataset import)
- Synthetic dataset `data/seed/location/synthetic-location-v1.json`
- 121 new tests: 79 unit, 39 integration against a PostGIS container initialised like the local stack, 3 architecture rules
### Changed
- Npgsql 11.0.0 → 10.0.4 (the EF Core provider requires Npgsql 10)
- Problem `type` URIs come from `Problems:TypeBaseUri` configuration
- Postgres settings accept `SessionRole` (migrations act as the schema owner)
### Security
- Runtime role `shweeain_core` is read-only on `location`, including the migrations history
- Postal-code patterns run on the non-backtracking regex engine with an input length cap
- Phase 05 review: `docs/reviews/PHASE_05_REVIEW.md`
## [Unreleased] — 2026-12-17 · Phase 03 infrastructure foundation (approved by owner 2026-12-17)
### Added
- .NET 10 solution `src/ShweEain.slnx`: `BuildingBlocks.Hosting` (Problem Details, correlation IDs, health endpoints, OpenTelemetry), `BuildingBlocks.Infrastructure` (validated Postgres/RabbitMQ/Redis settings, readiness checks), YARP `Gateway`, `Core.Api` and `Search.Api` hosts
- 35 automated tests (building blocks, gateway forwarding, service readiness, architecture rules), all passing
- Shared build settings (`Directory.Build.props`, central package versions, `global.json`)
- Docker Compose stack (PostGIS, Redis, RabbitMQ, Keycloak with realm import, OTel collector, optional MinIO), database init script with one schema per bounded context, `.env.example`
- CI workflows `ci-dotnet` and `codeql`; Dependabot for NuGet and the compose file (none run yet: no remote)
- `scripts/check-env.ps1`: refuses placeholder, short or reused passwords in the local `.env`
- `scripts/check-user-secrets.ps1` (`-Fix` copies service passwords from `.env` into user-secrets) and `scripts/EnvFile.psm1` (reads `.env` the way Compose does)
### Changed
- Gateway development port 5100 → 5110 (5100 is used by another local project)
- PostGIS image pinned by digest (PostgreSQL 17.5, PostGIS 3.5.2)
### Verified
- Smoke test 2026-12-17: stack healthy, services ready against it, gateway forwarding and OTLP export confirmed
- Phase 03 code and security review (`docs/reviews/PHASE_03_REVIEW.md`)
### Security
- Separate database roles: schema owner without login, migrator, and one runtime role per service limited to its own schemas
- Keycloak mobile client limited to the `user` role; new accounts get `user`; offline and SSO sessions have maximum lifetimes
- CI checkouts no longer keep the GitHub token; `.gitignore` covers key and certificate files

## [Unreleased] — 2026-12-16 · Phase 02 repository foundation (approved by owner 2026-12-16)
### Added
- `.gitignore`, `.gitattributes` (LF; CRLF for PowerShell and `.sln`), `.editorconfig` (C# naming and file-scoped namespaces)
- 13 project agents in `.claude/agents/` and `.claude/settings.json` (ask before push, merge, rebase, hard reset; deny `.env` access)
- `CONTRIBUTING.md` with branch, commit and review conventions
- `scripts/check-repo.ps1` repository checks, and CI workflow `repo-checks` (checks + gitleaks) with Dependabot for Actions (CI not yet run: no remote)
### Changed
- CLAUDE.md §6 points to the created agents and the check script

## [Unreleased] — 2026-12-16 · Phase 00 and Phase 01 approved
### Changed
- Project agreement set to v1.0 Approved; ADR-0001 … ADR-0009 Accepted; owner decisions D-01 … D-20 adopted as recommended
- Environment check run on the Windows host; results in IMPLEMENTATION_STATUS, KNOWN_ISSUES and `docs/implementation/ENVIRONMENT_CHECK.txt`
- SYSTEM_ARCHITECTURE and SEARCH_ENGINE_DESIGN now defer to the Phase 01 documents; RTM statuses updated (`Designed`)
### Added (Phase 01 — approved by owner 2026-12-16)
- architecture: BOUNDED_CONTEXTS, DOMAIN_MODEL, DOMAIN_EVENTS, DEPLOYMENT_ARCHITECTURE
- database: DATABASE_DESIGN
- search: SEARCH_FILTER_SPECIFICATION, MRT_SEARCH_DESIGN, SEARCH_RANKING, SEARCH_PERFORMANCE_PLAN (replacing stubs)
- api: API_DESIGN
- security: SECURITY_ARCHITECTURE, THREAT_MODEL
- reviews: PHASE_01_DESIGN_REVIEW (17 findings, all applied): search cursor stability, `price_period`, derived deposits, property-level occupancy check, replicated block/viewed data, single filter implementation for alerts, precomputed `base_score`, location OR (Q-6), `410 Gone`

## [Unreleased] — 2026-12-16 · Phase 00 drafts
### Added
- README.md, CLAUDE.md, AGENTS.md, scripts/check-dev-environment.ps1
- Project agreement draft, project overview, competitor feature matrix
- Business, functional and non-functional requirements, and the RTM
- System architecture proposal, ADR-0001 … ADR-0009
- Search engine design proposal (plus stubs for the Phase 01 search documents)
- Compliance checklist, roadmap, status, handover, known issues
- Proposed repository structure and Claude Code agent definitions
