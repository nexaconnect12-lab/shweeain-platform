#!/usr/bin/env bash
# Restore drill (NFR-DR-01): makes a backup, restores it into new throwaway containers and checks the result.
#
#   scripts/backup/drill.sh               the local stack as the source; it is only read
#   scripts/backup/drill.sh --synthetic   made-up data in a throwaway source (CI)
#   scripts/backup/drill.sh --set SET     a set that exists, for example the server's; it is only read. gpg asks for the
#                                         passphrase of the real private key. The restored personal data is on this
#                                         computer for the minutes of the drill
#
# The backup, its key and every container of the drill are removed at the end, also after a failure. Core.Tools must be
# built (Release). The local stack needs its secrets: pwsh ./scripts/check-user-secrets.ps1 -Fix
set -euo pipefail
umask 077
# shellcheck source=scripts/backup/common.sh
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

synthetic='' given_set=''
case "${1:-}" in
  '') ;;
  --synthetic) synthetic=1 ;;
  --set)
    [ -f "${2:-}/backup.txt" ] || fail "--set must be a backup set (a folder with backup.txt)."
    given_set=$(cd "$2" && pwd)
    ;;
  *) fail "Unknown option $1" ;;
esac
need docker gpg sha256sum tar dotnet curl diff

compose="$repo_root/infrastructure/docker/docker-compose.yml"
image_of() { grep -oE "image: *$1[^ ]*" "$compose" | head -1 | sed 's/image: *//'; }
postgres_image=$(image_of postgis/postgis) storage_image=$(image_of chrislusf/seaweedfs) keycloak_image=$(image_of quay.io/keycloak/keycloak)
random() { od -An -N16 -tx1 /dev/urandom | tr -d ' \n'; }
host_path() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else echo "$1"; fi; }

id="shweeain-drill-$(random | cut -c1-8)"
work=$(mktemp -d)
if [ -z "$given_set" ]; then
  export GNUPGHOME="$work/gnupg"
  mkdir "$GNUPGHOME"
fi
created=()
cleanup() {
  local status=$?
  gpgconf --kill all 2> /dev/null || true
  local container
  for container in "${created[@]}"; do docker rm --force --volumes "$container" > /dev/null || true; done
  docker network rm "$id" > /dev/null 2>&1 || true
  rm -rf -- "${work:?}"
  [ "$status" = 0 ] || echo "DRILL FAILED" >&2
}
trap cleanup EXIT
docker network create "$id" > /dev/null

password=$(random) s3_access="drill$(random | cut -c1-8)" s3_secret=$(random)
export DRILL_PASSWORD="$password" AWS_ACCESS_KEY_ID="$s3_access" AWS_SECRET_ACCESS_KEY="$s3_secret"

port_of() { docker port "$1" "$2/tcp" | head -1 | sed 's/.*://'; }

wait_for() {
  local what=$1
  shift
  for _ in $(seq 1 90); do "$@" > /dev/null 2>&1 && return 0; sleep 1; done
  fail "$what did not start."
}

start_postgres() {
  local name="$id-$1"
  created+=("$name")
  # Passwords go through the environment, never onto a command line.
  POSTGRES_PASSWORD=$password SHWEEAIN_MIGRATOR_PASSWORD=$password SHWEEAIN_CORE_PASSWORD=$password SHWEEAIN_SEARCH_PASSWORD=$password \
    SHWEEAIN_SEARCH_API_PASSWORD=$password KEYCLOAK_DB_PASSWORD=$password \
    dk run --detach --name "$name" --network "$id" --publish 127.0.0.1::5432 \
    --env POSTGRES_DB=shweeain --env POSTGRES_USER=shweeain_admin --env POSTGRES_PASSWORD --env SHWEEAIN_MIGRATOR_PASSWORD --env SHWEEAIN_CORE_PASSWORD \
    --env SHWEEAIN_SEARCH_PASSWORD --env SHWEEAIN_SEARCH_API_PASSWORD --env KEYCLOAK_DB_PASSWORD \
    --volume "$(host_path "$repo_root")/infrastructure/database/init:/docker-entrypoint-initdb.d:ro" "$postgres_image" > /dev/null
  # Over TCP: during the first start the server listens on its local socket only.
  wait_for "PostgreSQL $1" dk exec "$name" pg_isready -h 127.0.0.1 -U shweeain_admin -d shweeain
}

# Runs a command with Core.Tools pointed at a drill database and bucket instead of the local stack.
with_drill() {
  local database=$1 bucket=$2 port
  shift 2
  port=$(port_of "$id-$database" 5432)
  (
    export DOTNET_ENVIRONMENT=Development Postgres__Host=127.0.0.1 Postgres__Port=$port Postgres__Password=$password
    export Media__S3__ServiceUrl="http://127.0.0.1:$storage_port" Media__S3__AccessKey=$s3_access Media__S3__SecretKey=$s3_secret Media__S3__Bucket=$bucket
    "$@"
  )
}

say "Starting throwaway containers ($id)"
created+=("$id-storage")
dk run --detach --name "$id-storage" --publish 127.0.0.1::8333 --env AWS_ACCESS_KEY_ID --env AWS_SECRET_ACCESS_KEY "$storage_image" \
  server -dir=/data -ip=localhost -ip.bind=0.0.0.0 -master.telemetry=false -s3 > /dev/null
storage_port=$(port_of "$id-storage" 8333)
wait_for "Storage" curl --fail --silent "http://127.0.0.1:$storage_port/healthz"

if [ -z "$given_set" ]; then
  gpg --batch --quiet --pinentry-mode loopback --passphrase '' --quick-generate-key "ShweEain restore drill" rsa3072 encrypt never 2> /dev/null
  gpg --batch --armor --export > "$work/public.asc"
fi

