#!/usr/bin/env bash
# Makes one encrypted backup set (NFR-DR-01, ADR-0021, docs/operations/DISASTER_RECOVERY.md):
# both databases (shweeain and keycloak), the photos, and the key ring that decrypts unit numbers.
#
#   scripts/backup/backup.sh --to DIR --recipient PUBLIC_KEY.asc (--key-ring DIR | --no-key-ring)
#                            [--postgres-container NAME] [--keep-days 14]
#
# Everything is encrypted with the public key while it is read; this machine cannot decrypt it again. Not in a set, on
# purpose: secrets (.env, the key-ring certificate, BlockedIdentity:Key), RabbitMQ and Redis (see the runbook).
# Sets older than --keep-days are deleted after a successful run, never after a failed one.
set -euo pipefail
umask 077
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

to='' recipient='' key_ring='' without_key_ring='' container=shweeain-postgres-1 keep_days=14
while [ $# -gt 0 ]; do
  case $1 in
    --to) to=${2:?}; shift 2 ;;
    --recipient) recipient=${2:?}; shift 2 ;;
    --key-ring) key_ring=${2:?}; shift 2 ;;
    --no-key-ring) without_key_ring=1; shift ;;
    --postgres-container) container=${2:?}; shift 2 ;;
    --keep-days) keep_days=${2:?}; shift 2 ;;
    *) fail "Unknown option $1" ;;
  esac
done

need docker gpg sha256sum tar
[ -n "${SHWEEAIN_TOOLS_COMPOSE_SERVICE:-}" ] || need dotnet
[ -n "$to" ] || fail "--to is required."
[ -f "$recipient" ] || fail "--recipient must be the public key file."
if [ -n "$key_ring" ]; then
  compgen -G "$key_ring/*.xml" > /dev/null || fail "No key files in $key_ring (DataProtection:KeysPath of Core.Api)."
elif [ -z "$without_key_ring" ]; then
  # Without the ring every encrypted unit number in the backup is unreadable for ever: leaving it out must be a decision.
  fail "Give --key-ring DIR (DataProtection:KeysPath of Core.Api), or --no-key-ring for a local stack that has none."
fi

# A restored backup must still hold the request of every account deleted since, so that the deletion runs again.
grace_days=${SHWEEAIN_DELETION_GRACE_DAYS:-14}
[[ $keep_days =~ ^[0-9]+$ ]] && [ "$keep_days" -ge 1 ] || fail "--keep-days must be a number of days."
[ "$keep_days" -le "$grace_days" ] || fail "--keep-days may be at most $grace_days, the waiting time before an account is deleted (ADR-0021)."

mkdir -p "$to"
name="shweeain-$(date -u +%Y%m%dT%H%M%SZ)"
partial="$to/.partial-$name"
mkdir "$partial"
work=$(mktemp -d)
trap 'rm -rf -- "${partial:?}" "${work:?}"' EXIT

encrypt() {
  GNUPGHOME="$work" gpg --batch --quiet --no-autostart --trust-model always --compress-algo none --recipient-file "$recipient" --output "$1" --encrypt
}

# One database: the dump and the row counts come from the same snapshot, so the counts prove the restore.
dump() {
  local database=$1
  say "Database $database"
  dk exec -i "$container" bash -s -- "$database" "$(cat "$recipient")" "$(cat "$backup_dir/counts.sql")" > "$work/dump.tar" <<'SH'
set -euo pipefail
umask 077
export DUMP_DIR DUMP_DATABASE=$1
DUMP_DIR=$(mktemp -d /tmp/shweeain-backup.XXXXXX)
trap 'rm -rf -- "${DUMP_DIR:?}"' EXIT
mkdir "$DUMP_DIR/gnupg"
printf '%s\n' "$2" > "$DUMP_DIR/key.asc"
cat > "$DUMP_DIR/dump.sh" <<'DUMP'
set -euo pipefail
pg_dump --username "$POSTGRES_USER" --dbname "$DUMP_DATABASE" --format=custom --snapshot="$SNAPSHOT" \
  | GNUPGHOME="$DUMP_DIR/gnupg" gpg --batch --quiet --no-autostart --trust-model always --compress-algo none --recipient-file "$DUMP_DIR/key.asc" --output "$DUMP_DIR/$DUMP_DATABASE.dump.gpg" --encrypt
DUMP
{
  cat <<'SQL'
\set ON_ERROR_STOP on
BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;
SELECT pg_export_snapshot() AS snapshot \gset
\setenv SNAPSHOT :snapshot
\! bash "$DUMP_DIR/dump.sh"
\if :SHELL_ERROR
  DO $$ BEGIN RAISE EXCEPTION 'pg_dump failed'; END $$;
\endif
\o :counts_file
SQL
  printf '%s\n' "$3"
  printf '%s\n' '\o :time_file' "SELECT to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS\"Z\"');" '\o' 'COMMIT;'
} > "$DUMP_DIR/dump.sql"
psql -X -q -At --username "$POSTGRES_USER" --dbname "$DUMP_DATABASE" -v counts_file="$DUMP_DIR/$DUMP_DATABASE.counts" -v time_file="$DUMP_DIR/$DUMP_DATABASE.time" -f "$DUMP_DIR/dump.sql" >&2
tar -C "$DUMP_DIR" -cf - "$DUMP_DATABASE.dump.gpg" "$DUMP_DATABASE.counts" "$DUMP_DATABASE.time"
SH
  tar -C "$partial" -xf - < "$work/dump.tar"
  [ -s "$partial/$database.dump.gpg" ] && [ -s "$partial/$database.time" ] || fail "The dump of $database is empty."
}

# Order matters: ShweEain first, then the accounts and the photos, so whatever the first dump mentions exists in the later parts.
dump shweeain
dump keycloak
say "Photos"
tools photos-export | encrypt "$partial/photos.tar.gpg"
if [ -n "$key_ring" ]; then
  say "Key ring"
  tar -C "$key_ring" -cf - . | encrypt "$partial/key-ring.tar.gpg"
fi

{
  echo "format=1"
  echo "taken_at=$(cat "$partial/shweeain.time")"
  echo "commit=$(git -C "$repo_root" rev-parse HEAD 2> /dev/null || echo unknown)"
  echo "postgres=$(db_query "$container" postgres -c 'SHOW server_version')"
  echo "key_ring=$([ -n "$key_ring" ] && echo yes || echo no)"
} > "$partial/backup.txt"
(cd "$partial" && sha256sum -- * > "$work/SHA256SUMS" && mv "$work/SHA256SUMS" .)
mv "$partial" "$to/$name"
say "Backup complete: $to/$name ($(du -sh "$to/$name" | cut -f1))"

oldest="shweeain-$(date -u -d "$keep_days days ago" +%Y%m%dT%H%M%SZ)"
for old in "$to"/$set_name_pattern; do
  [ -d "$old" ] || continue
  if [[ $(basename "$old") < $oldest ]]; then
    rm -rf -- "${old:?}"
    say "Deleted $(basename "$old"), older than $keep_days days"
  fi
done
echo "$to/$name"
