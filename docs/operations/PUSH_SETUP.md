# Phone notifications (push): set up

Status: **switched on for the test server on 2026-12-26, seen on two devices on 2026-12-27.** Google's Firebase Cloud Messaging carries the notifications (ADR-0016); it costs nothing. Google receives a random number of the app installation and a short text (an ad's title, price and nearest MRT, or the beginning of a chat message unless its reader turned that off) and the address of the ad's picture, never who wrote a message.

Order matters: the new privacy notice must be online before step 4.

## 1. Firebase project (owner)

1. Open https://console.firebase.google.com, sign in with the Google account of the app, and create a project named `toheain`. Switch **Google Analytics off**: the privacy notice says we do not use it.
2. In the project, add an **Android** app with the package name `com.toheain.app`. Skip the SHA-1 field.
3. Download `google-services.json` and put it in `apps/mobile/android/app/`. Skip the other steps of the page. Git ignores the file.

## 2. Key for the server (owner)

1. Project settings (the gear) → **Service accounts** → **Generate new private key**. A file is downloaded.
2. This file is a **secret**: whoever has it can send notifications in our name. Never put it in Git, chat or e-mail.
3. Copy it to the server as `~/shweeain-platform/infrastructure/server/secrets/firebase.json`, then on the server `chmod 644` the file (the service reads it as its own user) and `chmod 700` the folder `secrets` (nobody else on the server gets in).
4. Delete the downloaded file. A lost key is replaced: make a new one and delete the old one in the Google Cloud console.

## 3. App

Build the app with `scripts/android/build-release.ps1`. With `google-services.json` in place the build has push; without it, it works as before, without push.

## 4. Switch on

In `infrastructure/server/.env` on the server:

```text
PUSH_ENABLED=true
FIREBASE_PROJECT_ID=the project ID from the Firebase project settings
FIREBASE_KEY_FILE=./secrets/firebase.json
```

Then `docker compose up -d core`. Switch off with `PUSH_ENABLED=false` and the same command.

## 5. Test on phones

Between 08:00 and 22:00 Singapore time (none are sent at night):

- Sign in on a phone: Android asks for permission. Allow it, then close the app.
- From another account send a message to the first one. The notification has the ad's title, the beginning of the message (unless switched off) and, when the ad has one, its cover photo on the right (large when unfolded), never the sender; tapping it opens the conversation.
- Sign out on the phone and send another message: nothing arrives.

If nothing arrives:

- Look at the time first: between 22:00 and 08:00 the message arrives in the app but no notification does (reported on 2026-12-30 at about 07:15 between build 19 and build 9; after 08:00 it appeared).
- With the app open on the screen, Android shows no notification.
- In silent mode it appears for a few seconds without a sound and then waits in the notification list (swipe down from the top); easy to miss, as on the Redmi on 2026-12-27.
- A conversation that is still unread notifies again only 15 minutes after the last notification (`Messaging:NotifyAgainAfterMinutes`).
- vivo, Xiaomi, Redmi, Oppo and similar phones stop apps in the background, and a stopped app gets nothing until it is opened again (seen on a vivo V21e on 2026-12-26: "stop com.toheain.app due to stop by com.vivo.abe"). Allow Autostart and background battery use for TohEain in the phone's settings. The app explains this in its notification settings (from build 7).
- The server's record: `push_status` in `notification.notification` (`sent` = accepted by Google, `no_device`, `pending` = waiting, for example for 08:00).
