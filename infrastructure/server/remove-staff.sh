#!/bin/bash
# Takes a person out of the staff: bash remove-staff.sh <e-mail>
# Removes every staff role, ends the person's sessions and takes them out of the protected group, so that they are an
# ordinary member again (and can be suspended or deleted like one). Can be repeated.
set -euo pipefail
cd "$(dirname "$0")"
email="${1:-}"
[[ "$email" =~ ^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+$ ]] || { echo "Usage: bash remove-staff.sh <e-mail>" >&2; exit 2; }

docker compose exec -T keycloak bash -s "${email,,}" <<'INSIDE'
set -euo pipefail
config="$(mktemp)"
trap 'rm -f "$config"' EXIT
kc() { /opt/keycloak/bin/kcadm.sh "$@" --config "$config"; }
KC_CLI_PASSWORD="$KC_BOOTSTRAP_ADMIN_PASSWORD" kc config credentials --server http://localhost:8080 --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" 2> /dev/null
id="$(kc get users -r shweeain -q "username=$1" -q exact=true --fields id --format csv --noquotes)"
[ -n "$id" ] || { echo "Nobody has the address $1." >&2; exit 1; }
held="$(kc get "users/$id/role-mappings/realm" -r shweeain --fields name --format csv --noquotes)"
for role in moderator support admin super_admin; do
    if grep -qxF "$role" <<< "$held"; then
        kc remove-roles -r shweeain --uid "$id" --rolename "$role"
        echo "Removed: $role"
    fi
done
kc create "users/$id/logout" -r shweeain -b '{}' 2> /dev/null
group="$(kc get "users/$id/groups" -r shweeain --fields id,name --format csv --noquotes | sed -n 's/,staff-accounts$//p')"
if [ -n "$group" ]; then
    kc delete "users/$id/groups/$group" -r shweeain
fi
echo "Done: $1 is an ordinary member and signed out everywhere."
INSIDE
