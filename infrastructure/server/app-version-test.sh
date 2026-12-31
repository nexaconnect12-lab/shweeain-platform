#!/bin/bash
# Tests app-version.sh with a stand-in for docker and an invented settings file. Needs no server.
set -uo pipefail
script="$(cd "$(dirname "$0")" && pwd)/app-version.sh"
work="$(mktemp -d)"
trap 'rm -rf -- "${work:?}"' EXIT
mkdir "$work/bin"
export CALLS="$work/calls" ENV_FILE="$work/settings"
printf '#!/bin/bash\necho "$*" >> "$CALLS"\n' > "$work/bin/docker"
chmod +x "$work/bin/docker"
export PATH="$work/bin:$PATH"
failed=0

# check NAME EXIT-CODE EXPECTED-SETTINGS EXPECTED-RESTARTS ARGUMENTS...
check() {
    local name="$1" code="$2" settings="$3" restarts="$4"; shift 4
    : > "$CALLS"
    bash "$script" "$@" > "$work/out" 2>&1; local got=$?
    if [ "$got" != "$code" ] || [ "$(cat "$ENV_FILE")" != "$settings" ] || [ "$(wc -l < "$CALLS" | tr -d ' ')" != "$restarts" ]; then
        echo "FAILED: $name (exit $got)"; cat "$work/out" "$ENV_FILE" "$CALLS"; failed=1
    fi
}

printf 'A=1\nB=last line without an end' > "$ENV_FILE"
start="$(cat "$ENV_FILE")"
check "show changes nothing" 0 "$start" 0 show
check "no command" 2 "$start" 0
check "unknown command" 2 "$start" 0 sometimes
check "not a number" 2 "$start" 0 newest 1x
check "no number" 2 "$start" 0 newest
check "zero" 2 "$start" 0 oldest 0
check "oldest before newest is known" 1 "$start" 0 oldest 20
check "newest" 0 "$start"$'\nANDROID_NEWEST_BUILD=21\nANDROID_OLDEST_BUILD=0' 1 newest 21
check "oldest above newest" 1 "$start"$'\nANDROID_NEWEST_BUILD=21\nANDROID_OLDEST_BUILD=0' 0 oldest 22
check "oldest" 0 "$start"$'\nANDROID_NEWEST_BUILD=21\nANDROID_OLDEST_BUILD=20' 1 oldest 20
check "newest below oldest" 1 "$start"$'\nANDROID_NEWEST_BUILD=21\nANDROID_OLDEST_BUILD=20' 0 newest 19
check "off" 0 "$start"$'\nANDROID_NEWEST_BUILD=0\nANDROID_OLDEST_BUILD=0' 1 off
off="$(cat "$ENV_FILE")"
check "iPhone newest" 0 "$off"$'\nIPHONE_NEWEST_BUILD=5\nIPHONE_OLDEST_BUILD=0' 1 iphone newest 5
check "iPhone oldest above its newest" 1 "$off"$'\nIPHONE_NEWEST_BUILD=5\nIPHONE_OLDEST_BUILD=0' 0 iphone oldest 6
check "iPhone alone" 2 "$off"$'\nIPHONE_NEWEST_BUILD=5\nIPHONE_OLDEST_BUILD=0' 0 iphone
check "show names both" 0 "$off"$'\nIPHONE_NEWEST_BUILD=5\nIPHONE_OLDEST_BUILD=0' 0 show
if [ "$(cat "$work/out")" != $'Android: off, no app shows a message about versions.\niPhone: newest version 5. Older apps show a notice.\niPhone: no old version is stopped.' ]; then
    echo "FAILED: what show says"; cat "$work/out"; failed=1
fi
check "Android does not touch the iPhone" 0 "${off/NEWEST_BUILD=0/NEWEST_BUILD=22}"$'\nIPHONE_NEWEST_BUILD=5\nIPHONE_OLDEST_BUILD=0' 1 newest 22
[ "$failed" = 0 ] && echo "app-version.sh: all checks passed."
exit "$failed"
