#!/bin/bash
# Search.Api runtime role shweeain_search_api (KNOWN_ISSUES K-35, THREAT_MODEL T-29): it may only READ the search read
# model; its one write area is the Saved Search & Alerts data it owns (ADR-0016: saved rooms, saved searches, removing
# the unsent alerts of a deleted saved search). Search.Indexer keeps shweeain_search (read-write).
#
# Runs after 01-init.sh when the PostgreSQL data volume is first created (docker-entrypoint-initdb.d). It is idempotent,
# so an EXISTING volume gets the role by running it once by hand (after adding POSTGRES_SEARCH_API_PASSWORD to .env and
# re-creating the container with "docker compose up -d postgres"):
#   docker compose exec postgres bash /docker-entrypoint-initdb.d/02-search-api-role.sh
# A second run only resets the password and re-applies the grants. Tables that exist already are granted here; tables
# created later get SELECT through the default privileges, and the Search migration SearchApiRole grants the same.
# The password is read from the container environment with psql \getenv, so it never appears on a command line.
set -euo pipefail

: "${SHWEEAIN_SEARCH_API_PASSWORD:?required}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "${POSTGRES_DB:-shweeain}" <<'SQL'
\getenv search_api_password SHWEEAIN_SEARCH_API_PASSWORD

SELECT NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') AS create_role \gset
\if :create_role
CREATE ROLE shweeain_search_api LOGIN PASSWORD :'search_api_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
\else
ALTER ROLE shweeain_search_api WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD :'search_api_password';
\endif

GRANT CONNECT ON DATABASE shweeain TO shweeain_search_api;
GRANT USAGE ON SCHEMA search TO shweeain_search_api;
GRANT USAGE ON SCHEMA alert TO shweeain_search_api;

-- Read model: SELECT only (without the listings' postal codes, below), on every table now and later (no INSERT, UPDATE, DELETE or TRUNCATE anywhere in search).
ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA search GRANT SELECT ON TABLES TO shweeain_search_api;
GRANT SELECT ON ALL TABLES IN SCHEMA search TO shweeain_search_api;

-- Saved Search & Alerts: only the tables and rights Search.Api uses. No default privileges in alert, so a new alert
-- table is granted explicitly by its migration.
DO $$
BEGIN
  IF to_regclass('search.__ef_migrations_history') IS NOT NULL THEN
    REVOKE ALL ON search.__ef_migrations_history FROM shweeain_search_api;
  END IF;
  IF to_regclass('search.room_listing_index') IS NOT NULL THEN
    -- Everything in room_listing_index except postal_code: with postal_point it would give the exact building point (K-42).
    -- Column rights do not extend to columns added later: a migration that adds one must grant it.
    REVOKE SELECT ON search.room_listing_index FROM shweeain_search_api;
    EXECUTE (SELECT format('GRANT SELECT (%s) ON search.room_listing_index TO shweeain_search_api', string_agg(quote_ident(attname), ', '))
             FROM pg_attribute WHERE attrelid = 'search.room_listing_index'::regclass AND attnum > 0 AND NOT attisdropped AND attname <> 'postal_code');
  END IF;
  IF to_regclass('search.search_daily_stat') IS NOT NULL THEN
    GRANT INSERT, UPDATE, DELETE ON search.search_daily_stat TO shweeain_search_api; -- anonymous counts (ADR-0024)
  END IF;
  IF to_regclass('alert.saved_listing') IS NOT NULL THEN
    GRANT SELECT, INSERT, DELETE ON alert.saved_listing TO shweeain_search_api;
    GRANT SELECT, INSERT, UPDATE, DELETE ON alert.saved_search TO shweeain_search_api;
    GRANT SELECT, DELETE ON alert.alert_delivery TO shweeain_search_api;
    GRANT SELECT, DELETE ON alert.outbox TO shweeain_search_api;
  END IF;
END
$$;
SQL
