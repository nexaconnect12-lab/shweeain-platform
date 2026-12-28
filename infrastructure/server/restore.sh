#!/bin/bash
# Puts a backup set onto a NEW server (README.md, "Restore onto a new server"). Two steps:
#   bash restore.sh prepare practice|real   checks the settings and builds the programs (needs no backup)
#   bash restore.sh run <set>               restores, starts everything and shows how long each step took
# practice: nobody outside can reach the copy, and it cannot send e-mails or phone notifications.
# real: the DNS records must point to this server already; it takes over from the lost one.
# Both refuse a server that has data. "run" needs the private backup key in gpg; remove it afterwards.
set -euo pipefail
fail() { echo "ERROR: $*" >&2; exit 1; }
usage() { fail "Usage: bash restore.sh prepare practice|real   or   bash restore.sh run <set>"; }

step_name='' step_start=0 summary=''
finish_step() {
    [ -z "$step_name" ] || summary+="$(printf '%6s s  %s' "$((SECONDS - step_start))" "$step_name")"$'\n'
    step_name=''
}
step() {
    finish_step
    step_name=$1 step_start=$SECONDS
    echo "== $1"
}
show_times() {
    finish_step
    printf '\n%s%6s s  together\n' "$summary" "$SECONDS"
}

# One value of .env, without quotes. Never printed.
setting() {
    sed -n "s/^$1=//p" .env | tail -n 1 | tr -d '\r' | sed -E "s/^'(.*)'\$/\1/; s/^\"(.*)\"\$/\1/"
}
put_setting() {
    local rest
    rest="$(grep -v "^$1=" .env || true)"
    printf '%s\n%s=%s\n' "$rest" "$1" "$2" > .env
}
drop_setting() {
    local rest
    rest="$(grep -v "^$1=" .env || true)"
    printf '%s\n' "$rest" > .env
}

prepare() {
    local mode=$1 name service missing=''
    [ -z "$(docker volume ls -q | grep '^shweeain-server' || true)" ] || fail "This server has TohEain data already. Restore only onto a new server."
    [ -f .env ] || fail ".env is missing: copy your private copy into $PWD."
    [ -f secrets/keyring.pfx ] || fail "secrets/keyring.pfx is missing: copy your private copy into $PWD/secrets."
    ! grep -q '=CHANGE_ME' .env || fail ".env still contains CHANGE_ME: this is not the copy from the server."
    # People may have cancelled a deletion after the backup (docs/operations/DISASTER_RECOVERY.md, section 5).
    put_setting DELETION_WORKER_ENABLED false
    # The copy may be older than the settings the code knows now. Names only.
    while IFS= read -r name; do
        grep -q "^$name=" .env || missing+=" $name"
    done < <(sed -nE 's/^([A-Z][A-Z0-9_]*)=.*/\1/p' .env.example)
    [ -z "$missing" ] || echo "NOTE: your copy of .env does not have these settings (.env.example explains them):$missing"

    chmod 600 .env
    chmod 755 secrets
    chmod 644 secrets/keyring.pfx   # read by the service's own user in the container; the password protects it
    # In .env, so that every later "docker compose" on this server uses the same files.
    if [ "$mode" = practice ]; then
        put_setting COMPOSE_PATH_SEPARATOR :
        put_setting COMPOSE_FILE docker-compose.yml:docker-compose.trial.yml:docker-compose.practice.yml
        put_setting TRIAL_DIR .
    else
        for name in COMPOSE_PATH_SEPARATOR COMPOSE_FILE TRIAL_DIR; do drop_setting "$name"; done
    fi

    step "Downloads"
    docker compose pull --quiet --ignore-buildable --policy missing
    for service in gateway core search indexer migrate web admin; do   # one at a time: 4 GB of memory
        step "Build $service"
        docker compose build --quiet "$service"
    done
    show_times
    echo "PREPARED ($mode). Next: bash restore.sh run <set>"
}

