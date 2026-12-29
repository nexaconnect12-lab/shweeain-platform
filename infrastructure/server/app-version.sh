#!/bin/bash
# Which Android app versions are current, by build number (the number in brackets under "App version"):
#   bash app-version.sh show
#   bash app-version.sh newest 20   version 20 is in Google Play: older apps show a notice with "Update" and "Not now"
#   bash app-version.sh oldest 20   apps older than 20 stop working until they are updated
#   bash app-version.sh off         no notice, no old version is stopped
# Set "newest" only when everybody can install that version. Writes to .env and restarts the core service (some seconds).
set -euo pipefail
cd "$(dirname "$0")"
file="${ENV_FILE:-.env}"
usage() { echo "Usage: bash app-version.sh show | newest NUMBER | oldest NUMBER | off" >&2; exit 2; }

value() { sed -n "s/^$1=\([0-9][0-9]*\)[[:space:]]*$/\1/p" "$file" | tail -1; }
newest="$(value ANDROID_NEWEST_BUILD)"; newest="${newest:-0}"
oldest="$(value ANDROID_OLDEST_BUILD)"; oldest="${oldest:-0}"

case "${1:-}" in
    show) [ $# -eq 1 ] || usage ;;
    off) [ $# -eq 1 ] || usage; newest=0; oldest=0 ;;
    newest | oldest)
        [ $# -eq 2 ] && [[ "$2" =~ ^[1-9][0-9]{0,8}$ ]] || usage
        if [ "$1" = newest ]; then newest="$2"; else oldest="$2"; fi
        if [ "$oldest" -gt "$newest" ]; then
            echo "The oldest version ($oldest) cannot be newer than the newest one ($newest): nobody could use the app. Nothing was changed." >&2
            exit 1
        fi ;;
    *) usage ;;
esac

if [ "$1" != show ]; then
    set_value() {
        if grep -q "^$1=" "$file"; then
            sed -i "s/^$1=.*/$1=$2/" "$file"
        else
            # A last line without its end would swallow the new one.
            [ -z "$(tail -c 1 "$file")" ] || echo >> "$file"
            echo "$1=$2" >> "$file"
        fi
    }
    set_value ANDROID_NEWEST_BUILD "$newest"
    set_value ANDROID_OLDEST_BUILD "$oldest"
    docker compose up -d --no-deps --wait core
fi

if [ "$newest" = 0 ]; then echo "Off: no app shows a message about versions."; exit 0; fi
echo "Newest version: $newest. Older apps show a notice."
if [ "$oldest" = 0 ]; then echo "No old version is stopped."; else echo "Apps older than $oldest must update before they can be used."; fi
