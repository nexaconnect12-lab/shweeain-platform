#!/bin/bash
# "Sign in with Google" on the sign-in page: bash google-sign-in.sh <on|off>
# On: takes GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET from .env, through the keycloak container. After changing them there,
# run "docker compose up -d --no-deps keycloak" first. Can be repeated. The secret is never shown.
set -euo pipefail
cd "$(dirname "$0")"
case "${1:-}" in on | off) ;; *) echo "Usage: bash google-sign-in.sh <on|off>" >&2; exit 2 ;; esac

docker compose exec -T keycloak bash -s "$1" <<'INSIDE'
set -euo pipefail
id="${SHWEEAIN_GOOGLE_CLIENT_ID:-not-configured}"
secret="${SHWEEAIN_GOOGLE_CLIENT_SECRET:-not-configured}"
if [ "$1" = on ]; then
    # The strict check also keeps the values safe inside the JSON below.
    if ! [[ "$id" =~ ^[A-Za-z0-9-]+\.apps\.googleusercontent\.com$ ]]; then
        echo "GOOGLE_CLIENT_ID is missing or wrong in .env (it ends with .apps.googleusercontent.com). Nothing was changed." >&2
        echo "After correcting it: docker compose up -d --no-deps keycloak" >&2
        exit 1
    fi
    if [ "$secret" = not-configured ] || ! [[ "$secret" =~ ^[A-Za-z0-9_-]+$ ]]; then
        echo "GOOGLE_CLIENT_SECRET is missing or has other signs than letters, digits, - and _. Nothing was changed." >&2
        echo "After correcting it: docker compose up -d --no-deps keycloak" >&2
        exit 1
    fi
fi

config="$(mktemp)"
trap 'rm -f "$config"' EXIT
kc() { /opt/keycloak/bin/kcadm.sh "$@" --config "$config"; }
KC_CLI_PASSWORD="$KC_BOOTSTRAP_ADMIN_PASSWORD" kc config credentials --server http://localhost:8080 --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" 2> /dev/null

if [ "$1" = off ]; then
    kc update identity-provider/instances/google -r shweeain -s enabled=false
    echo "Google sign-in is off. People who used it can choose a password with \"Forgot password\"."
    exit 0
fi

# Realms from before 2026-12-28: the staff rules after Google had no last step that lets members pass, so everybody was refused.
flow="authentication/flows/after%20broker%20sign-in/executions"
step() { kc get "$flow" -r shweeain --fields providerId,id,requirement --format csv --noquotes | grep '^allow-access-authenticator,' || true; }
if [ -z "$(step)" ]; then
    kc create "$flow/execution" -r shweeain -s provider=allow-access-authenticator 2> /dev/null
fi
# Last in the row: the staff rules come first.
IFS=, read -r _ execution _ <<< "$(step)"
echo "{\"id\":\"$execution\",\"requirement\":\"REQUIRED\",\"priority\":100}" | kc update "$flow" -r shweeain -n -f -

kc update identity-provider/instances/google -r shweeain -m -f - <<JSON
{
  "enabled": true, "trustEmail": true, "storeToken": false,
  "firstBrokerLoginFlowAlias": "first broker login", "postBrokerLoginFlowAlias": "after broker sign-in",
  "config": { "clientId": "$id", "clientSecret": "$secret", "syncMode": "IMPORT", "defaultScope": "openid profile email", "prompt": "select_account" }
}
JSON
echo "Google sign-in is on. Google must know this address (\"Authorised redirect URI\"):"
echo "${KC_HOSTNAME:-http://localhost:8080}/realms/shweeain/broker/google/endpoint"
INSIDE
