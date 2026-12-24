# Phase 17 Review — Messaging and Social Sharing

Date: 2026-12-21 · Reviewers: `code-reviewer` and `security-reviewer` agents (read-only, code reading only; they ran no tests). They reviewed the uncommitted Phase 17 changes. The implementing session then fixed the findings below; the fixes were not re-reviewed by the agents, and new tests cover them.

**Summary**
- **Code review:** no blockers; 3 major findings (all in the app's live-update state), 11 minor findings and some nits.
- **Security review:** no critical or high findings; 3 medium and 7 low.
- **Confirmed correct by both:**
  - every conversation route checks that the caller is a participant (404 otherwise);
  - a block always targets the other participant, never a user ID from the request;
  - the hub is WebSockets only, reads the token from the header (never the query string), needs `messaging.use` and closes when the token expires;
  - all SQL is parameterised;
  - events and pushes carry no message text and no sender;
  - contact reveal returns only verified, consented channels the listing offers, behind a verified email, limits and block checks;
  - module boundaries (ADR-0011) and configuration rules are kept.
- **Outcome:** every finding is fixed or tracked in KNOWN_ISSUES (K-130…K-135) and THREAT_MODEL (T-79…T-86).

## Code review — major

| ID | Finding | Outcome |
|---|---|---|
| CR-M1 / SR-L6 | A connect still in progress survived sign-out or an account switch (`_disposed` was reset on every build), so a socket opened with the previous person's token could stay open; two sessions could deliver events twice | **Fixed**: a generation counter; work for an older generation closes its session and stops; retries check it too. The Messages page watches the connection whether or not someone is signed in, so signing out closes the socket at once (test "signing out closes the live connection") |
| CR-M2 | No catch-up after the live connection came back, or on return from the background: messages sent meanwhile were missing until the thread was reopened | **Fixed**: the thread and list refresh when the connection changes to connected and on app resume; the tab badge refreshes on resume. The client also closes a connection that has heard nothing for 35 s (CR-m10). Test "after the connection drops, it reconnects and catches up" |
| CR-M3 | Notifiers wrote back the copy of state they read before an HTTP call, so a message arriving during mark-read (or refresh, load-older, load-more) could disappear | **Fixed**: every write merges into the latest state; one mark-read at a time; unread becomes `lastSeq − newest read` and a second mark-read follows when newer messages arrived; a fetched conversation never replaces a newer one shown by live events |

## Code review — minor and nits

| ID | Finding | Outcome |
|---|---|---|
| CR-m1 | The live notifier passed the request's cancellation on and let it escape after the commit | **Fixed**: hub sends use `CancellationToken.None` and every failure is only logged |
| CR-m2 | Unread could be counted twice (a poll then the live event, or duplicate sessions) | **Fixed**: messages already shown (by sequence) are ignored in the thread and the list. Test "a repeated live message is shown and counted once" |
| CR-m3 | The app limited length in user-perceived characters, the server in UTF-16 units; `message_too_long` showed a generic error | **Fixed**: the composer limits UTF-16 units; `message_too_long` has its own message (new string). The server setting can still be lower than the app's 2000 (K-135) |
| CR-m4 | Errors in report details named the message body | **Fixed**: `messaging.details_*` codes, reported on `details`. Unit test |
| CR-m5 | Two starts at the same moment answered 409 to the second | **Fixed**: on the conflict the message goes to the conversation that won |
| CR-m6 | Report-and-block is not atomic; a retry duplicated the report | **Partly fixed**: reporting the same message or conversation again stores nothing (SR-M1). A block that fails (block limit) still answers an error after the report was kept (K-134) |
| CR-m7 | An owner blocking a tenant stored their own listing as the block's source | **Fixed**: the source listing is set only when a tenant blocks from a listing conversation. Unit test. There is no unblock screen in the app (K-134) |
| CR-m8 | Message pushes held back by quiet hours all arrive at 08:00, one per conversation, even if already read elsewhere | **Tracked** (K-134) |
| CR-m9 | The tab badge was fetched once until a messaging screen opened | **Fixed** with CR-M2 (refresh on resume); no timer outside messaging screens |
| CR-m10 | The client never noticed a dead (half-open) connection | **Fixed**: closed after 35 s without a frame (the server pings every 15 s), then reconnects |
| CR-m11 | No real-database concurrency tests (parallel starts, reveals at the limit, send against mark-read) and no app reconnect tests | **Partly fixed**: app reconnect, sign-out and duplicate tests added; database concurrency tests are still to write (K-135) |
| Nits | Missing counts defaulted to 0 in the app; `HubMaxReceiveBytes` read twice; body cap fixed at 32 KiB; list query ORs starter and owner; hiding sends no live `read`; hub connects not limited | Counts: **fixed** (a conversation without them is not shown). Hub connects: **fixed** (SR-M3). The rest **tracked** (K-135) |

## Security review

| ID | Finding | Outcome |
|---|---|---|
| SR-M1 | Reports could be repeated without limit, each copying up to 5 × 2000 characters, kept forever | **Fixed**: one report per reporter and conversation (or message), `Messaging:ReportsPerDay` (10) under the user lock. Retention and the moderation queue: K-130, T-85. Unit test |
| SR-M2 | The migration left the runtime role able to write `__ef_migrations_history`, truncate tables and update messages and reports | **Fixed**: revoked in the Messaging migration; history and truncate also revoked for `notification` (in `NotificationMessages`) |
| SR-M3 | Unlimited hub connections per user | **Fixed**: `messaging-connect` rate limit (`Messaging:HubConnectsPerMinute`, 10) and at most `MaxHubConnectionsPerUser` (5) open per person per process (newer ones aborted). Unit test. Gateway connection limits with the deployment work (T-84) |
| SR-L1 | Invisible characters beyond U+FFFF passed the text check | **Fixed**: checks whole code points; refuses surrogates, private use and unassigned code points too. Unit tests (tag characters, U+1BCA0, lone surrogate; emoji still allowed) |
| SR-L2 | A block committed between the check and the insert let one message through | **Fixed**: block and closing checks run after the conversation row is locked |
| SR-L3 | Reporting was allowed while one's own account was closing | **Fixed**: refused (`account_closing`). Blocking stays allowed while closing (harmless) |
| SR-L4 | `messaging.blocked` tells a person they were blocked | **Accepted** and recorded (ADR-0017, T-86): people need to know why they cannot write; the reason never says who blocked whom in a conversation |
| SR-L5 | Published outbox rows keep recipient and conversation IDs; a late event can create a notification row for a deleted account | **Tracked** with the outbox retention gap (K-127). The Notification consumer already refuses deleted accounts (Phase 16, T-76) |
| SR-L6 | Live connection could outlive sign-out | **Fixed** with CR-M1 |
| SR-L7 | Copied contact values stay in the clipboard | **Accepted**: the person chose to copy (K-134) |
| New threats | Report flooding, hub connection exhaustion, supplementary-plane characters, block disclosure, contact scraping with many accounts | Added as T-84…T-86 and to T-80, T-81 |

## Tests after the fixes

- .NET: all projects pass (see IMPLEMENTATION_STATUS for the counts), build with 0 warnings.
- Flutter: 277/277, analyzer clean.
- Not run: CI (K-08), the local stack with the new migrations, a device or emulator (K-100), WebSockets through the gateway (K-131).
