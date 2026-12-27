#!/bin/bash
# Run once on the server, in this folder. Writes .env with random secrets and the certificate that encrypts the unit-number
# key ring. Prints no secret, never overwrites a file, and leaves nothing behind when a step fails.
set -euo pipefail
cd "$(dirname "$0")"
umask 077
for file in .env secrets/keyring.pfx; do
    [ ! -e "$file" ] || { echo "$file already exists. Nothing was changed." >&2; exit 1; }
done
work="$(mktemp -d)"
trap 'rm -rf "${work:?}"' EXIT

while IFS= read -r line || [ -n "$line" ]; do
    case "$line" in
        *_KEY=GENERATE) echo "${line%GENERATE}$(openssl rand -base64 32)" ;;
        *=GENERATE) echo "${line%GENERATE}$(openssl rand -hex 24)" ;;
        *) echo "$line" ;;
    esac
done < .env.example > "$work/env"

(
    cd "$work"
    KEYRING_PASSWORD="$(sed -n 's/^KEYRING_CERTIFICATE_PASSWORD=//p' env)"
    export KEYRING_PASSWORD
    # MSYS_NO_PATHCONV: only for Git Bash, which would rewrite the subject as a path.
    MSYS_NO_PATHCONV=1 openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=ShweEain key ring" \
        -keyout key.pem -out cert.pem 2> log || { cat log >&2; exit 1; }
    openssl pkcs12 -export -inkey key.pem -in cert.pem -out keyring.pfx -passout env:KEYRING_PASSWORD
)
mkdir -p secrets
chmod 755 secrets
mv "$work/keyring.pfx" secrets/keyring.pfx
chmod 644 secrets/keyring.pfx   # read by the service's own user in the container; the password protects it
mv "$work/env" .env
echo "Ready. Now replace every CHANGE_ME in .env, and keep a private copy of .env and secrets/keyring.pfx."
