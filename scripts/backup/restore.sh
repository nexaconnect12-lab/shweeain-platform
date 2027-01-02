#!/usr/bin/env bash
# Restores a backup set into a NEW, empty stack (docs/operations/DISASTER_RECOVERY.md has the steps before and after).
#
#   scripts/backup/restore.sh --from SET (--key-ring-to DIR | --no-key-ring) [--postgres-container NAME]
#
# It never overwrites data: both databases must have no tables. Start only the postgres container before (Keycloak would
# create its own tables). gpg needs the private backup key (GNUPGHOME selects another key folder).
set -euo pipefail
umask 077
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

from='' key_ring_to='' without_key_ring='' container=shweeain-postgres-1
while [ $# -gt 0 ]; do
  case $1 in
    --from) from=${2:?}; shift 2 ;;
    --key-ring-to) key_ring_to=${2:?}; shift 2 ;;
    --no-key-ring) without_key_ring=1; shift ;;
    --postgres-container) container=${2:?}; shift 2 ;;
    *) fail "Unknown option $1" ;;
  esac
done

need docker gpg sha256sum tar diff
[ -n "${SHWEEAIN_TOOLS_COMPOSE_SERVICE:-}" ] || need dotnet
[ -f "$from/backup.txt" ] || fail "--from must be a backup set (a folder with backup.txt)."
from=$(cd "$from" && pwd)
grep -qx 'format=1' "$from/backup.txt" || fail "Unknown backup format."
say "Checking the files of $(basename "$from")"
(cd "$from" && sha256sum --quiet --strict --check SHA256SUMS) || fail "The backup set is damaged. Use another one."
for file in shweeain.dump.gpg shweeain.counts keycloak.dump.gpg keycloak.counts photos.tar.gpg; do
  [ -f "$from/$file" ] || fail "$file is missing from the set."
done

if [ -f "$from/key-ring.tar.gpg" ]; then
  [ -n "$key_ring_to" ] || fail "The set holds the unit-number key ring: give --key-ring-to DIR."
  [ -z "$(ls -A "$key_ring_to" 2> /dev/null)" ] || fail "$key_ring_to is not empty."
elif [ -z "$without_key_ring" ]; then
  fail "The set holds no key ring, so encrypted unit numbers stay unreadable unless you have the ring. Continue with --no-key-ring."
fi

# Every check before the first change.
gpg --quiet --decrypt "$from/keycloak.dump.gpg" > /dev/null || fail "The set cannot be decrypted. Is the private backup key here?"
for database in shweeain keycloak; do
  tables=$(db_query "$container" "$database" -c "SELECT count(*) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema') AND tablename <> 'spatial_ref_sys'")
  [ "$tables" = 0 ] || fail "Database $database in $container already has $tables tables. Restore only into a new stack."
done

work=$(mktemp -d)
trap 'rm -rf -- "${work:?}"' EXIT
for database in shweeain keycloak; do
  say "Database $database"
  # Dropped and created again with the owner, grants and settings of the backup; it was checked to be empty above.
  db_query "$container" postgres -q -c "DROP DATABASE $database"
  gpg --quiet --decrypt "$from/$database.dump.gpg" \
    | dk exec -i "$container" bash -c 'exec pg_restore --username "$POSTGRES_USER" --dbname postgres --create --exit-on-error'
  db_query "$container" "$database" -q -c 'ANALYZE'
  db_query "$container" "$database" < "$backup_dir/counts.sql" > "$work/counts"
  diff "$from/$database.counts" "$work/counts" >&2 || fail "Row counts of $database differ from the backup (< backup, > restored)."
  say "  $(wc -l < "$work/counts") tables, all row counts match"
done

if [ -f "$from/key-ring.tar.gpg" ]; then
  say "Key ring"
  mkdir -p "$key_ring_to"
  gpg --quiet --decrypt "$from/key-ring.tar.gpg" | tar -C "$key_ring_to" -xf -
fi

say "Photos"
gpg --quiet --decrypt "$from/photos.tar.gpg" | tools photos-import >&2
photos=0
tools photos-verify >&2 || photos=$?
[ "$photos" = 0 ] || [ "$photos" = 5 ] || fail "The photos could not be checked."

taken_at=$(sed -n 's/^taken_at=//p' "$from/backup.txt")
say "Restored the state of $taken_at."
[ "$photos" = 0 ] || say "WARNING: some photos are missing (listed above)."
[ -z "${SHWEEAIN_TOOLS_COMPOSE_SERVICE:-}" ] || exit 0   # infrastructure/server/restore.sh does the next steps itself
cat >&2 <<NEXT
Next steps (docs/operations/DISASTER_RECOVERY.md, "After the restore"), before users come back:
  1. Core.Tools migrate, if the code is newer than the backup.
  2. Core.Tools outbox-replay --since <one hour before $taken_at>
  3. Start the services with Profile__DeletionWorkerEnabled=false for the first days.
  4. Core.Tools reconcile-search
NEXT
