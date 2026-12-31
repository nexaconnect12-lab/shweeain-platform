#!/bin/bash
# Builds ../end-apple-sign-in-1.0.0.jar: bash build.sh <folder with javac and jar, JDK 21 or newer>
# Takes Keycloak's own libraries from the image of the server, so Docker is needed. Run it after every change here;
# a test compares the source inside the add-on with this folder.
set -euo pipefail
cd "$(dirname "$0")"
jdk="${1:?Usage: bash build.sh FOLDER_WITH_JAVAC}"
image="$(sed -n 's/^ *image: \(quay.io\/keycloak\/keycloak:[^ ]*\).*/\1/p' ../../server/docker-compose.yml | head -1)"
case "$(uname -s)" in MINGW* | MSYS*) separator=";" ;; *) separator=":" ;; esac
work="$(mktemp -d ./build.XXXXXX)"
container="$(docker create "$image")"
trap 'docker rm "$container" > /dev/null; rm -r "$work"' EXIT
mkdir "$work/out"
MSYS_NO_PATHCONV=1 docker cp "$container:/opt/keycloak/lib/lib" "$work" > /dev/null
"$jdk/javac" --release 21 -Xlint:all,-processing,-classfile,-path -Werror -proc:none -cp "$work/lib/main/*$separator$work/lib/boot/*" -d "$work/out" com/toheain/keycloak/EndAppleSignIn.java
cp -r META-INF "$work/out/"
# The source goes along, so that everybody can see what runs.
cp com/toheain/keycloak/EndAppleSignIn.java "$work/out/com/toheain/keycloak/"
"$jdk/jar" --create --file ../end-apple-sign-in-1.0.0.jar --date 2026-12-31T00:00:00Z -C "$work/out" .
echo "Built for $image"
