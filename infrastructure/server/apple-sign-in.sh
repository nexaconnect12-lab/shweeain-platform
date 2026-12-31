#!/bin/bash
# "Sign in with Apple" on the sign-in page: bash apple-sign-in.sh <on|off>
# On: takes APPLE_SERVICES_ID, APPLE_TEAM_ID, APPLE_KEY_ID and APPLE_PRIVATE_KEY from .env, through the keycloak
# container. After changing them there, run "docker compose up -d --no-deps --wait keycloak" first. Can be repeated.
# The key is never shown.
set -euo pipefail
cd "$(dirname "$0")"
case "${1:-}" in on | off) ;; *) echo "Usage: bash apple-sign-in.sh <on|off>" >&2; exit 2 ;; esac

docker compose exec -T keycloak bash -s "$1" <<'INSIDE'
set -euo pipefail
id="${SHWEEAIN_APPLE_SERVICES_ID:-}"
team="${SHWEEAIN_APPLE_TEAM_ID:-}"
key="${SHWEEAIN_APPLE_KEY_ID:-}"
private="${SHWEEAIN_APPLE_PRIVATE_KEY:-}"
refuse() {
    echo "$1 Nothing was changed." >&2
    echo "After correcting it: docker compose up -d --no-deps --wait keycloak" >&2
    exit 1
}
if [ "$1" = on ]; then
    # The strict checks also keep the values safe inside the JSON below.
    [[ "$id" =~ ^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$ ]] || refuse "APPLE_SERVICES_ID is missing or wrong in .env (such as com.example.signin)."
    [[ "$team" =~ ^[A-Z0-9]{10}$ ]] || refuse "APPLE_TEAM_ID is missing or wrong in .env (10 capital letters and digits)."
    [[ "$key" =~ ^[A-Z0-9]{10}$ ]] || refuse "APPLE_KEY_ID is missing or wrong in .env (10 capital letters and digits)."
    [[ "$private" =~ ^MI[A-Za-z0-9+/]{100,400}=*$ ]] || refuse "APPLE_PRIVATE_KEY is missing or wrong in .env (the text of the .p8 file in one line, without its first and last line)."
fi

config="$(mktemp)"
trap 'rm -f "$config"' EXIT
kc() { /opt/keycloak/bin/kcadm.sh "$@" --config "$config"; }
KC_CLI_PASSWORD="$KC_BOOTSTRAP_ADMIN_PASSWORD" kc config credentials --server http://localhost:8080 --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" 2> /dev/null

there="$(kc get identity-provider/instances -r shweeain --fields alias --format csv --noquotes | grep -x apple || true)"
if [ "$1" = off ]; then
    if [ -n "$there" ]; then kc update identity-provider/instances/apple -r shweeain -s enabled=false; fi
    echo "Apple sign-in is off. People who used it can choose a password with \"Forgot password\"."
    exit 0
fi

# Without this last step of the staff rules everybody who is not staff would be refused (google-sign-in.sh adds it).
if ! kc get "authentication/flows/after%20broker%20sign-in/executions" -r shweeain --fields providerId --format csv --noquotes | grep -qx allow-access-authenticator; then
    echo "Run \"bash google-sign-in.sh on\" once first: it completes the rules for staff. Nothing was changed." >&2
    exit 1
fi

# Apple's token is kept (storeToken) for one purpose: ending the sign-in at Apple when the account is deleted
# (../keycloak-providers/end-apple-sign-in). Nobody gets the role to read it (addReadTokenRoleOnCreate).
# Apple sends the name only the first time somebody signs in, so nothing is taken over from later sign-ins (IMPORT).
if [ -n "$there" ]; then act=(update identity-provider/instances/apple); else act=(create identity-provider/instances); fi
kc "${act[@]}" -r shweeain -f - 2> /dev/null <<JSON
{
  "alias": "apple", "displayName": "Apple", "providerId": "apple",
  "enabled": true, "trustEmail": true, "storeToken": true, "addReadTokenRoleOnCreate": false,
  "firstBrokerLoginFlowAlias": "first broker login", "postBrokerLoginFlowAlias": "after broker sign-in",
  "config": {
    "clientId": "$id", "clientSecret": "$private", "teamId": "$team", "keyId": "$key", "displayName": "Apple",
    "syncMode": "IMPORT", "defaultScope": "name email", "tokenExchangeAccountLinkingEnabled": "false", "guiOrder": "2"
  }
}
JSON
echo "Apple sign-in is on. Apple must know this address (\"Return URLs\" of the Services ID):"
echo "${KC_HOSTNAME:-http://localhost:8080}/realms/shweeain/broker/apple/endpoint"
INSIDE
