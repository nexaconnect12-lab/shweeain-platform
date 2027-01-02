#!/usr/bin/env bash
# Makes the App Store screenshots in English and Myanmar on new, empty iPhone simulators: the app's real screens with
# invented ads, messages and drawn rooms. Touches no server of ours; only the map and its logo come from OneMap, so it
# needs the internet. Needs Xcode and Flutter.
#   bash scripts/ios/store-screenshots.sh [medium|large]      (default: both, one after the other)
set -euo pipefail
cd "$(dirname "$0")/../.."
root="$PWD"
work="$root/apps/mobile/build/store-ios"
swift scripts/ios/store-pictures.swift rooms scripts/store/room-pictures.mjs "$work/rooms"
xcrun swiftc -O scripts/ios/store-pictures.swift -o "$work/store-pictures"

shoot() { # name, simulator type, width, height
  local raw="$work/raw/$1" out="$work/$1" device test shot=0
  mkdir -p "$raw" "$out/en" "$out/my"
  rm -f "$raw"/*.ready "$raw"/*.png "$out"/??/*.png   # pictures of an earlier run
  device="$(xcrun simctl create "TohEain store $1" "com.apple.CoreSimulator.SimDeviceType.$2")"
  # shellcheck disable=SC2064
  trap "xcrun simctl shutdown $device 2> /dev/null || true; xcrun simctl delete $device" EXIT
  xcrun simctl bootstatus "$device" -b > /dev/null
  xcrun simctl status_bar "$device" override --time 9:41 --batteryState charged --batteryLevel 100 \
    --dataNetwork wifi --wifiMode active --wifiBars 3 --cellularMode active --cellularBars 4
  (
    cd apps/mobile
    flutter test --no-pub integration_test/store_screenshots.dart -d "$device" --dart-define=STORE_ON_PHONE=true \
      --dart-define="STORE_ROOT=$root" --dart-define="STORE_ROOMS=$work/rooms" --dart-define="STORE_OUT=$raw"
  ) > "$raw/test.log" 2>&1 &
  test=$!
  while kill -0 "$test" 2> /dev/null; do
    for ready in "$raw"/*.ready; do
      [ -e "$ready" ] || continue
      local name language picture
      name="$(basename "$ready" .ready)"; language="${name##*-}"; picture="$raw/$name.png"
      sleep 1.5   # marks of taps and the end of movements
      local try result
      for try in 1 2 3 4 5 6 7 8 9 10; do
        xcrun simctl io "$device" screenshot --type=png --mask=ignored "$picture" > /dev/null 2>&1
        result=0
        "$work/store-pictures" finish "$picture" "$out/$language/${name%-*}.png" "$3" "$4" || result=$?
        [ "$result" = 3 ] || break   # 3: the camera area is in the picture
        echo "$name: once more"
        sleep 1
      done
      [ "$result" = 0 ] || { kill "$test"; echo "$name: no good picture"; exit 1; }
      shot=$((shot + 1))
      rm "$ready"
    done
    sleep 0.2
  done
  wait "$test" || { tail -40 "$raw/test.log"; exit 1; }
  [ "$shot" = 16 ] || { echo "16 pictures expected, $shot taken"; exit 1; }
  xcrun simctl shutdown "$device"; xcrun simctl delete "$device"; trap - EXIT
  echo "16 pictures of $3 x $4 in $out"
}

case "${1:-both}" in
  medium) shoot medium iPhone-18-Pro 1206 2622 ;;
  large) shoot large iPhone-18-Pro-Max 1320 2868 ;;
  both) shoot medium iPhone-18-Pro 1206 2622; shoot large iPhone-18-Pro-Max 1320 2868 ;;
  *) echo "medium or large"; exit 1 ;;
esac
