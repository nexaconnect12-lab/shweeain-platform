#!/usr/bin/env bash
# Makes the store screenshots in English and Myanmar (docs/store/google-play/screenshots): the app's real screens with
# invented ads and drawn rooms. Needs Flutter and `npm ci` in apps/web (for sharp); touches no server.
#   bash scripts/store/screenshots.sh
set -euo pipefail
cd "$(dirname "$0")/../.."
root="$(pwd -W 2> /dev/null || pwd)"   # Git Bash: a path that Flutter understands
work="$root/apps/mobile/build/store"
out="$root/docs/store/google-play/screenshots"
roboto="$(dirname "$(dirname "$(command -v flutter)")")/bin/cache/artifacts/material_fonts"
roboto="$(cygpath -m "$roboto" 2> /dev/null || echo "$roboto")"
mkdir -p "$work/raw" "$out/en" "$out/my"
node scripts/store/room-pictures.mjs "$work/rooms"
(
  cd apps/mobile
  flutter test --no-pub test/store --dart-define="STORE_ROOMS=$work/rooms" --dart-define="STORE_OUT=$work/raw" --dart-define="STORE_ROBOTO=$roboto"
)
node scripts/store/finish.mjs "$work/raw" "$out"