if [ -n "$synthetic" ]; then
  source_container="$id-source"
  start_postgres source
  say "Making synthetic data"
  with_drill source source-photos tools migrate > /dev/null 2>&1 || fail "The migrations failed."
  with_drill source source-photos tools import-location "$(host_path "$repo_root")/data/seed/location/synthetic-location-v2.json" > /dev/null
  with_drill source source-photos tools import-reference "$(host_path "$repo_root")/data/seed/reference/reference-v3.json" > /dev/null
  with_drill source source-photos tools seed-listings >&2
  photo=$(random)
  mkdir -p "$work/photo/photos/$photo" "$work/ring"
  printf 'synthetic photo' > "$work/photo/photos/$photo/thumb.jpg"
  db_query "$source_container" shweeain -q <<SQL
INSERT INTO media.media_asset (id, owner_id, content_hash, original_bytes, created_at) VALUES ('$photo', gen_random_uuid(), repeat('a', 64), 15, now());
INSERT INTO media.media_variant (asset_id, name, width, height, bytes, storage_key) VALUES ('$photo', 'thumb', 1, 1, 15, 'photos/$photo/thumb.jpg');
SQL
  tar -C "$work/photo" -cf - "photos/$photo/thumb.jpg" | with_drill source source-photos tools photos-import >&2
  db_query "$source_container" keycloak -q -c "SET ROLE keycloak; CREATE TABLE user_entity (id text PRIMARY KEY); INSERT INTO user_entity VALUES ('synthetic');"
  printf '<key id="synthetic"/>' > "$work/ring/key-synthetic.xml"
  ring_backup=(--key-ring "$work/ring") ring_restore=(--key-ring-to "$work/ring-restored")
  run_backup() { with_drill source source-photos "$@"; }
elif [ -n "$given_set" ]; then
  if [ -f "$given_set/key-ring.tar.gpg" ]; then ring_restore=(--key-ring-to "$work/ring-restored"); else ring_restore=(--no-key-ring); fi
else
  source_container=shweeain-postgres-1
  ring_backup=(--no-key-ring) ring_restore=(--no-key-ring)
  run_backup() { "$@"; }
fi

if [ -n "$given_set" ]; then
  set_path=$given_set backup_seconds=''
else
  started=$SECONDS
  set_path=$(run_backup "$backup_dir/backup.sh" --to "$work/sets" --recipient "$work/public.asc" "${ring_backup[@]}" --postgres-container "$source_container")
  backup_seconds=$((SECONDS - started))
  "$backup_dir/check-backups.sh" --in "$work/sets" >&2
fi

started=$SECONDS
start_postgres target
with_drill target target-photos "$backup_dir/restore.sh" --from "$set_path" "${ring_restore[@]}" --postgres-container "$id-target"
restore_seconds=$((SECONDS - started))

# Only the counts can be compared with a set that exists (restore.sh did): its source is not here.
[ -n "$given_set" ] || say "Comparing tables, owners and permissions"
for database in shweeain keycloak; do
  [ -z "$given_set" ] || break
  for side in "$source_container" "$id-target"; do
    # Not compared: random \restrict lines and empty lines (older pg_dump has neither), the server version, and how PostgreSQL writes "varchar IN (list)" (after a
    # reload the same rule carries its type casts and brackets elsewhere). Everything else must be equal.
    dk exec "$side" bash -c 'exec pg_dump --username "$POSTGRES_USER" --dbname "$0" --schema-only' "$database" \
      | grep -vE '^\\(un)?restrict|^-- Dumped|^$' | sed -E '/ARRAY\[/ s/::character varying|::text(\[\])?|[()]//g' > "$work/schema-$side"
  done
  diff "$work/schema-$source_container" "$work/schema-$id-target" >&2 || fail "The structure of $database differs."
done
[ -z "$synthetic" ] || diff -r "$work/ring" "$work/ring-restored" >&2 || fail "The key ring differs."

say "Steps after the restore"
taken_at=$(sed -n 's/^taken_at=//p' "$set_path/backup.txt")
with_drill target target-photos tools outbox-replay --since "$(date -u -d "$taken_at 1 hour ago" +%Y-%m-%dT%H:%M:%SZ)" >&2
with_drill target target-photos tools reconcile-search >&2

say "Refusing to restore over data"
if with_drill target target-photos "$backup_dir/restore.sh" --from "$set_path" --key-ring-to "$work/other" --no-key-ring --postgres-container "$id-target" 2> "$work/refused"; then
  fail "A second restore into the same database was not refused."
fi
grep -q 'already has' "$work/refused" || { cat "$work/refused" >&2; fail "The second restore failed for another reason."; }

if [ -z "$synthetic" ]; then
  say "Starting Keycloak on the restored accounts"
  created+=("$id-keycloak")
  KC_DB_PASSWORD=$password dk run --detach --name "$id-keycloak" --network "$id" --publish 127.0.0.1::8080 \
    --env KC_DB=postgres --env "KC_DB_URL=jdbc:postgresql://$id-target:5432/keycloak" --env KC_DB_USERNAME=keycloak --env KC_DB_PASSWORD \
    "$keycloak_image" start-dev > /dev/null
  wait_for "The restored realm" curl --fail --silent "http://127.0.0.1:$(port_of "$id-keycloak" 8080)/realms/shweeain/.well-known/openid-configuration"
fi

if [ -n "$given_set" ] && [ -d "$work/ring-restored" ]; then
  [ -n "$(find "$work/ring-restored" -name 'key-*.xml')" ] || fail "The key ring holds no key."
  say "The key ring holds its key"
fi

echo "DRILL PASSED: ${backup_seconds:+backup $backup_seconds s, }restore ${restore_seconds} s, set $(du -sh "$set_path" | cut -f1) (state of $taken_at)"
