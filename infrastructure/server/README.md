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

- A server in Singapore: Ubuntu LTS, 2 CPUs, **8 GB memory** (the running containers used about 1.8 GB in the trial; building them needs more), 40 GB disk.
- A domain with four DNS **A** records to the server: `DOMAIN`, `api`, `login`, `staff`. At Cloudflare set them to "DNS only": through its proxy the server would see Cloudflare instead of the visitors. **No AAAA (IPv6) records:** Docker would show all IPv6 visitors as one address, and one busy visitor could use up the limits of all others.
- An e-mail provider with SMTP and STARTTLS (host, user, password), and a sender address it accepts. Owner's choice: Resend, with `SMTP_HOST=smtp.resend.com`, `SMTP_PORT=587`, `SMTP_FROM=no-reply@toheain.com`, `SMTP_USER=resend` and an API key with sending access only as `SMTP_PASSWORD`. Free plan: 100 e-mails a day, so invite testers in groups.
- Firewall: only 22 (SSH, with a key, from your address if possible), 80 and 443.
- Docker Engine with the Compose plugin, from Docker's own package source; `git`, `openssl`, `gnupg`.

## OVHcloud (owner's choice 2026-12-26)

Order: **VPS-2** (4 CPUs, 8 GB, 75 GB), data centre **Singapore**, **Ubuntu LTS**, monthly payment, no paid extras. After 1 TB of traffic in a month it is slowed to 10 Mbps.

1. The delivery e-mail names the address and the user (`ubuntu`; root is off) and links to a temporary password, which must be changed at the first sign-in.
2. Add an SSH key, check in a second window that it works, then switch password sign-in off (`PasswordAuthentication no`).
3. Install updates and Docker, then go on below. Compose publishes only ports 80 and 443.
4. OVHcloud's weekly backup is on their side and not encrypted by us. It does not replace the nightly one below.

## Set up

```bash
git clone https://github.com/nexaconnect12-lab/shweeain-platform.git
cd shweeain-platform/infrastructure/server
bash new-env.sh          # random passwords and keys into .env; shows none
nano .env                # replace every CHANGE_ME
docker compose build
docker compose up -d
docker compose ps        # "healthy" or "Up"; "migrate" is not listed because it has finished
docker compose run --rm migrate import-reference /seed/reference/reference-v3.json
docker compose run --rm migrate import-location /seed/location/singapore-v1.json
```

Keep a private copy of `.env` and `secrets/keyring.pfx` outside the server. Without them a backup cannot be used fully.

**MRT stations and postal codes:** `singapore-v1.json` holds the real stations and towns. Never import `synthetic-location-v2.json` here: its stations are invented. Postal codes are looked up at OneMap when a member types one, with the account in `ONEMAP_EMAIL` and `ONEMAP_PASSWORD`; without it nobody can post an ad. A wrong password shows in `docker compose logs core` as "OneMap refused the sign-in".

The realm file is read only when Keycloak starts with an empty database. Later changes to SMTP values in `.env` do not reach it: use the administration tool `kcadm.sh` in the container, as `add-staff.sh` does.

## Staff

```bash
bash add-staff.sh person@example.com moderator   # sends an e-mail: password and one-time codes
bash add-staff.sh person@example.com moderator   # again, when they are done: gives the role
```

## Update

```bash
bash backup.sh ~/backups ~/backup-public-key.asc
git pull --ff-only
docker compose build && docker compose up -d     # "migrate" brings the database up to date first
```

## Backup

`bash backup.sh <folder> <public-key.asc>` makes one encrypted set (databases, photos, key ring). How to create the key and how to restore: `docs/operations/DISASTER_RECOVERY.md`. Restoring *on this server* has not been practised yet (K-196).

**Every night on the server** (`crontab -e`, 03:00 Singapore time when the server runs on UTC):

```
0 19 * * * cd /home/ubuntu/shweeain-platform/infrastructure/server && bash backup.sh /home/ubuntu/backups /home/ubuntu/backup-public-key.asc >> /home/ubuntu/backup.log 2>&1
```

**Second copy on the owner's own computer.** It connects to the server; nothing is opened on its side. It needs `bash`, `ssh`, `tar`, a copy of this repository and a disk with room for 14 sets. It never gets the private backup key.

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

It ends with an error when the newest copy is older than 26 hours or damaged. Look at the log every few days: nobody is told automatically yet (K-196).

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
