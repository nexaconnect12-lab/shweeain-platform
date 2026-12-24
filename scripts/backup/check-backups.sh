#!/usr/bin/env bash
# Fails when the newest backup set is too old or damaged. For a monitoring job; needs no key.
#   scripts/backup/check-backups.sh --in DIR [--max-age-hours 26]
set -euo pipefail
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

in='' max_age=26
while [ $# -gt 0 ]; do
  case $1 in
    --in) in=${2:?}; shift 2 ;;
    --max-age-hours) max_age=${2:?}; shift 2 ;;
    *) fail "Unknown option $1" ;;
  esac
done
[ -d "$in" ] || fail "--in must be the backup folder."
[[ $max_age =~ ^[0-9]+$ ]] || fail "--max-age-hours must be a number."

newest=''
for set in "$in"/$set_name_pattern; do [ -d "$set" ] && newest=$set; done
[ -n "$newest" ] || fail "No backup in $in."
name=$(basename "$newest")
if [[ $name < "shweeain-$(date -u -d "$max_age hours ago" +%Y%m%dT%H%M%SZ)" ]]; then
  fail "The newest backup, $name, is older than $max_age hours."
fi
(cd "$newest" && sha256sum --quiet --strict --check SHA256SUMS) || fail "$name is damaged."
echo "OK: $name"
