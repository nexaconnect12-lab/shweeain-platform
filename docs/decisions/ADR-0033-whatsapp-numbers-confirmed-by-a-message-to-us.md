# ADR-0033 WhatsApp numbers are confirmed by a message to us
Status: **Accepted** (owner's "Build it", 2026-12-30; switched on only when the owner's Meta account and number exist)

**Context:** Tenants see a number only once the advertiser has confirmed it (K-79), and no code could be sent: SMS costs about US$0.05 or more each, invites fraud (K-78), and a sender name needs a registered company. Messages people send *to* a WhatsApp number are free.

**Decision:**
- The app shows "Confirm on WhatsApp". WhatsApp opens with our number and a ready text that holds a six-digit code. The person presses Send; Meta (WhatsApp Cloud API) delivers the message to `POST /profile/v1/whatsapp/webhook`, and a contact is confirmed when **the sender's number is the contact's number and the code is the contact's code**.
- Only bodies signed by Meta with our app secret (HMAC-SHA256 over the raw bytes) are read. Without `WhatsApp:Enabled` the address answers 404 and the app offers nothing.
- The code shown in the app proves nothing by itself: it is hashed with its own prefix, so the code page (`/verification/confirm`) never takes it. It ends after `Advertiser:CodeLifetimeMinutes`, and works once.
- A sender with a WhatsApp user name hides the number. Then our answer shows WhatsApp's own "share number" button, and the code is remembered in memory until the number comes.
- Nothing of a message is stored or logged; other messages are ignored. Answers are optional (`AccessToken`) and limited per day (`RepliesPerDay`).
- An ad tells everybody which contacts it really shows (`advertiser.contacts`: kinds, never values). The app then has a WhatsApp button; the number still comes only to signed-in people, on tap, within the daily limit of ADR-0017. The website never shows a number, only that the advertiser answers on WhatsApp too.

**Rejected:** codes by SMS (cost, fraud, company registration); codes sent by WhatsApp (paid message templates, business checks); showing numbers that nobody confirmed (a stranger's number could be put on an ad).

**Consequences:**
- Meta learns that this number wrote to TohEain. The privacy notice says so and goes online first.
- Phone and Viber numbers and Telegram names still cannot be confirmed, so tenants do not see them (D-09, K-211).
- A second phone number for TohEain is needed; losing it only stops new confirmations.
- K-214: what we rely on in Meta's description but have not seen on a real number.
