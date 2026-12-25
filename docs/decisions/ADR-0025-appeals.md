# ADR-0025 Appeals against removed ads and suspensions
Status: **Accepted** (approved by the owner 2026-12-25)

**Context:** A member whose ad was removed or whose account was suspended had no way to have the decision checked (K-144).

The owner decided on 2026-12-25: appeals are for ads a moderator removed and for suspensions; a refused ad keeps its existing way (correct it and send it again); a suspended person writes an e-mail; somebody other than the person who decided answers; 30 days; each decision once.

**Decision:**
- **Removed ads (listings and Room Wanted):** the owner of the ad sees the reason in the app and can ask once, with an explanation of at most 1,000 characters.
- **Suspensions:** a suspended person cannot sign in, so the sign-in page shows an address to write to (`SUPPORT_EMAIL`; nothing is shown when it is empty). Staff check that the e-mail comes from the account's own address and record it in the portal with the day it arrived. That day counts for the time limit. Staff answer by e-mail.
- **Who decided** comes from the newest audit entry about the removal, or from the suspension. Without an audit entry (K-136) nobody can say who must not decide, so there is no appeal.
- **Who answers:** `reports.handle` plus the permission for the original action (`listing.moderate`, `wanted.moderate` or `users.suspend`), and never the original decision maker or the member. The domain and a database check both enforce this. With one member of staff, an appeal waits.
- **Accepted:** the ad comes back hidden (`paused`), and the owner shows it again. It comes back `expired` when its time is over, the same offer is online elsewhere, or the member has no place for another request. A request that was never shown goes back to review. A suspension is lifted in the same transaction.
- **Closed without a decision:** the ad was deleted, the suspension was lifted or replaced, or the account was deleted.
- **Told to the member:** inbox and push for ads (`restored`, `appeal_declined`), without the staff note and without who decided.
- **Audit:** `appeal.recorded`, `.accepted`, `.declined`, `.closed` on the ad or account. The explanation is not copied into the audit log.
- **Answer within 7 days** (`Admin:AppealResponseHours`, 168) before an appeal shows as overdue. This number was chosen while building, not by the owner.
- **Retention:** closed appeals 2 years, at least 1 (`Retention:ClosedAppealDays`, 730). Account deletion closes open appeals and erases the explanation. Appeals are in the data export.

**Alternatives:** a public web form for suspended people (rejected by the owner: e-mail is enough now, and a form open to everyone needs abuse protection); a second appeal (rejected by the owner); showing the ad again at once when accepted (rejected: the room may be gone after weeks).

**Consequences:** at least two people with the right role are needed. Limits: K-191.
