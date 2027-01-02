# Google Play: data safety answers (draft)

Status: **Draft 2026-12-26**, for the first test with AI help **off** and phone notifications **on** from build 6. The owner gives the answers in Play Console and is responsible for them. **Changed 2027-01-02 for version 30: crash logs and diagnostics are collected. Change the answers in Play Console together with the upload of version 30, not before.** Check again before AI help or analytics are switched on.

| Question | Answer | Why |
|---|---|---|
| Does the app collect or share required user data types? | Yes | |
| Is all data encrypted in transit? | Yes | Release builds accept only https |
| Can users create an account? | Yes, with e-mail and password | |
| Can users request deletion? | Yes, in the app and through the web page | ADR-0020 |
| Is data shared with third parties? | No | Hosting, e-mail and notification (Google Firebase) providers work for TohEain. What people publish or send to others is their own action. **Check before sending:** the postal code of an offered room, or one that someone searches near, goes to OneMap (Singapore Land Authority) without anything that names the member (ADR-0029). From version 33 the app also loads map pictures straight from OneMap, which sees the phone's internet address and the part of the map, never the device's location (ADR-0034) |

| Data type | Collected | Required? | Purpose |
|---|---|---|---|
| Name | Yes | Required | Account management |
| E-mail address | Yes | Required | Account management, app functionality, security (recognising the address of an account deleted while suspended, ADR-0019) |
| User IDs | Yes | Required | App functionality, security |
| Address (postal code and unit of an offered room, which may be the person's home) | Yes | Only to post an ad | App functionality |
| Phone number | Yes | Optional | App functionality (contact on ads) |
| Other info (room requests: budget, habits, move-in date; CEA number of agents) | Yes | Optional | App functionality |
| Photos | Yes | Optional | App functionality |
| Other in-app messages | Yes | Optional | App functionality, safety (reported messages) |
| Other user-generated content (ads, reports) | Yes | Optional | App functionality, safety |
| In-app search history (saved searches) | Yes | Optional | App functionality |
| Other actions (saved rooms, blocked members, contact details opened) | Yes | Optional | App functionality, security |
| Device or other IDs (Firebase installation ID) | Yes | Optional: only when the person allows notifications | App functionality |
| Approximate or precise location | No | | The app has no location permission |
| Crash logs, diagnostics (from version 30: where the program failed, kind of page, app version; not linked to a person) | Yes | Required | Analytics (Google's word for finding and repairing errors) |
| Financial info, health, contacts, calendar, files, audio, web history, installed apps | No | | Not in the app |

Searches are also counted without a person (ADR-0024).

**App access for reviewers:** they need an account with a confirmed e-mail address. Create it on the test server and type it into Play Console; never write it here.

**Content rating:** people can talk to each other and publish content: yes. Reporting, blocking and moderation exist: yes. Shares the user's location with others: no. Gambling, violence, sexual content: no.
