# Test server (mobile beta)

One Linux server that runs everything with Docker Compose. Decision and limits: `docs/decisions/ADR-0028-beta-server.md`.

| Address | What | Who can use it |
|---|---|---|
| `https://api.DOMAIN` | API for the app (gateway) | everyone |
| `https://login.DOMAIN` | Sign-in, only the members' realm | everyone |
| `https://DOMAIN` | Website: room pages, account deletion | everyone, hidden from search engines |
| `https://staff.DOMAIN` | Staff portal | staff with password and one-time code |

Databases, message broker, photo store and the Keycloak administration console are not reachable from the internet.

## Before you start

- A server in Singapore: Ubuntu LTS, 2 CPUs, 4 GB memory (8 GB is safer: the running containers used about 1.8 GB in the trial, building them needs more), 40 GB disk.
- A domain with four DNS **A** records to the server: `DOMAIN`, `api`, `login`, `staff`. At Cloudflare set them to "DNS only": through its proxy the server would see Cloudflare instead of the visitors. **No AAAA (IPv6) records:** Docker would show all IPv6 visitors as one address, and one busy visitor could use up the limits of all others.
- An e-mail provider with SMTP and STARTTLS (host, user, password), and a sender address it accepts. Owner's choice: Resend, with `SMTP_HOST=smtp.resend.com`, `SMTP_PORT=2587` (DigitalOcean blocks 25, 465 and 587), `SMTP_FROM=no-reply@toheain.com`, `SMTP_USER=resend` and an API key with sending access only as `SMTP_PASSWORD`. Free plan: 100 e-mails a day, so invite testers in groups.
- Firewall: only 22 (SSH, with a key, from your address if possible), 80 and 443.
- Docker Engine with the Compose plugin, from Docker's own package source; `git`, `openssl`, `gnupg`.

## DigitalOcean (owner's choice 2026-12-26)

OVHcloud, chosen first, had no server left in Singapore. Droplet: **Singapore (SGP1)**, **Ubuntu LTS**, Basic, Regular, **4 GB, 2 CPUs, 80 GB** (US$24 a month before GST), IPv6 off, sign-in with an SSH key only.

- **4 GB is enough** (2026-12-26): all images were built there one at a time, and the running system used 1.9 GB with an empty database. `prepare-server.sh` adds 4 GB of swap. If a build ever fails: power off, resize to 8 GB with "CPU and RAM only", build, resize back.
- The first user is `root`. Copy `prepare-server.sh` to the server and run it:
  1. as `root`: `bash prepare-server.sh setup` (updates, user `ubuntu` with the same key and `sudo`, swap, firewall, Docker);
  2. as `ubuntu`, in a new window: `sudo bash prepare-server.sh lock` (switches off root and password sign-in; refuses when started by anyone else, so a key that does not work locks nobody out).
- Our backups replace DigitalOcean's paid ones. A server that is switched off still costs money until it is deleted.

## Set up

```bash
git clone https://github.com/nexaconnect12-lab/shweeain-platform.git
cd shweeain-platform/infrastructure/server
bash new-env.sh          # random passwords and keys into .env; shows none
nano .env                # replace every CHANGE_ME; put values with special characters in single quotes
for s in gateway core search indexer migrate web admin; do docker compose build $s || break; done   # one at a time: 4 GB
docker compose up -d
docker compose ps        # "healthy" or "Up"; "migrate" is not listed because it has finished
docker compose run --rm migrate import-reference /seed/reference/reference-v3.json
docker compose run --rm migrate import-location /seed/location/singapore-v1.json
docker compose restart web   # it remembers the empty station list otherwise
docker compose exec -T keycloak bash /opt/keycloak/data/import/limit-account-admin.sh   # fewer rights for Core.Api, see "Staff"
```

Keycloak restarting again and again with "Unexpected character" in its log: a value in `.env` contains a double quote, which breaks the realm file (seen with a command pasted in place of the SMTP password).

