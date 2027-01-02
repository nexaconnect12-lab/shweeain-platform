# Launch plan

Status: **approved by the owner 2027-01-01.** Phase 23 (Production Release) starts only with the owner's OK. Nothing here has been done because it is written here. Commands are in `infrastructure/server/README.md`.

Recommendation: the launch happens on the server that runs now, so accounts and ads stay. Website and Android first; the iPhone app follows when Apple has approved it, unless that is only a few days away.

## 1. Must be done before a launch date is chosen

| # | What | Who | State on 2027-01-01 |
|---|---|---|---|
| 1 | A backup was restored on a second server and the time measured (K-196) | Owner, with help | Done 2027-01-02: about 36 minutes |
| 2 | Lawyer's answers built in: terms, privacy notice, advertiser declarations (version 2), "For gender" and couples, name of the operator | Lawyer, then development | Waiting |
| 3 | **A second person with the staff role.** Whoever removed an ad or suspended an account cannot decide the appeal against it; the portal refuses it. With one person, those appeals stay open. Also needed for holidays and illness | Owner | Open |
| 4 | Google approved the test version; at least 12 testers took part for 14 days without a break; then "apply for production access". Google says its answer usually takes seven days or less | Owner | Waiting for Google |
| 5 | No serious problem open from the tests on Android and iPhone | Development | Tests running |
| 6 | Android's screen reader TalkBack tried (K-179); Myanmar texts read once in full (D-20) | Owner, a second native speaker | Open |
| 7 | Replies to support can be sent from `support@toheain.com`. Today a reply shows the owner's own address (K-169) | Owner, with help | Open |
| 8 | DigitalOcean's Uptime check is on: it reports when the whole server is down | Owner | Not confirmed |
| 9 | Secrets, backup key and Android upload key are kept in two places, and a trusted person knows how to reach them | Owner | Copies made; second person open |
| 10 | The server's provider, mail provider and domain: renewal dates and payment checked, limits of the plans enough for more members | Owner | Open |
| 11 | Real room ads with the owner's own photos, so that the first visitors find something | Owner | Open |

Speed: on the server itself the site was quick up to 200 visitors at once (5,000 ads, 2026-12-30). Later changes made it faster on the development computer; not measured on the server again. That is enough for a start without a big campaign.

## 2. One week before

1. Choose the day: a Tuesday or Wednesday morning, so that two working days follow. Not the day before a holiday.
2. Stop new functions. Only corrections from now on.
3. Final version on the server and in both stores. Google Play: switch on "Managed publishing" **before** sending the version, so it waits after the approval. Apple: choose "Manually release this version". After that release it can take up to 24 hours until the app is in the App Store.
4. Compare the store pictures and texts with the final version, in both languages.
5. Decide whether search engines may read the website on launch day. Today they may not, on purpose (`SEARCH_ENGINES` in the server's `.env` is empty or missing). Phone numbers, links and unit numbers in an ad's text are found by the automatic check and wait for staff; so are common names of people, but not every name (K-222). Ads from before 2027-01-02 were not checked for names: read them once. Decide whether that is enough.
6. Read `SUPPORT_REPLIES.md` and `docs/compliance/DATA_REQUESTS.md` once.
7. Tell the testers the date and thank them.

## 3. The day before

1. Look through all ads and room requests that are online. Remove test ads and invented ads; accounts used only for tests too. Keep the accounts the stores' reviewers use until both reviews are over.
2. Empty the staff portal: no waiting ad, report, appeal or message.
3. Staff portal, Settings, "Ads a moderator checks": choose "Every ad" for room ads and for Room Wanted ads, for the first two weeks.
4. Make a backup by hand, and check that the copy on the owner's computer is from today.
5. `bash check-server.sh --show` says all fine.

## 4. Launch day

| Order | What | Check |
|---|---|---|
| 1 | Server: last version, `docker compose ps` | All services run |
| 2 | Release Android: "Publish changes" in Google Play's publishing overview | A phone that was never a tester can install it |
| 3 | iPhone, if approved: "Release This Version" | Visible in the App Store, up to 24 hours later |
| 4 | A new account on a phone: register, e-mail arrives, look at a room, write to the owner's own ad, get an answer with a notification, report the ad, delete the account | Every step works; dismiss the test report |
| 5 | Sign in with Google and Apple once each | Works |
| 6 | Website opens from the phone's mobile network, in English and Myanmar; a shared link shows the picture | Looks right |
| 7 | Let search engines read the website: `SEARCH_ENGINES=allow` in the server's `.env` (add the line if it is missing), then `docker compose up -d --no-deps --wait web`. Add the site map in Google Search Console | `https://toheain.com/robots.txt` no longer forbids everything |
| 8 | Announce it: first to people you know, one or two groups on the next day, more after the first week | |

Only after Google Play offers the version to everybody: `bash app-version.sh newest N` on the server. The same for iPhone with `iphone newest N`.

## 5. The first two weeks

- Morning, noon and evening: staff portal and support mailbox. Urgent reports within 24 hours, other reports within 2 days, appeals within 7 days, e-mails to support within 2 days (proposal).
- Once a day: server alerts, backup, "App errors" in the staff portal, crash reports in Google Play and App Store Connect, reviews in the stores.
- Write down every problem with date, phone and app version. One correction at a time; no new functions.
- After two weeks: decide whether "Every ad" can go back to "Only ads that the automatic check flags".
- After four weeks: look at the numbers in the portal (new ads, messages, reports, searches without a result) and choose the next step.

## 6. When something goes wrong

| What happens | At once | Then |
|---|---|---|
| The site or app does not open | `docker compose ps`, then `bash check-server.sh --show`. Send the text of the error, no secrets | Restart only the service that fails |
| An error came with the last update | Do not try several things. Note the time and the last version that worked | Go back to that version **only after** checking the database changes: an older program may not work with a newer database |
| Data is lost or the server is gone | Stop. Delete nothing | "Restore onto a new server"; up to 24 hours of data can be missing |
| Scams or bad content come faster than you can check | Settings: "Every ad". Suspend the accounts | Warn members on the website if many are concerned |
| Somebody is in danger | Police: 999 | Keep the evidence, remove the content |
| Somebody may have got into the server or an account of staff | Take it off the internet: `docker compose stop` (never `down -v`) | `DATA_REQUESTS.md`, "A possible data breach"; lawyer |
| The Android app has a serious fault | Website stays on. Build a correction | `app-version.sh oldest N` only when the corrected version can be installed by everybody |
| A store removes the app | Read the reason, change nothing in a hurry | Correct, then appeal in the store's own form |
| A newspaper, the police or an authority writes | Do not answer at once and give no data | Check the sender, ask the lawyer |

**Postpone the launch** when one of rows 1 to 5 of section 1 is not done, when messages or sign-in fail, or when the newest backup cannot be read.

## Sources (read as search results on 2027-01-01)

- Google, testing for new personal accounts: https://support.google.com/googleplay/android-developer/answer/14151465
- Google, managed publishing: https://support.google.com/googleplay/android-developer/answer/9859654
- Apple, release options: https://developer.apple.com/help/app-store-connect/manage-your-apps-availability/select-an-app-store-version-release-option/
