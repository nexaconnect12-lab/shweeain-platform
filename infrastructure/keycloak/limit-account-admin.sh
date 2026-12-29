#!/bin/bash
# Runs inside the Keycloak container: bash /opt/keycloak/data/import/limit-account-admin.sh [undo]
# Reduces what Core.Api's service account (shweeain-account-admin) may do (T-38, T-90): see, change, sign out and delete
# members, but give no roles, change no groups, and nothing at all to people in the group "staff-accounts" except look at
# them. Can be repeated. "undo" gives back the realm-management role manage-users, as in the realm file.
set -euo pipefail
realm=shweeain
client=shweeain-account-admin
group="staff-accounts"
config="$(mktemp)"
own="$(mktemp)"
trap 'rm -f "$config" "$own"' EXIT
kc() { /opt/keycloak/bin/kcadm.sh "$@" --config "$config"; }
ids() { kc get "$1" -r "$realm" "${@:2}" --fields id --format csv --noquotes; }
KC_CLI_PASSWORD="$KC_BOOTSTRAP_ADMIN_PASSWORD" kc config credentials --server http://localhost:8080 --realm master --user "$KC_BOOTSTRAP_ADMIN_USERNAME" 2> /dev/null

client_id="$(ids clients -q "clientId=$client")"
management="$(ids clients -q clientId=realm-management)"
account="$(ids "clients/$client_id/service-account-user")"
manage_users="$(kc get "clients/$management/roles/manage-users" -r "$realm")"
places=("users/$account/role-mappings/clients/$management" "clients/$client_id/scope-mappings/clients/$management")

if [ "${1:-}" = undo ]; then
    for place in "${places[@]}"; do echo "[$manage_users]" | kc create "$place" -r "$realm" -f - 2> /dev/null; done
    echo "$client has manage-users again."
    exit 0
fi

# Role changes and the like are kept for 90 days in Keycloak's own list (console: Events, Admin events), without contents.
kc update "realms/$realm" -s adminPermissionsEnabled=true -s adminEventsEnabled=true -s adminEventsDetailsEnabled=false \
    -s 'attributes.adminEventsExpiration=7776000'
rules="clients/$(ids clients -q clientId=admin-permissions)/authz/resource-server"

# has PATH NAME: is something with exactly this name there?
has() { kc get "$1" -r "$realm" -q "name=$2" --fields name --format csv --noquotes | grep -qxF "$2"; }
put() { has "$1" "$2" || kc create "$3" -r "$realm" -f - 2> /dev/null; }

group_id="$(kc get groups -r "$realm" -q "search=$group" -q exact=true --fields id --format csv --noquotes)"
if [ -z "$group_id" ]; then
    group_id="$(kc create groups -r "$realm" -s "name=$group" -i)"
fi

# A rule that nobody meets refuses. (The opposite, "not the service account", would let every member in.)
kc get roles/nobody -r "$realm" > /dev/null 2>&1 ||
    kc create roles -r "$realm" -s name=nobody -s 'description=Held by nobody: rules that ask for it refuse everybody. Never assign it.' 2> /dev/null
nobody="$(kc get roles/nobody -r "$realm" --fields id --format csv --noquotes)"
put "$rules/policy" "account service" "$rules/policy/user" <<< "{\"name\":\"account service\",\"users\":[\"$account\"]}"
put "$rules/policy" nobody "$rules/policy/role" <<< "{\"name\":\"nobody\",\"roles\":[{\"id\":\"$nobody\",\"required\":true}]}"
put "$rules/permission/scope" "accounts: see and change" "$rules/permission/scope" <<< \
    '{"name":"accounts: see and change","resourceType":"Users","scopes":["view","manage"],"policies":["account service"],"decisionStrategy":"UNANIMOUS"}'
put "$rules/permission/scope" "staff: hands off" "$rules/permission/scope" <<< \
    "{\"name\":\"staff: hands off\",\"resourceType\":\"Groups\",\"resources\":[\"$group_id\"],\"scopes\":[\"manage-members\",\"impersonate-members\"],\"policies\":[\"nobody\"],\"decisionStrategy\":\"UNANIMOUS\"}"

# Everybody who is staff now. add-staff.sh does it for new ones, before they get a role.
staff=0
for role in moderator support admin super_admin; do
    for person in $(ids "roles/$role/users" -q max=1000); do
        kc update "users/$person/groups/$group_id" -r "$realm" -n -b '{}'
        staff=$((staff + 1)); one="$person"
    done
done

for place in "${places[@]}"; do echo "[$manage_users]" | kc delete "$place" -r "$realm" -f -; done

# Look with the service account's own eyes: Keycloak says for each person what the caller may do.
KC_CLI_CLIENT_SECRET="$SHWEEAIN_ACCOUNT_ADMIN_CLIENT_SECRET" /opt/keycloak/bin/kcadm.sh config credentials --config "$own" --server http://localhost:8080 --realm "$realm" --client "$client" 2> /dev/null
may() { /opt/keycloak/bin/kcadm.sh get "users/$1" -r "$realm" --config "$own" | tr -d ' \n' | grep -o '"access":{[^}]*}'; }
if ! may "$account" | grep '"manage":true' | grep -q '"mapRoles":false'; then
    echo "The service account cannot change members, or can still give roles. Take the change back with: undo" >&2
    exit 1
fi
if [ "$staff" -gt 0 ] && ! may "$one" | grep -q '"manage":false'; then
    echo "The service account can still change staff accounts." >&2
    exit 1
fi
echo "Done: $client can manage members, cannot give roles, and cannot change staff accounts (staff roles found: $staff)."
