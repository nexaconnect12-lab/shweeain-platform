#!/bin/bash
# Adds a person to the staff portal: bash add-staff.sh <e-mail> <moderator|support|admin|super_admin>
# Run it twice. First time: the person gets an e-mail to choose a password and set up one-time codes. Second time, once
# they say it is done: they get the role. A role never exists without a second factor (K-138). No password is shown here.
set -euo pipefail
cd "$(dirname "$0")"
email="${1:-}"
role="${2:-}"
[[ "$email" =~ ^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+$ ]] || { echo "Usage: bash add-staff.sh <e-mail> <moderator|support|admin|super_admin>" >&2; exit 2; }
case "$role" in moderator | support | admin | super_admin) ;; *) echo "Unknown role '$role'." >&2; exit 2 ;; esac

docker compose exec -T keycloak bash -s "${email,,}" "$role" <<'INSIDE'
set -euo pipefail
config="$(mktemp)"
trap 'rm -f "$config"' EXIT
kc() { /opt/keycloak/bin/kcadm.sh "$@" --config "$config"; }
KC_CLI_PASSWORD="$KC_BOOTSTRAP_ADMIN_PASSWORD" kc config credentials --server http://localhost:8080 --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" 2> /dev/null
found="$(kc get users -r shweeain -q "username=$1" -q exact=true --fields id,totp,emailVerified,enabled --format csv --noquotes)"
if [ -z "$found" ]; then
    id="$(kc create users -r shweeain -s "username=$1" -s "email=$1" -s enabled=true -i)"
    echo '["VERIFY_EMAIL","UPDATE_PASSWORD","CONFIGURE_TOTP"]' | kc update "users/$id/execute-actions-email" -r shweeain -f - -n
    echo "Step 1 done: $1 got an e-mail. When they have finished, run the same command again to give them the role."
    exit 0
fi
IFS=, read -r id totp verified enabled <<< "$found"
if [ "$totp,$verified,$enabled" != true,true,true ]; then
    echo "Not yet: $1 has one-time codes: $totp, confirmed e-mail: $verified, enabled: $enabled. No role was given." >&2
    exit 1
fi
# In the protected group first: from then on the account service cannot change this account (limit-account-admin.sh).
group="$(kc get groups -r shweeain -q search=staff-accounts -q exact=true --fields id --format csv --noquotes)"
if [ -z "$group" ]; then
    echo "First run: docker compose exec -T keycloak bash /opt/keycloak/data/import/limit-account-admin.sh" >&2
    exit 1
fi
kc update "users/$id/groups/$group" -r shweeain -n -b '{}'
kc add-roles -r shweeain --uid "$id" --rolename "$2"
echo "Step 2 done: $1 can sign in to the staff portal as $2."
INSIDE
