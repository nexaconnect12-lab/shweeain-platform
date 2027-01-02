# Disaster recovery

Owner decisions of 2026-12-24 (ADR-0021): at most **24 hours** of data lost and back online within **4 hours**
(NFR-DR-01), backups kept **14 days**, and a second, encrypted copy at another place.

## 1. What is saved

| Data | Saved | If lost without a backup |
|---|---|---|
| Database `shweeain` (ads, profiles, chats, reports, saved searches, audit log) | Yes | Gone |
| Database `keycloak` (accounts, passwords, one-time-code set-up) | Yes | Nobody can sign in |
| Photos (object storage) | Yes | Gone |
| Unit-number key ring (`DataProtection:KeysPath`) | Yes, still locked with its certificate | Encrypted unit numbers unreadable for ever |
| Secrets: `.env`, key-ring certificate and password, `BlockedIdentity:Key`, service passwords, store signing keys | **No.** Keep them in a password manager, with a second person able to reach it | Unit numbers unreadable, blocked addresses forgotten, app updates impossible |
| Search index | In the database backup; can also be rebuilt | `rebuild-search-index` |
| RabbitMQ, Redis | No | Messages are sent again from the database (step 5 below); the cache refills itself |

## 2. The backup key (once, before the first real backup)

The server gets only the public key, so someone who breaks into it cannot read old backups.
**Without the private key and its passphrase no backup can be opened, by anyone.**

1. On your own computer, not on the server: `gpg --quick-generate-key "ShweEain backup" rsa4096 encrypt never`, with a strong passphrase. On Windows run these commands in Git Bash: started from PowerShell, its `gpg` stops with "failed to start keyboxd".
2. `gpg --armor --export "ShweEain backup" > backup-public-key.asc` goes to the server.
3. `gpg --armor --export-secret-keys "ShweEain backup" > backup-private-key.asc` goes to two safe places apart from each other (for example the password manager and a USB stick in a safe), then delete the file.

## 3. Daily backup

```bash
scripts/backup/backup.sh --to /backup/shweeain --recipient backup-public-key.asc --key-ring <DataProtection:KeysPath>
scripts/backup/check-backups.sh --in /backup/shweeain
```

- Needs Docker, gpg, .NET and a Release build of Core.Tools with its settings (`Postgres`, `Media:S3`).
- Run it once a day by a timer, and alert when either command fails. `check-backups.sh` fails when the newest set is older than 26 hours or damaged.
- Copy the folder to the second place after each run. The files are encrypted already. That place must also delete files after 14 days: `scripts/backup/fetch-backups.sh`, run there, does both (set-up: `infrastructure/server/README.md`). It keeps the last copies when no fresh one arrives.
- Sets older than 14 days are deleted after a successful run. A longer time is refused: a restored backup must still hold the request of every account deleted since, so that the deletion runs again.

The beta server (ADR-0028) makes a set every night and the owner's computer keeps the second copy; `infrastructure/server/check-server.sh` writes an e-mail when the newest set is too old (on since 2026-12-26). Production hosting is open (D-16, K-180). With a managed database, switch on its continuous backup too (kept 14 days at most); it reduces the loss to minutes.

## 4. Restore

**The server of ADR-0028:** `infrastructure/server/restore.sh` does steps 2 and 4, and steps 1, 2, 4, 5 and 6 of the next section; commands in `infrastructure/server/README.md`, "Restore onto a new server". Below is the general way.

Write down when it happened, what is broken and who decides. Do not delete the broken server: it may hold newer data.

1. **New stack:** new server or new volumes, same version of the code, secrets from the password manager.
2. **Database only:** `docker compose up -d postgres`. Keycloak and the services stay off. For photos also start the storage.
3. **Private key:** `gpg --import backup-private-key.asc` on the machine that restores. Remove it afterwards.
4. **Restore the newest good set:**

   ```bash
   scripts/backup/restore.sh --from /backup/shweeain/shweeain-<time> --key-ring-to <DataProtection:KeysPath>
   ```

   It checks the files, refuses a database that has tables, and compares the row counts of every table.

## 5. After the restore, before people come back

RabbitMQ and Redis must be **new and empty**. Old messages could be newer than the restored database.

