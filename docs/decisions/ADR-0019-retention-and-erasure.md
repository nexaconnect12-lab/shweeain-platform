# ADR-0019 Retention and erasure: one job, report cases hold ads, and a one-way code of suspended addresses
Status: **Accepted** (owner approval of Phase 21 privacy and retention, 2026-12-24)

**Context:** Deleting an account left archived ads, addresses, history and event copies behind (K-51, K-52, K-107, K-118, K-127), and chats and reports had no period (K-130, K-133). A suspended person could delete the account and register again with the same address (K-142).

The owner decided on 2026-12-24:
- **Account deletion** erases the person's ads and their history. Ads with a report case stay until the case is erased.
- **Ads of active people:** 90 days after they deleted them, one year after they ended.
- **Chats** one year after the last message; **report cases** with the copied message text two years after closing. The audit log stays 7 years.
- **Ban evasion:** keep only a scrambled form of the address of an account deleted while suspended, for two years; suspend a new account with that address; staff can lift it.

**Decision:**
- **One job in Core.Api** (`Retention`, hourly) runs independent steps through each module's own port; one failing step does not stop the others. Cases go first, because they hold ads.
- **Holds are ports** (`IListingRetentionHolds`, `IWantedRetentionHolds`), answered from Admin's cases. Without an adapter everything is held. A case about a chat holds the ad the chat was about: `messaging.report_filed` v1 now carries `subjectKind` and `subjectId` (added fields; older events still work).
- **Held ads of deleted accounts** are closed, lose the unit number and carry `owner_deleted_at`; they go in the same run as their case.
- **Message reports outlive both people.** When the reporter leaves, only their ID is removed. This changes ADR-0017, where those reports were deleted.
- **The append-only tables stay append-only for the runtime role.** Functions with the owner's rights erase ended rows only, and cases and suspensions only a year or more after their end.
- **The code** is HMAC-SHA-256 with a secret key (`BlockedIdentity:Key`), of the verified address in lower case, without a "+tag" and, for Gmail, without dots. The address itself is never stored or logged. The key is required outside Development and Testing; without it the feature is off.
- **Accounts are checked once**, before their first change, not at registration, because Keycloak owns registration. If the check cannot be made, changes get 503 `account.check_unavailable`; reading works. Staff accounts are never suspended this way. The actor is `00000000-0000-0000-0000-000000000001` with the role `system`.
- **Published outbox rows** are deleted after 7 days by the relay, outside the publish path.
- **Added 2026-12-28 (owner's yes): registrations nobody confirmed** are deleted at Keycloak after 7 days (`Profile:UnconfirmedAccountDays`), unless the account is staff, suspended or has a profile here (K-206).

**Consequences:**
- Erasure cannot be undone; backups keep the data until they expire.
- Anyone's report keeps an ad for up to two years after its case closes (K-166).
- Changing the key forgets every stored code (K-164).
- The database check guards against mistakes, not against a compromised Core.Api (K-161).
- The periods and the code need the PDPA review (C-06) before launch.
