# Phone notifications (push): set up

Status: **prepared 2026-12-26, not switched on.** Google's Firebase Cloud Messaging carries the notifications (ADR-0016); it costs nothing. Google receives a random number of the app installation and a short text ("New message", an ad's title), never a message or who wrote it.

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
- From another account send a message to the first one. The notification appears without the text or the sender; tapping it opens the conversation.
- Sign out on the phone and send another message: nothing arrives.
