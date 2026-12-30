# ADR-0017 Messaging in a Core module with a SignalR hub; consent-based contact reveal; share links and QR with app links off
Status: Accepted · 2026-12-21 (owner approved Phase 17) · Amended by ADR-0019 (retention; reports survive the reporter's account)

**Context:** Phase 17 delivers ad-linked conversations with unread counts and history (FR-MSG-01), blocking, reporting and spam limits (FR-MSG-02), consent-based external contact (FR-MSG-03), and sharing with links, QR codes and app links (FR-SHR-01). BOUNDED_CONTEXTS places Messaging and Notification in a separate Messaging.Api with a SignalR connection profile. Phase 15 left Room Wanted requests without any way to contact the poster (K-117), and the listing page shows "Contact" as coming soon. No domain exists yet (D-02), so app links cannot be verified.

The owner answered the scope questions on 2026-12-20:
- chat runs as a Messaging module in Core.Api with a SignalR hub through the gateway; the app falls back to refreshing; it can move to Messaging.Api later;
- people can start conversations about listings and about Room Wanted requests (closes K-117); blocks apply both ways;
- an advertiser's verified, consented contact channels are revealed one listing at a time, on tap, to signed-in users, rate-limited and counted; never in search results or on the website;
- shares carry a website link and a QR code; app links are built in code but stay off until the domain and its verification files exist.

**Decision:**
- **Messaging is a Core module (schema `messaging`)**, following ADR-0011: no reference to other modules; ports for listings, requests, blocks, members and contacts, with adapters in Core.Api. Permission `messaging.use` (role `user`).
- **Conversation** (`messaging.conversation`): one per subject and starter, unique on (subject kind, subject ID, starter).
  - The subject is a live listing (the starter is a tenant, the other participant its advertiser) or an active Room Wanted request (the starter is an advertiser or another seeker, the other participant the request's poster). The starter cannot be the owner.
  - A conversation can start only when the subject offers in-app chat (the listing's or request's contact channels include `in_app_chat`): the advertiser's or poster's choice is respected.
    - Changed 2026-12-29 (owner, K-211): every room ad and every room request offers the chat, because other contacts are shown on an ad only once confirmed and on a request never.
  - It keeps a snapshot of the listing title (for the list), each side's read position and last-notified position, and a per-side hidden time (a new message shows it again).
  - Messages keep coming after the listing is rented or the request closes; the history stays.
- **Message** (`messaging.message`): per-conversation sequence number, sender, text of 1–`Messaging:MaxMessageLength` (2000) characters, screened for control and invisible characters (line breaks, ZWJ and ZWNJ allowed). No attachments in this phase.
- **Spam limits and safety:**
  - Starting a conversation needs a verified email address, and at most `Messaging:NewConversationsPerDay` (20) a day per person.
  - Requests are limited per user and minute: sending `Messaging:MessagesPerMinute` (20), reads `Messaging:ReadsPerMinute` (120), other writes `Messaging:WritesPerMinute` (60), reveals `Messaging:RevealsPerMinute` (10). A hub message is at most `Messaging:HubMaxReceiveBytes` (4096); a person opens at most `Messaging:HubConnectsPerMinute` (10) hub connections a minute and holds at most `MaxHubConnectionsPerUser` (5) at once.
  - Blocks (Profile) are checked both ways when starting and on every send (after the conversation row is locked); a blocked conversation stays readable but cannot be written to. Refusals say `messaging.blocked`: people learn they cannot write, never who blocked whom (accepted, T-86).
  - A person whose account deletion is pending or done cannot start or send.
  - The app shows a safety notice in every conversation (no deposits before viewing, no codes or passwords).
- **Reports** (`messaging.report`): a participant reports a conversation or a message with a reason (`spam`, `scam`, `harassment`, `other`). The reported text is copied (evidence for moderation). Reporting the same message or conversation again stores nothing, and a person makes at most `Messaging:ReportsPerDay` (10) reports a day. There is no moderation queue until Phase 20 (K-130). The app offers blocking at the same time; a participant can also block from the conversation (`POST .../block`). The blocked person is always the other participant: the API takes no user ID, so nobody can block (or learn about) an arbitrary account.
- **Notifications:** a new message writes `messaging.message_received` v1 (conversation ID, recipient ID, subject kind and ID; never the text) to `messaging.outbox` → `messaging.events`.
  - It is written only for the first unread message since the recipient last read the conversation, so a burst of messages gives one push. **Amended 2026-12-27:** also when the last notification of a still unread conversation is at least `Messaging:NotifyAgainAfterMinutes` (15) old. Before, one missed notification silenced the conversation until it was opened.
  - Messages of one conversation that wait together (quiet hours) go out as one push.
  - The Notification module records it as kind `message_received` (not shown in the inbox, which is for alerts), with a `messages` preference. Message pushes are exempt from the daily alert cap; quiet hours apply. The push says only "New message". **Amended 2026-12-29** (owner's yes): it also names the ad ("About: …") with its picture, while the ad is online or for its advertiser; never the sender or the text.
- **Real time:** a SignalR hub at `/messaging/v1/hub` (permission `messaging.use`) sends `message` and `read` events to both participants after each commit, addressed by the token subject.
  - The app connects with a WebSocket and the token in the `Authorization` header: no token in the URL, so none in logs. Negotiation is skipped (WebSockets only).
  - Connections close when the token expires (`CloseOnAuthenticationExpiration`); the app reconnects with a fresh token.
  - Without a connection the app refreshes open messaging screens every `SHWEEAIN_MESSAGING_POLL_SECONDS` (build setting, 20 by default) and reconnects after 5, 15, 30 and then every 60 seconds.
  - **Amended 2026-12-27:** in the background the app closes the connection, fetches nothing and marks nothing read; pushes tell about new messages there. Before, a conversation left open marked new messages read, so the sender saw "Seen". Back in front it connects and catches up.
  - One Core.Api instance for now; a backplane is needed before scaling out (K-131).
- **Contact reveal** (`POST /messaging/v1/listings/{listingId}/contact`):
  - Returns the advertiser's contact channels that are verified, marked to show on listings (Phase 12 consent), and offered by this listing.
  - The caller must be signed in, have a verified email address, not be blocked either way and not be closing their account. At most `Messaging:ContactRevealsPerDay` (20) different listings a day per person; revealing the same listing again does not count.
  - Each reveal is stored (`messaging.contact_reveal`) for the limit; values are never logged. Requests have no contact values (Phase 15): they are contacted through chat only.
- **Account deletion:** requested → no new conversations or messages; deleted → every conversation the person took part in is removed with its messages (for both participants), with their reveals and the reports they made. Reports about them keep the copied text for moderation until retention rules exist (C-06, K-130).
- **Sharing:** the app shares the listing's website page in the reader's language (`<SHWEEAIN_WEB_BASE_URL>/{my|en}/listings/{id}`, the Phase 19 page, base from build configuration) with the title, price and basis, and shows a QR code of the same address. With no base address configured it shares text only, as before. Room Wanted requests are not shared (signed-in only, ADR-0015).
- **App links:** the app parses incoming links strictly (`AppLinks.listingId`): an `https` link with the website host, default port, no user info or fragment, and `/{my|en}/listings/{uuid}` only. Off until 2026-12-28; since then Android App Links are on for listing pages (domain and signing key exist; `LinkActivity`), iOS universal links wait for the iPhone part (K-84, K-132). The website already serves both association files from configuration (Phase 19) and 404s until it is set.
- **Message actions (2026-12-30, owner's wish):** reply (quotes the beginning of a message of the same conversation), one reaction per person from six fixed emoji (no free text, no push), copy (in the app only) and "delete for me" (a flag per side: the other person still sees the message and a report still copies it). The text as sent stays unchangeable in the database.
- **Editing and deleting for everyone (2026-12-30, owner's wish):** the sender can edit for `Messaging:EditMinutes` (15), at most `MaxEditsPerMessage` (10) times, marked "Edited", and can delete for both people at any time; a note stays. Neither sends a push. So that a scammer cannot remove the evidence, the first text and every version are kept until the conversation is erased, and a report copies them all with `[edited]` and `[deleted by the sender]`. The privacy notice and the delete question say so; the person's data download has them too. For the lawyer (C-06): whether keeping deleted messages for that year is fine.

**Consequences:**
- Tenants can reach advertisers in the app, and advertisers can reach people looking for rooms, without exposing phone numbers unless the advertiser consented.
- Core.Api now holds long-lived WebSocket connections; Messaging.Api remains the place to move them (with Notification) when scale needs it.
- Deleting an account removes conversations for the other participant too; this favours the deleted person's privacy and must be confirmed in the PDPA review (C-06).
