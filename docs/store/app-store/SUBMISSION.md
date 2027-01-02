# App Store: sending the app for review (draft)

Status: **Draft 2027-01-01**, compared with Apple's App Review Guidelines of 2026-10-16. Nothing was sent to Apple. The store texts are in `STORE_LISTING.md`.

## 1. What is ready and what is missing

| Apple asks for | State |
|---|---|
| Filter for offensive content, reporting, blocking, a way to write to us (1.2) | Built; the word list still needs a second native speaker |
| Timely answers to reports (1.2) | Times decided, see section 2 |
| Account deletion in the app, ending the Apple sign-in (5.1.1) | Built |
| An equally private sign-in next to Google (4.8) | Sign in with Apple is built; our button does not use Apple's logo (K-49), the owner should ask Apple in writing first |
| Store texts, keywords, category, price, age 18+ | Filled in by the owner 2026-12-31 |
| Screenshots | Two iPhone sizes, ten each; to be made again if the pages changed since. From April 2027 Apple also wants pictures of the iPhone Duo; not made yet |
| Privacy answers | Filled in, published only after the lawyer. "Crash Data" is saved since 2027-01-02 (build 6): not linked to the person, no tracking, App Functionality (errors of the app, 2027-01-02) |
| Account and notes for the reviewer (2.1) | Notes in section 3; account see section 4 |
| Contact person: name, e-mail, phone number with +65 | **Owner**, only in App Store Connect |
| Copyright line | **After the lawyer**: the final name of the operator |
| Build | Newest build, chosen last; an empty build keeps the app from being sent by mistake |

## 2. Answering reports (decided by the owner 2027-01-01)

| What was reported | First look | What to do at once |
|---|---|---|
| Threats, sexual content, anything about children, scams asking for money | Within 24 hours, also at weekends | Remove the content or suspend the account first, then look closer; danger or children: police |
| Everything else | Within 2 days | Decide in the staff portal; the person can ask for another review |

- The owner answers reports at first. A second person is needed for holidays and illness (`add-staff.sh`).
- The staff portal marks scam, danger, harassment and offensive content as urgent (24 hours) and puts them first; everything else is due after 48 hours.
- The e-mail to staff tells about a new report at once, also at night. Look at the portal once every morning and evening too.
- These times are for us. Promise them to members only after they were kept for a few weeks.

## 3. Notes for the reviewer (at most 4000 bytes, for the field "Notes")

```text
TohEain helps the Myanmar community in Singapore find and offer rooms for rent. The app is free: no purchases, no paid ads, and we never collect rent or deposits.

LANGUAGE
The app is in English and Myanmar. You can change it on the Account tab.

WITHOUT AN ACCOUNT
Search, filters, room pages and photos work without signing in. Tap the search box and choose an MRT station, or open "Filters". Room requests are shown only after signing in.

WITH THE DEMO ACCOUNT
Use "Sign in" on the Account tab and type the e-mail address and password given above. The account has a saved room, a draft ad and a conversation. The service is live and has real members: please do not publish the draft and do not write to other members. You can write in the conversation that is already there; it belongs to us.

USER-GENERATED CONTENT (guideline 1.2)
- Filter: ads and room requests with offensive words wait for our staff before anyone sees them. A chat message with such a word is not sent.
- The first ad of every new member is checked by a person before it appears.
- Report: the flag on a room page or a room request; in a conversation, open the menu and choose "Report this chat".
- Block: open the menu of a conversation and choose "Block". Blocked people are listed on the Account tab.
- Our staff look at reports in a separate staff website and can remove content and suspend accounts.
- Contact: support@toheain.com and https://toheain.com/en/help
- Before the first ad or message, members accept the terms of use and confirm that they are 18 or over.

ACCOUNT DELETION (guideline 5.1.1)
Account tab > Your data > "Delete account". We ask the person to sign in again. There is a waiting time in which they can change their mind, and we send an e-mail when the account is deleted. For members who use Sign in with Apple, we also end that sign-in at Apple. Please do not delete the demo account.

PERMISSIONS
- Notifications are optional. The app asks after signing in; everything works without them.
- Photos and camera: only for pictures the member chooses or takes for an ad.
- The app does not ask for the location of the phone. People search by station, area or postal code.
```

## 4. Account for the reviewer (owner)

Its address and password belong only in App Store Connect, never in this project or in a chat.

1. A separate e-mail address, confirmed; terms accepted; advertiser profile filled in.
2. One ad **as a draft**. Nothing invented goes public on the live server.
3. One saved room, one saved search.
4. One conversation with the owner's own account about a real ad of the owner.
5. The password must not change, and the account must not be deleted, until the review is over.

## 5. Last steps, in this order

1. Lawyer's answers built in: terms, privacy notice, declarations, "For gender" and couples in ads, name of the operator.
2. The iPhone test ran for one to two weeks without an open serious problem.
3. Newest code merged on the MacBook, new build uploaded, tried by the owner on the iPhone.
4. Screenshots compared with the new build, made again if needed (`scripts/ios/store-screenshots.sh`).
5. On the day: sign in with the reviewer's account, check that the saved room and the ad of the conversation are still online, and that support e-mails arrive.
6. Publish the privacy answers, choose the build, choose "release by hand", then send for review. The owner does this.
7. After approval: release together with the public launch (Phase 23), then set the store address in the app and the newest iPhone version on the server (K-210).
