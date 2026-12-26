#!/usr/bin/env bash
# The only thing the backup computer's SSH key may do on the server: list finished backup sets and read one.
# In ~/.ssh/authorized_keys on the server, on one line:
#   restrict,command="bash /home/ubuntu/shweeain-platform/scripts/backup/send-backups.sh /home/ubuntu/backups" ssh-ed25519 AAAA...
set -euo pipefail
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

[ $# -eq 1 ] && [ -d "$1" ] || fail "The backup folder does not exist."
cd "$1"
request=${SSH_ORIGINAL_COMMAND:-}
if [ "$request" = list ]; then
  for set in $set_name_pattern; do [ ! -d "$set" ] || echo "$set"; done
elif [[ $request =~ ^get\ (shweeain-[0-9]{8}T[0-9]{6}Z)$ ]] && [ -d "${BASH_REMATCH[1]}" ]; then
  tar -C "${BASH_REMATCH[1]}" -cf - .
else
  fail "Not allowed."
fi
