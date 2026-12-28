#!/usr/bin/env bash
# Makes the store screenshots in English and Myanmar (docs/store/google-play/screenshots): the app's real screens with
# invented ads and drawn rooms. Needs Flutter and `npm ci` in apps/web (for sharp); touches no server.
#   bash scripts/store/screenshots.sh
set -euo pipefail
cd "$(dirname "$0")/../.."
root="$(pwd -W 2> /dev/null || pwd)"   # Git Bash: a path that Flutter understands
work="$root/apps/mobile/build/store"
out="$root/docs/store/google-play/screenshots"
mkdir -p "$work/raw" "$out/en" "$out/my"
rm -f apps/mobile/build/store/raw/*-en.png apps/mobile/build/store/raw/*-my.png   # pictures of an earlier run
node scripts/store/room-pictures.mjs "$work/rooms"
(
  cd apps/mobile
  flutter test --no-pub test/store --dart-define="STORE_ROOMS=$work/rooms" --dart-define="STORE_OUT=$work/raw"
)
node scripts/store/finish.mjs "$work/raw" "$out"
