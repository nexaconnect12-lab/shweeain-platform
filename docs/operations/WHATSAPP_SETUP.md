# WhatsApp numbers of advertisers: set up

Status: **not switched on.** Until step 5 is done the app shows no WhatsApp button and the address for Meta answers 404. How it works: ADR-0033. Meta changes its pages often, so names of menus may differ.

You need a **phone number only for TohEain** (a prepaid SIM is enough). Do not use your private number. A number that already has WhatsApp must be deleted there first.

Order matters: the server update with the new privacy notice must be online before step 5.

## 1. Meta account and app (owner)

1. Open https://developers.facebook.com, sign in with a Facebook account and register as a developer.
2. **Create app** → use case "Connect with customers through WhatsApp" → create or choose a business portfolio, for example `TohEain`. Meta may ask for business papers later; its pages do not say when.
3. In the app: **App settings → Basic**: privacy policy `https://toheain.com/en/privacy`, and an icon. Copy the **App secret** into your password manager.

## 2. Phone number (owner)

1. **WhatsApp → API setup** → add the phone number, display name `TohEain`, confirm it with the code by SMS or call.
2. Note the **Phone number ID** (not secret).
3. Choose a six-digit PIN and keep it in the password manager. The number must be registered with a command; Meta's pages have no button for it (read there 2027-01-01). Do step 3 first for the key, or use the temporary token shown in **API setup**. In PowerShell 7 on the PC; key and PIN are typed hidden:

```powershell
$id = Read-Host 'Phone number ID'; $key = Read-Host 'Key' -MaskInput; $pin = Read-Host 'PIN (6 digits)' -MaskInput; Invoke-RestMethod -Method Post -Uri "https://graph.facebook.com/v27.0/$id/register" -Headers @{ Authorization = "Bearer $key" } -ContentType 'application/json' -Body (@{ messaging_product = 'whatsapp'; pin = $pin } | ConvertTo-Json); Remove-Variable key, pin
```

It must answer `success: True`. Meta allows ten tries in 72 hours.

## 3. Key for registering and for answers (owner)

Needed once for step 2.3. On the server it is optional: without it numbers are confirmed all the same, only without an answer in the chat, and people who hide their number behind a WhatsApp user name cannot be asked for it.

In the business settings: **System users** → add one → give it this app and the WhatsApp account → **Generate token** with the permission `whatsapp_business_messaging`. Copy it into the password manager.

## 4. Settings on the server (owner)

These are **secrets**: type them only on the server, never into Git, chat or e-mail. Make your own word for `WHATSAPP_VERIFY_TOKEN` with `openssl rand -hex 24`. In `infrastructure/server/.env`:

```text
WHATSAPP_ENABLED=true
WHATSAPP_NUMBER=the number with country code, digits only, for example 6580000000
WHATSAPP_PHONE_NUMBER_ID=from step 2
WHATSAPP_APP_SECRET=from step 1
WHATSAPP_VERIFY_TOKEN=your own word, at least 16 characters
WHATSAPP_ACCESS_TOKEN=from step 3, or empty
```

Then `docker compose up -d --no-deps core`, and `docker compose ps core` must say "healthy". If it does not start, a setting is missing: `docker compose logs core --since 5m | grep WhatsApp`.

## 5. Connect Meta (owner)

1. **WhatsApp → Configuration → Webhook**: address `https://api.toheain.com/profile/v1/whatsapp/webhook`, verify token as in step 4 → **Verify and save**.
2. Subscribe to the field **messages** (only this one).
3. Switch the app to **Live**. In development mode Meta delivers no real messages.

## 6. Test on a phone

1. Account → Advertiser profile → Add contact → WhatsApp, your own number → **Confirm on WhatsApp** → press Send → go back to TohEain. "Contact verified" appears within a few seconds, and the chat says thank you.
2. An ad of this account that offers WhatsApp has the WhatsApp button for others; its tap opens the chat with the ad's name.
3. Try once from another number with the same text: the number must **not** be confirmed.

Nothing happens? The app must be Live, the field `messages` subscribed, and the number in TohEain the same as the one that sent the message.

Switch off: `WHATSAPP_ENABLED=false` and the same command. Confirmed numbers stay confirmed. A lost secret is replaced in Meta's pages and in `.env`.