| # | Step | Why |
|---|---|---|
| 1 | `Core.Tools migrate`, if the code is newer than the backup | Same database structure as the code |
| 2 | `Core.Tools outbox-replay --since <one hour before the backup time>` | Messages that were on their way, for example a report about a scam, are sent again. Known ones are ignored |
| 3 | `Core.Tools photos-verify --delete-orphans`, only if the old photo storage is still used | Removes photos uploaded after the backup, which no ad knows |
| 4 | `docker compose up -d`, then start the services with `Profile__DeletionWorkerEnabled=false` | See below |
| 5 | `Core.Tools unit-numbers-verify` | The key ring and its certificate belong to this database |
| 6 | `Core.Tools reconcile-search` (`--fix` if it reports differences) | Search shows the right ads |
| 7 | Sign in, search, open an ad with photos, send a message, sign in to the staff portal | Seen by a person |
| 8 | Tell people which hours are lost | They may have to post or cancel again |

**Things people did after the backup are undone.** Staff must check these by hand:
- **Cancelled account deletions** are planned again. That is why deletions stay off (step 4). Tell people, wait three days, then remove the setting.
- **Suspensions and rejected ads** are undone. Go through the moderators' notes and repeat them.
- **Accounts deleted since** come back until deletions are on again. The job then deletes them, because the backup still holds their request.

A personal data breach (stolen data, not only lost data) also has legal deadlines: see the PDPA review (C-06).

## 6. Smaller losses

| Lost | Do |
|---|---|
| Only RabbitMQ | New volume, start, then `outbox-replay --since <last time it worked>` (events are kept 7 days) |
| Only Redis | Restart it |
| Only photos | `gpg --decrypt <set>/photos.tar.gpg \| dotnet ShweEain.Core.Tools.dll photos-import`, then `photos-verify` |
| Only the key ring | `gpg --decrypt <set>/key-ring.tar.gpg \| tar -C <DataProtection:KeysPath> -xf -` |
| A few rows changed by mistake | Restore into a separate stack and copy those rows by hand. Never restore over the live database |

## 7. Drills

`scripts/backup/drill.sh` backs up the local stack (reading only), restores it into new containers, compares tables, owners, permissions and row counts, starts Keycloak on the restored accounts, and removes everything it made. `--synthetic` does it with made-up data; CI runs that (`restore-drill.yml`). `--set <folder>` restores a set that exists, such as the server's, with the real private key; the databases of the drill are removed afterwards.

Run a drill before launch and at each release, and once with the production backup, the real private key and a new server, measured with a clock. Only that shows whether 4 hours are enough.

| Date | Source | Result |
|---|---|---|
| 2026-12-24 | Synthetic: 78 tables, 5 ads, 1 photo | Passed: backup 3 s, restore 9 s (tiny data, no statement about real times) |
| 2026-12-24 | Local stack: 78 + 101 tables, 6 ads, 9 photo files, 4 accounts | Passed: backup 6 s, restore 10 s, Keycloak started on the restored accounts (small data) |
| 2026-12-26 | Test server's first set (made on the server, copied, opened with the real private key by the owner): 84 + 101 tables, 1 ad, 6 photo files, key ring | Passed: restore 15 s on the owner's computer, Keycloak started on the restored accounts (tiny data; not yet onto a new server) |
| 2026-12-28 | Invented data in two separate copies of the server setup on the owner's computer (one ad with photo, drafts with unit numbers, a message, two members), the first one stopped, the second restored with `infrastructure/server/restore.sh` in practice mode | Passed: 86 + 101 tables, 3 photo files, 3 unit numbers readable; 44 s without building the programs. Both members signed in with their old passwords, message, photo and unit number were there. Says nothing about the time on a rented server |
| 2027-01-02 | The live server's set of 2026-12-31 19:00 UTC onto a rented server (4 GB, 2 CPUs, Singapore) with the owner's private copies and the real private key, `restore.sh` in practice mode, done by the owner | Passed: 89 + 101 tables with equal row counts, 147 photo files, 11 unit numbers readable; rooms, photos and the staff portal worked, and nothing could be reached once the tunnel was closed. About 36 minutes from the rented server to `RESTORED`: 7 minutes building, 2 minutes restoring, the rest setting up and copying. Newer migrations were applied to the older data. The search check said 4 of 15 ads behind, and still did minutes later. The live server had 0 of 19 behind; its search list was rebuilt on 2027-01-01, after this backup. Some changes raise an ad's version without an event for Search (the availability question, for example), which is the likely cause; the 4 ads themselves were not looked at. Since then the guide rebuilds the search list after every restore. Server deleted the same day (the owner's word). Not tried: `prepare real` with the real addresses, certificates and e-mail |