Keep a private copy of `.env` and `secrets/keyring.pfx` outside the server. Without them a backup cannot be used fully. Copy `.env` again after every change of it.

**MRT stations and postal codes:** `singapore-v1.json` holds the real stations and towns. Never import `synthetic-location-v2.json` here: its stations are invented. Postal codes are looked up at OneMap when a member types one, with the account in `ONEMAP_EMAIL` and `ONEMAP_PASSWORD`; without it nobody can post an ad. A wrong password shows in `docker compose logs core` as "OneMap refused the sign-in".

The realm file is read only when Keycloak starts with an empty database. Later changes to SMTP values in `.env` do not reach it: use the administration tool `kcadm.sh` in the container, as `add-staff.sh` does.

## Room links in the Android app

Android opens `https://<domain>/en/listings/…` in the app only when the website names the app's signing keys. Put the
SHA-256 fingerprints into `.env`, with a comma between them, and renew the website (`docker compose up -d --no-deps web`):

- Google Play's key: Play Console, the app, app signing page ("App signing key certificate").
- The upload key, for builds installed by hand: `apksigner verify --print-certs <file>.apk`.

`https://<domain>/.well-known/assetlinks.json` then shows them. Phones check when the app is installed or updated.

## Staff

```bash
bash add-staff.sh person@example.com moderator   # sends an e-mail: password and one-time codes
bash add-staff.sh person@example.com moderator   # again, when they are done: gives the role
bash remove-staff.sh person@example.com          # takes every staff role away and signs the person out
```

`limit-account-admin.sh` (see "Set up") has to run once before the second step. It takes from the account Core.Api uses at Keycloak the right to give roles and to change staff accounts, which are in the group `staff-accounts`. It can be run again at any time; with `undo` at the end it gives the old right back. Give and remove staff roles with these scripts only: a role given in the Keycloak console is protected only after `limit-account-admin.sh` ran again.

Suspending a staff member in the portal closes the portal to them at once. To end their sign-in as well: `remove-staff.sh`, then suspend them again.

Somebody who does not confirm the address within 7 days is deleted like every unconfirmed registration: start again.

## Sign in with Google

Off until the owner has a client at Google. The privacy notice on the website must name Google sign-in first.

