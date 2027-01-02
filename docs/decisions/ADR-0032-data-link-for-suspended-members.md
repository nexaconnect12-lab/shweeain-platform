# ADR-0032 Suspended members reach their data through a link sent to the account's address
Status: **Proposed** (built 2026-12-27 on the owner's word "Build it"; the design awaits the owner)

**Context:** A suspended member cannot sign in, so they can neither download nor delete their data, although they have the right to both (K-203). An e-mail asking for it proves nothing: a sender address can be forged.

**Decision:**
- Staff find the account by its exact e-mail address (`POST /admin/v1/users/find`, permission `users.view`) and press "Send the link" (`POST /admin/v1/users/{id}/data-link`, permission `reports.handle`, as for appeals received by e-mail). The link goes to the confirmed address stored in Keycloak, never to an address staff type. Staff see neither link nor data.
- **The link** opens `/{lang}/my-data` on the website: download, delete, or keep the account while a deletion is waiting. Being able to read the mailbox is the proof, as for a password reset.
- 256 random bits; the database holds only their SHA-256 (`profile.data_link`, one row for each account, deleted with the profile). It works for 72 hours, for 5 downloads, only while the account is suspended; a new link ends the last one; at most one every 10 minutes (`DataLink:*`).
- The secret stands after `#` in the address and travels in request bodies, so no server log holds it.
- Core.Api sends this e-mail itself (`Email:*`, the SMTP account Keycloak uses). Without it the button says that e-mail is not set up.
- Search by address, sending, download, deletion and cancelling are in the audit log, without the address.

**Rejected:** staff download the file and send it (staff would see private messages, and could send it to the wrong person); letting suspended people sign in with fewer rights (every endpoint would have to know about it).

**Consequences:**
- Whoever gets hold of the e-mail within 72 hours can download the data or ask for deletion. A deletion waits 14 days and can be cancelled with a new link.
- Saved rooms and searches (added 2027-01-02, K-204): Search.Api answers only the person's own sign-in, which is missing here. Core.Api therefore sends a ticket: the person's ID and an end two minutes away, signed with a key derived from `SEARCH_CURSOR_KEY`, which both services get (`Export:SavedItemsKey`, `Search:CursorSigningKey`). `POST /internal/v1/saved-items` is not forwarded by the gateway and answers 404 without a valid ticket. Without the key the download comes without them and the file says so. Rejected: letting Core.Api read the tables of search, and a service account in Keycloak (a change of the live sign-in server for one reading).
- Staff with `users.view` can learn whether an address has an account. Each search is recorded.
