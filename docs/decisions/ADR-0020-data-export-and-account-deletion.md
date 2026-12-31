# ADR-0020 Data export and account deletion in the app
Status: **Accepted** (owner, 2026-12-24)

**Context:** The app stores require account deletion inside the app (C-10) and the PDPA gives people access to their data (C-06). Only a deletion API existed (K-159), it needed no recent sign-in (K-55), and someone reported for a scam could finish deleting before staff acted (K-160).

The owner decided on 2026-12-24:
- **Sign in again** just before both a deletion request and an export.
- **Export:** one ZIP with the person's data, own chat messages only, and photos.
- **An open urgent report** delays the final deletion until it is decided, at most 30 days after the request. Ads are hidden at once.
- **A public information page** in English and Myanmar for Google Play; contact address to follow.

**Decision:**
- **Recent sign-in:** `auth_time` in the access token must be at most `RecentSignIn:MaxAgeMinutes` (5) old, else 403 `auth.recent_sign_in_required`. The check runs before the rate limiter, so refused calls cost the person nothing. Cancelling needs none. The app signs in with `prompt=login` and keeps the new tokens only when they belong to the same account.
- **Export:** `POST /profile/v1/me/export` streams the ZIP. Each module supplies its part (`IPersonalDataSource`, or `IPersonalDataPages` for messages) with explicitly listed columns. Saved items come from Search.Api with the person's own token. If a part is missing the answer is an error; if streaming fails the file has no valid end. One export per person and `Export:MaxConcurrent` per process, 5 a day, 30 minutes at most, audited.
- **The hold** is a port (`IAccountDeletionHold`) answered from Admin's cases. It moves only the internal retry time.
- **Nobody learns from this that they were reported.** Deleted ads and requests, ended ads past their period, and photos outside the exported ads are left out for everyone. The delay does not change the profile, and the texts only say that deletion can take up to 30 days.

**Consequences:**
- An account that still works after the planned date is a hint in itself. Only the same period for everyone would remove it (owner's choice, K-168).
- The export does not list what is kept for a report; the README in the ZIP says so in general words.
- A suspended person cannot sign in, so they need the contact address (K-169).
- After the person confirms, an older refresh token of the same Keycloak session also counts as recent for five minutes (K-167).
- Core.Api needs `Export:SearchApiBaseUrl` (https outside Development).

**Added 2026-12-31 (owner):** the person gets an e-mail when a deletion is asked for and one when it is done. The address is read just before the erasure and never stored; a deletion never waits for an e-mail (K-218).
