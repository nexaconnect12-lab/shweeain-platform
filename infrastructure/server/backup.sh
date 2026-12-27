#!/bin/bash
# One encrypted backup of the test server: bash backup.sh <folder> <public-key.asc>
# Uses scripts/backup/backup.sh (docs/operations/DISASTER_RECOVERY.md) with the tool from its container. The private key
# never comes to this server. Copy the folder to another place: a backup on the same server does not survive its loss.
set -euo pipefail
[ $# -eq 2 ] || { echo "Usage: bash backup.sh <folder> <public-key.asc>" >&2; exit 2; }
mkdir -p "$1"
to="$(cd "$1" && pwd)"
key="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
cd "$(dirname "$0")"
umask 077
ring="$(mktemp -d)"
trap 'rm -rf -- "${ring:?}"' EXIT
docker compose exec -T core tar -C /keys -cf - . | tar -C "$ring" -xf -
postgres="$(docker compose ps --format '{{.Name}}' postgres)"
SHWEEAIN_TOOLS_COMPOSE_SERVICE=migrate ../../scripts/backup/backup.sh --to "$to" --recipient "$key" --key-ring "$ring" --postgres-container "$postgres"
