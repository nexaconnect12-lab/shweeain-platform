# Shared by backup.sh, restore.sh, check-backups.sh and drill.sh. Sourced, not run.
# shellcheck shell=bash

backup_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$backup_dir/../.." && pwd)"
# Core.Tools reaches the photos and checks the search index. Its settings come from its own configuration
# (user secrets locally, environment variables elsewhere).
tools_dll="${SHWEEAIN_TOOLS_DLL:-$repo_root/src/Services/Core/ShweEain.Core.Tools/bin/Release/net10.0/ShweEain.Core.Tools.dll}"
# shellcheck disable=SC2034 # used by backup.sh and check-backups.sh
set_name_pattern='shweeain-[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]T[0-9][0-9][0-9][0-9][0-9][0-9]Z'

fail() { echo "ERROR: $*" >&2; exit 1; }
say() { echo "[$(date -u +%H:%M:%S)] $*" >&2; }

need() {
  local command
  for command in "$@"; do command -v "$command" > /dev/null || fail "$command is not installed."; done
}

# Git Bash on Windows rewrites arguments that look like paths; those for the container must stay as they are.
dk() { MSYS_NO_PATHCONV=1 docker "$@"; }

tools() {
  if [ -n "${SHWEEAIN_TOOLS_COMPOSE_SERVICE:-}" ]; then
    # On a server without .NET: the same tool in its container (infrastructure/server/backup.sh).
    docker compose run --rm -T --no-deps "$SHWEEAIN_TOOLS_COMPOSE_SERVICE" "$@"
    return
  fi
  [ -f "$tools_dll" ] || fail "Core.Tools is not built. Run: dotnet build src/Services/Core/ShweEain.Core.Tools -c Release"
  # From its own folder, where its settings files are.
  (cd "$(dirname "$tools_dll")" && dotnet "$(basename "$tools_dll")" "$@")
}

# Runs psql in the container as its administrator, over the local socket: no password is needed or shown.
db_query() {
  local container=$1 database=$2
  shift 2
  dk exec -i "$container" bash -c 'exec psql -X -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$0" -At "$@"' "$database" "$@"
}