1. [Google Cloud console](https://console.cloud.google.com/auth/overview), "Google Auth Platform": app name, support address, home page, privacy notice and terms of the website, authorised domain, audience "External", scopes `openid`, `email`, `profile` only.
2. Clients, create, type **Web application** (the phone app signs in through the sign-in page, so no Android client), authorised redirect URI `https://login.<domain>/realms/shweeain/broker/google/endpoint`.
3. `GOOGLE_CLIENT_ID` and `GOOGLE_CLIENT_SECRET` in `.env`, then:

```bash
docker compose up -d --no-deps keycloak   # sign-in is away for about a minute
bash google-sign-in.sh on                 # "off" switches it off again
```

4. For everybody: "Audience", "Publish app" (a project in "Testing" is meant for its test users). Google shows the name and logo of the app only after its brand verification, which needs the domain confirmed in Google Search Console (a TXT record in the DNS that must stay). Start it on the page "Branding", icon ⓘ at the top right; after "unknown error" reload and try again. Logo: `docs/store/google-sign-in-logo-120.png`.

An address that has an account already is connected only after a link in an e-mail. Staff need their one-time code with Google as well; the staff portal does not show the button.

## Sign in with Apple

Off until the owner has set it up at Apple. Keycloak has no Apple sign-in of its own; the add-on is described in `../keycloak-providers/README.md`. Everything below is at [Certificates, Identifiers & Profiles](https://developer.apple.com/account/resources). The privacy notice on the website must name Apple sign-in first.

1. Identifiers, +, **App IDs**, App: bundle ID `com.toheain.app` (explicit), capability "Sign in with Apple".
2. Identifiers, +, **Services IDs**: such as `com.toheain.signin`. Then open it, tick "Sign in with Apple", Configure: primary App ID `com.toheain.app`, domain `login.<domain>`, return URL `https://login.<domain>/realms/shweeain/broker/apple/endpoint`.
3. Keys, +: "Sign in with Apple", Configure with the same App ID. The `.p8` file can be downloaded **once**: keep it with the other private files, never in the repository or a chat.
4. Services, **Sign in with Apple for Email Communication**: add the sender address of `SMTP_FROM` and its domain. Without it no e-mail reaches people who hide their address.
5. In `.env`: `APPLE_SERVICES_ID`, `APPLE_TEAM_ID` (under "Membership details") and `APPLE_KEY_ID` (also in the name of the `.p8` file).
6. `APPLE_PRIVATE_KEY` is the text of the `.p8` file in one line, without its first and last line. Pasting it into a hidden prompt failed once, so send it straight from the PC. The line must not be in `.env` yet, not even empty:

```powershell
(Get-Content AuthKey_XXXXXXXXXX.p8 | Where-Object { $_ -notmatch '-----' }) -join '' | ssh -i <key> ubuntu@<server> 'cd shweeain-platform/infrastructure/server && K=$(tr -cd A-Za-z0-9+/=) && if grep -q ^APPLE_PRIVATE_KEY= .env; then echo ALREADY THERE; elif [ ${#K} -gt 150 ] && [ ${K:0:2} = MI ]; then { echo; echo APPLE_PRIVATE_KEY=$K; } >> .env && echo SAVED; else echo WRONG KEY, nothing saved; fi'
```

Before switching on, open `https://appleid.apple.com/auth/authorize?response_mode=form_post&scope=name%20email&response_type=code&state=x&client_id=<Services ID>&redirect_uri=<return URL>`: "Invalid client" means that the Services ID is missing or not saved, "Invalid web redirect url" that the address differs.

```bash
docker compose up -d --no-deps --wait keycloak   # sign-in is away for a minute or two
bash apple-sign-in.sh on                         # "off" switches it off again
```

Keycloak keeps the token that Apple gives with a sign-in, for one purpose: ending that sign-in when the account is deleted. Run `apple-sign-in.sh on` once more after the update that brought this (2026-12-31); people who signed in before get a token with their next sign-in.

Apple tells the name only the first time. Somebody who deleted the account here and comes back is asked to type it. The add-on does not check for which app an answer of Apple was made; on the sign-in page the answer comes from Apple itself, so this is safe. **Never switch on "token exchange" for other providers in Keycloak**: it would let answers for foreign apps in (`KeycloakTests` checks that it is closed).

## App versions

The app asks the server which versions are current (`GET /profile/v1/app-versions`). Numbers are build numbers, as in Google Play and in brackets under "App version" in the app. Builds before 20 do not ask. The iPhone has its own numbers, as in TestFlight and the App Store: `bash app-version.sh iphone newest 5`.

```bash
bash app-version.sh show
bash app-version.sh newest 21    # older apps show a notice with "Update" and "Not now"
bash app-version.sh oldest 20    # apps older than 20 show only a page that asks for the update
bash app-version.sh off
```

Set `newest` only when Google Play offers that version to **everybody** (not during a review or a staged rollout). Use `oldest` only for a serious fault: people with an older version cannot use the app until they update. The script refuses an oldest version above the newest. It restarts the core service; phones notice within about an hour of use, or at the next start.

## Update

```bash
bash backup.sh ~/backups ~/backup-public-key.asc
git pull --ff-only
docker compose build && docker compose up -d     # "migrate" brings the database up to date first
```

A new required setting stops `docker compose` with "set in .env": add it as in `.env.example`. After changed sign-in pages: `docker compose restart keycloak`.

### Once: database image 17-3.7

The first update after the change of the database image (from 17-3.6). The site is down for a few minutes. After the backup and `git pull`:

```bash
docker compose stop gateway core search indexer keycloak
docker compose up -d --wait postgres
docker compose exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d postgres' < ../database/upgrades/postgis-17-3.7.sql   # shows 3.7.0 and t for every database
docker compose build && docker compose up -d
bash check-server.sh --show
```

## Backup

`bash backup.sh <folder> <public-key.asc>` makes one encrypted set (databases, photos, key ring). How to create the key and how to restore: `docs/operations/DISASTER_RECOVERY.md`. Restoring onto a new server: "Restore onto a new server" below (practised with a real backup on 2027-01-02, K-196).

**Every night on the server** (`crontab -e`, 03:00 Singapore time when the server runs on UTC):

```
0 19 * * * cd /home/ubuntu/shweeain-platform/infrastructure/server && bash backup.sh /home/ubuntu/backups /home/ubuntu/backup-public-key.asc >> /home/ubuntu/backup.log 2>&1
```

**Second copy on the owner's own computer.** It connects to the server; nothing is opened on its side. It needs `bash`, `ssh`, `tar`, a copy of this repository and a disk with room for 14 sets. It never gets the private backup key.

On **Windows**, one script does all of this, the nightly job on the server included, and adds a daily task. A note on the desktop says when a copy failed or the newest backup is too old:

```powershell
pwsh ./scripts/backup/windows-second-copy.ps1 -Server ubuntu@DOMAIN -AdminKey "$HOME\.ssh\toheain-server" -To D:\toheain-backups
```

By hand, or on another system:

1. There: `ssh-keygen -t ed25519 -N "" -f ~/.ssh/shweeain-backup` (a key for this purpose only).
2. On the server, add one line to `~/.ssh/authorized_keys`. This key can then only list and read finished backups:

   ```
   restrict,command="bash /home/ubuntu/shweeain-platform/scripts/backup/send-backups.sh /home/ubuntu/backups" ssh-ed25519 AAAA... backup
   ```
3. There, connect once by hand and compare the server's fingerprint: `ssh -i ~/.ssh/shweeain-backup ubuntu@DOMAIN list`.
4. There, every night after the backup:

   ```
   0 21 * * * bash ~/shweeain-platform/scripts/backup/fetch-backups.sh --from ubuntu@DOMAIN --key ~/.ssh/shweeain-backup --to ~/shweeain-backups >> ~/shweeain-backup.log 2>&1
   ```

It ends with an error when the newest copy is older than 26 hours or damaged. On Windows a note on the desktop tells you; elsewhere look at the log every few days.

## Restore onto a new server

`restore.sh` puts the newest backup onto an empty server and starts everything. Two ways:

- **practice**: shows that the backup, your copies of the secrets and the steps work, and how long it takes. The live server is not touched and the DNS records stay as they are. The copy answers only on `127.0.0.1` of the practice server, and only its web server has a way to the internet: no e-mails, no phone notifications (so "Sign in with Google", password e-mails and postal codes nobody has used before do not work there).
- **real**: the old server is lost and this one takes over, with the real addresses.

The practice server holds a full copy of real people's data and costs money by the hour: **delete it the same day.**

You need: the private copy of `.env` and `keyring.pfx`, the newest folder in `D:\toheain-backups`, `backup-private-key.asc` and its passphrase. **Look at the clock when you start and write the time down.**

**1. New server** (as in "DigitalOcean" above: Singapore, Ubuntu LTS, 4 GB, 2 CPUs, same SSH key), named `toheain-practice`. Below, `NEW_IP` is its address. Check it before every command: it must not be the address of the live server. In PowerShell, in the folder of this repository:

```powershell
scp -i "$HOME\.ssh\toheain-server" infrastructure/server/prepare-server.sh root@NEW_IP:
ssh -i "$HOME\.ssh\toheain-server" root@NEW_IP "bash prepare-server.sh setup"
```

**2. The program**, signed in as `ubuntu` on the new server. Take the branch or commit that the live server runs (`git log -1` there; `commit=` in the set's `backup.txt`):

```bash
git clone --branch BRANCH https://github.com/nexaconnect12-lab/shweeain-platform.git
cd shweeain-platform/infrastructure/server
mkdir -p secrets
sudo bash prepare-server.sh lock
```

**3. Your private copies**, in PowerShell. `PRIVATE` is the folder where you keep them:

```powershell
scp -i "$HOME\.ssh\toheain-server" "PRIVATE\.env" ubuntu@NEW_IP:shweeain-platform/infrastructure/server/.env
scp -i "$HOME\.ssh\toheain-server" "PRIVATE\keyring.pfx" ubuntu@NEW_IP:shweeain-platform/infrastructure/server/secrets/
scp -i "$HOME\.ssh\toheain-server" "PRIVATE\backup-private-key.asc" ubuntu@NEW_IP:
scp -i "$HOME\.ssh\toheain-server" -r "D:\toheain-backups\shweeain-TIME" ubuntu@NEW_IP:
```

**4. Prepare**, on the new server. Builds the programs, one at a time:

```bash
bash restore.sh prepare practice
```

For **real**: write `prepare real`, and first change the four DNS records to `NEW_IP`. The certificates come only after that.

**5. Restore.** gpg asks for the passphrase of the backup key:

```bash
gpg --import ~/backup-private-key.asc && shred -u ~/backup-private-key.asc
bash restore.sh run ~/shweeain-TIME
```

It checks the files, compares the row counts of every table, counts the photos, tries to decrypt every unit number, starts all services and asks the four addresses. The end shows the time of each step and `RESTORED`.

Then rebuild the search list once: a backup older than the program lacks newer search details, and the check may say that some ads are "behind". No ads are deleted:

```bash
docker compose run --rm migrate rebuild-search-index --confirm shweeain@postgres
```

**6. Look at it yourself.** For practice, one PowerShell window makes the way in and stays open:

```powershell
ssh -i "$HOME\.ssh\toheain-server" -N -L 58443:127.0.0.1:58443 ubuntu@NEW_IP
```

A second one opens an Edge window of its own, in which `toheain.com` is the practice server. Only in this window; the certificate warning is switched off there too, so use it for nothing else and close it afterwards:

```powershell
Start-Process msedge -ArgumentList '--user-data-dir="C:\Temp\toheain-practice"', '--ignore-certificate-errors', '--host-resolver-rules="MAP toheain.com 127.0.0.1:58443, MAP *.toheain.com 127.0.0.1:58443"', 'https://toheain.com/en', 'https://staff.toheain.com'
```

Search a room, open it, look at its photos. Sign in to the staff portal with your password and one-time code, look at an ad. To be sure that it is the practice server: close the first window and reload, the page must fail. Write down the time.

**7. Afterwards.** Practice: delete the droplet ("Destroy", with everything belonging to it), delete `C:\Temp\toheain-practice`, and run `ssh-keygen -R NEW_IP`. Real: `gpg --delete-secret-and-public-key "ShweEain backup"`, then the steps in `docs/operations/DISASTER_RECOVERY.md`, section 5, that need people; backups and alerts (below) must be set up again on the new server.

When `run` stops halfway: read the last lines, repair the cause. Before a second try, `docker compose down -v` empties the **new** server. Never type that on the live one.

## Alerts

```bash
bash check-server.sh --install   # sends a test e-mail, then checks every 5 minutes (cron)
bash check-server.sh --show      # one check now, on the screen
```

It writes to `ALERT_EMAIL`, or to `SUPPORT_EMAIL` when that is not set, through the SMTP account of `.env`: when a problem is there in two checks in a row, once a day while it lasts, and when it is solved. A short e-mail every Monday (from 09:00 in Singapore) shows that the check still works.

| Checked | E-mail when |
|---|---|
| Services | one is stopped, not well, or crashed and was started again |
| The four https addresses | no answer or an error |
| Certificates | less than 14 days left (Caddy renews them earlier) |
| Disk, memory | disk 85% full; less than 400 MB of memory and swap free |
| Backup | the newest set is older than 26 hours |
| Address lookups | 80% of the day's limit is used (`ADDRESS_LOOKUPS_PER_DAY` in `.env`, 500 without it; counted from midnight in Singapore) |
| Messages between services | one failed for good, or a change waits longer than 30 minutes for the search |

**The whole server down** cannot be reported by the server itself. DigitalOcean's Uptime check does that from outside (the first check is free): Uptime, Create check, `https://api.DOMAIN/health/ready`, alert "down" by e-mail.

Limits: alerts use the same e-mail provider as the sign-in e-mails; when it is down, they wait and `~/alerts.log` holds them. Test of the script: `bash check-server-test.sh`.

## Waiting work in the staff portal

The server writes to the same address when room ads, room requests, reports, appeals or website messages wait (K-219). It looks every 10 minutes. A report is told at the next look, also at night; everything else at most once an hour and not from 22:00 to 08:00 in Singapore; one reminder when something still waits after 24 hours. The e-mail has numbers and the portal's address only. Other times: `STAFF_NOTICE_MINUTES`, `STAFF_NOTICE_QUIET_FROM` and `STAFF_NOTICE_QUIET_UNTIL` in `.env`, then `docker compose up -d --no-deps core`.

## Copies of the website

One website program uses one processor, so two copies run (`WEB_COPIES`). Commands name the service `web` as before and
reach both. Caddy keeps a visitor on one copy, because each copy counts its own visitors, and uses the other one when a
copy does not answer. After a change of `Caddyfile`: `docker compose restart caddy` (a few seconds without site and app).

## Load test

How many visitors at once the server takes (K-184). `load-test.sh` starts a second, closed copy of the database, search,
gateway and website with 100,000 invented ads, sends it more and more visitors and removes everything at the end. It
never reads `.env` and does not touch the site's data. Start it at a quiet time: the site can be slower meanwhile, and
`check-server.sh` may send an e-mail about little free memory. It needs 1.5 GB of free memory and 6 GB of disk, and
downloads the test program k6 (about 110 MB) once.

```bash
LOADTEST_LISTINGS=5000 bash load-test.sh   # as at launch: about 10 minutes; Ctrl+C stops it and cleans up
bash load-test.sh            # 100,000 ads: about 25 minutes, 16 of them for writing the ads
bash load-test.sh --clean    # after an interrupted test; also removes its images
```

It stops by itself when the site needs 5 seconds twice in a row, or when the test copy is too slow in two steps in
a row (95 of 100 searches over 300 ms, pages over 1 second, or 1% failed). The table is saved in the home folder. Not part of it: opening ads,
photos, chat, posting, sign-in. The test program runs on the same server, so the real limit is a little higher.

## Look and stop

```bash
docker compose logs --since 1h core search gateway
docker compose stop
```

`docker compose down -v` deletes all data. Never use `-v` on the server.

## Trial on a development computer

No domain, no real certificates, no real e-mail. Needs a folder of its own with a copy of `new-env.sh` and `.env.example`; run `new-env.sh` there and set `DOMAIN=shweeain.test`.

```bash
export TRIAL_DIR=/path/to/that/folder
trial() { docker compose --env-file "$TRIAL_DIR/.env" -f docker-compose.yml -f docker-compose.trial.yml "$@"; }
trial up -d --no-deps caddy
trial exec -T caddy cat /data/caddy/pki/authorities/local/root.crt > "$TRIAL_DIR/root.crt"
trial up -d              # https on 127.0.0.1:58443, e-mails on http://127.0.0.1:58026
trial down -v            # removes the trial and its data
```
