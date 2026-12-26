#!/usr/bin/env bash
# Runs on another computer than the server: copies the encrypted backup sets that are not here yet and checks them.
#   scripts/backup/fetch-backups.sh --from USER@SERVER --key SSH_KEY_FILE --to DIR [--keep-days 14]
# The connection goes out from here, so nothing on this side is open to the internet. The server answers with
# send-backups.sh. The files stay encrypted; the private backup key is not needed here.
# Old copies are deleted only when a fresh, undamaged one is here: if the server is lost, the last copies stay.
set -euo pipefail
umask 077
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

from='' key='' to='' keep_days=14
while [ $# -gt 0 ]; do
  case $1 in
    --from) from=${2:?}; shift 2 ;;
    --key) key=${2:?}; shift 2 ;;
    --to) to=${2:?}; shift 2 ;;
    --keep-days) keep_days=${2:?}; shift 2 ;;
    *) fail "Unknown option $1" ;;
  esac
done
need ssh tar sha256sum
[ -n "$from" ] && [[ $from != -* ]] || fail "--from must be USER@SERVER."
[ -f "$key" ] || fail "--key must be the private SSH key file."
[ -n "$to" ] || fail "--to is required."
# Same limit as backup.sh (ADR-0021).
grace_days=${SHWEEAIN_DELETION_GRACE_DAYS:-14}
[[ $keep_days =~ ^[0-9]+$ ]] && [ "$keep_days" -ge 1 ] && [ "$keep_days" -le "$grace_days" ] || fail "--keep-days must be 1 to $grace_days."

ask() { ssh -i "$key" -o BatchMode=yes -o IdentitiesOnly=yes -o ConnectTimeout=20 -o ServerAliveInterval=30 "$from" "$1" < /dev/null; }

mkdir -p "$to"
partial=''
trap '[ -z "$partial" ] || rm -rf -- "${partial:?}"' EXIT
sets=$(ask list) || fail "The server did not answer."
oldest="shweeain-$(date -u -d "$keep_days days ago" +%Y%m%dT%H%M%SZ)"
damaged=0
while IFS= read -r name; do
  # The names come from the server: use nothing that does not look like a set.
  [[ $name =~ ^shweeain-[0-9]{8}T[0-9]{6}Z$ ]] || continue
  [ ! -d "$to/$name" ] && [[ ! $name < $oldest ]] || continue
  partial=$(mktemp -d "$to/.partial-XXXXXX")
  if ask "get $name" | tar -C "$partial" --no-same-owner -xf - \
    && [ -z "$(find "$partial" -mindepth 1 ! -type f)" ] \
    && (cd "$partial" && sha256sum --quiet --strict --check SHA256SUMS); then
    mv "$partial" "$to/$name"
    say "Copied $name ($(du -sh "$to/$name" | cut -f1))"
  else
    rm -rf -- "${partial:?}"
    say "$name arrived damaged; it is tried again next time."
    damaged=1
  fi
  partial=''
done <<< "$sets"

"$backup_dir/check-backups.sh" --in "$to"
for old in "$to"/$set_name_pattern; do
  if [ -d "$old" ] && [[ $(basename "$old") < $oldest ]]; then
    rm -rf -- "${old:?}"
    say "Deleted $(basename "$old"), older than $keep_days days"
  fi
done
exit "$damaged"