run() {
    local set=$1 domain practice='' port=443 trust=() postgres taken_at since code problems='' name
    [ -f "$set/backup.txt" ] || fail "$set is not a backup set (a folder with backup.txt)."
    [ "$(setting DELETION_WORKER_ENABLED)" = false ] || fail "Run this first: bash restore.sh prepare practice|real"
    [ -z "$(setting COMPOSE_FILE)" ] || practice='Practice needs no DNS records. '
    domain="$(setting DOMAIN)"
    if [ -n "$practice" ]; then port=58443 trust=(--cacert root.crt); fi
    gpg --list-secret-keys --with-colons 2> /dev/null | grep -q '^sec' || fail "The private backup key is not here: gpg --import backup-private-key.asc"
    if [ -t 0 ]; then GPG_TTY="$(tty)"; export GPG_TTY; fi   # where gpg asks for the passphrase
    address() { curl --silent --max-time 10 --resolve "$1:$port:127.0.0.1" "${trust[@]}" --output /dev/null --write-out '%{http_code}' "https://$1:$port$2"; }

    umask 077
    ring="$(mktemp -d)"
    trap 'rm -rf -- "${ring:?}"' EXIT

    step "Empty databases, photo store and https"
    docker compose up -d --no-deps --wait postgres storage
    if [ -n "$practice" ]; then
        docker compose up -d --no-deps caddy
        for _ in $(seq 1 30); do
            docker compose exec -T caddy cat /data/caddy/pki/authorities/local/root.crt > root.crt.new 2> /dev/null && [ -s root.crt.new ] && break
            sleep 1
        done
        [ -s root.crt.new ] || fail "Caddy made no certificate: docker compose logs caddy"
        chmod 644 root.crt.new
        mv root.crt.new root.crt
    else
        docker compose up -d --no-deps caddy
    fi
    for _ in $(seq 1 60); do
        code="$(address "api.$domain" / || true)"
        [ "$code" = 000 ] || [ -z "$code" ] || break
        sleep 3
    done
    [ "$code" != 000 ] && [ -n "$code" ] || fail "No https on this server for api.$domain. ${practice:-Do the DNS records point to this server? }Look: docker compose logs caddy"

    step "Databases and photos"
    postgres="$(docker compose ps --format '{{.Name}}' postgres)"
    SHWEEAIN_TOOLS_COMPOSE_SERVICE=migrate ../../scripts/backup/restore.sh --from "$set" --key-ring-to "$ring" --postgres-container "$postgres"

    step "Key ring of the unit numbers"
    tar -C "$ring" -cf - . | docker compose run --rm -T --no-deps --entrypoint /bin/sh core -c \
        'umask 077; [ -z "$(ls -A /keys)" ] || { echo "The key ring volume is not empty." >&2; exit 1; }; tar -C /keys --no-same-owner --no-overwrite-dir -xf -'
    docker compose run --rm -T --no-deps migrate unit-numbers-verify

    step "Bring the database up to the code, send waiting messages again"
    docker compose run --rm -T --no-deps migrate migrate
    taken_at="$(sed -n 's/^taken_at=//p' "$set/backup.txt")"
    since="$(date -u -d "$taken_at 1 hour ago" +%Y-%m-%dT%H:%M:%SZ)"
    docker compose run --rm -T --no-deps migrate outbox-replay --since "$since"

    step "Start all services"
    docker compose up -d
    docker compose up -d --no-deps --wait caddy gateway core search indexer web admin keycloak

    step "Checks"
    docker compose run --rm -T --no-deps migrate reconcile-search || problems+=" search"
    while read -r name path; do
        code="$(address "$name" "$path" || true)"
        printf '%4s  https://%s%s\n' "$code" "$name" "$path"
        case "$code" in 2* | 3*) ;; *) problems+=" https://$name$path" ;; esac
    done <<< "api.$domain /health/ready
login.$domain /realms/shweeain/.well-known/openid-configuration
$domain /en
staff.$domain /"
    show_times
    echo "The backup is from $taken_at."
    [ -z "$problems" ] || fail "Restored, but not all well:$problems"
    echo "RESTORED. Next: look at it yourself, then remove the private key (README.md, \"Restore onto a new server\")."
    [ -n "$practice" ] || echo "Deletions of accounts are off. After three days: DELETION_WORKER_ENABLED=true in .env, then docker compose up -d --no-deps core"
}

[ $# -eq 2 ] || usage
case $1 in
    prepare)
        case $2 in practice | real) ;; *) usage ;; esac
        cd "$(dirname "$0")"
        prepare "$2"
        ;;
    run)
        [ -d "$2" ] || fail "There is no folder $2."
        set_dir="$(cd "$2" && pwd)"
        cd "$(dirname "$0")"
        run "$set_dir"
        ;;
    *) usage ;;
esac
