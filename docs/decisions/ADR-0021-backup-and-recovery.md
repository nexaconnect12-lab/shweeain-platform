# ADR-0021 Backup and recovery: encrypted sets kept 14 days, restored only into an empty stack
Status: **Accepted** (owner, 2026-12-24)

**Context:** NFR-DR-01 asks for backups with a tested restore; none existed. Hosting is not chosen (D-16). Deleted accounts stay in backups until these expire (ADR-0019).

The owner decided on 2026-12-24: at most 24 hours lost, better if the hosting offers it; backups kept 14 days; a second, encrypted copy elsewhere; practice with a copy of the local data.

**Decision:**
- **One set per day** holds both databases, the photos and the unit-number key ring. Secrets are not in it.
- **Encrypted with GnuPG to a public key** while it is read. The server never holds the private key. gpg was chosen because it is on every Linux server and streams files of any size.
- **Order:** database `shweeain`, then `keycloak`, then photos, so what the first part mentions exists in the later ones. Row counts come from the same snapshot as the dump.
- **Kept at most as long as the deletion waiting time (14 days).** A restored backup then still holds every request, and the normal job deletes the account again. No separate list of deleted people is needed.
- **Restore only into empty databases**, refused otherwise.
- **The broker is not saved.** `outbox-replay` marks recent outbox rows as unsent. This is safe because consumers ignore events they know.
- **The database decides which photos exist:** the import skips photos without a row.

**Consequences:**
- Losing the private key means losing every backup.
- The files are checked against damage, not against a deliberate exchange (K-181).
- Every set holds all photos; with many photos this needs storage versioning instead (K-182).
- Raising `Profile:DeletionGraceDays` changes nothing here; lowering it below 14 needs a shorter `--keep-days` (`SHWEEAIN_DELETION_GRACE_DAYS` tells the script).
