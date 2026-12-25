#!/bin/bash
# Schema "ai" (ADR-0027): what AI help was used and what it cost. Core.Api reads and writes it.
#
# Runs after 02-search-api-role.sh when the PostgreSQL data volume is first created. It is idempotent, so an EXISTING
# database gets the schema by running it once by hand, before "Core.Tools migrate" (which may not create schemas):
#   docker compose exec postgres bash /docker-entrypoint-initdb.d/03-ai-schema.sh
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "${POSTGRES_DB:-shweeain}" <<'SQL'
CREATE SCHEMA IF NOT EXISTS ai AUTHORIZATION shweeain_owner;
GRANT USAGE ON SCHEMA ai TO shweeain_core;
ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA ai GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_core;
SQL
