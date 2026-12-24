#!/bin/bash
# Runs once, when the PostgreSQL data volume is first created (docker-entrypoint-initdb.d).
# Creates extensions, one schema per bounded context (DATABASE_DESIGN.md §2), least-privilege roles,
# and Keycloak's own database. Passwords are read from the container environment with psql \getenv,
# so they never appear on a command line.
#
# Roles (DATABASE_DESIGN.md §1, SECURITY_ARCHITECTURE.md §6):
#   shweeain_owner     NOLOGIN  owns every schema and table (no one logs in as it)
#   shweeain_migrator  LOGIN    member of shweeain_owner; runs EF Core migrations with "SET ROLE shweeain_owner"
#   shweeain_core      LOGIN    Core.Api runtime: data access (no DDL) on the Core-hosted schemas only
#   shweeain_search    LOGIN    Search.Indexer runtime: data access on the search and alert schemas only
#   shweeain_search_api LOGIN   Search.Api runtime: read-only on search, saved rooms and searches in alert (02-search-api-role.sh, K-35)
# Runtime roles cannot create, alter or drop anything. Roles for Messaging.Api and Workers are added with those hosts.
# The append-only admin.audit_log (insert-only for runtime roles) is granted by its migration in Phase 20.
set -euo pipefail

: "${SHWEEAIN_MIGRATOR_PASSWORD:?required}"
: "${SHWEEAIN_CORE_PASSWORD:?required}"
: "${SHWEEAIN_SEARCH_PASSWORD:?required}"
: "${KEYCLOAK_DB_PASSWORD:?required}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv migrator_password SHWEEAIN_MIGRATOR_PASSWORD
\getenv core_password SHWEEAIN_CORE_PASSWORD
\getenv search_password SHWEEAIN_SEARCH_PASSWORD
\getenv keycloak_password KEYCLOAK_DB_PASSWORD

-- Extensions (DATABASE_DESIGN.md §7)
CREATE EXTENSION IF NOT EXISTS postgis;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS btree_gist;
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- Roles
CREATE ROLE shweeain_owner NOLOGIN;
CREATE ROLE shweeain_migrator LOGIN PASSWORD :'migrator_password' NOSUPERUSER NOCREATEDB NOCREATEROLE IN ROLE shweeain_owner;
CREATE ROLE shweeain_core     LOGIN PASSWORD :'core_password'     NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE shweeain_search   LOGIN PASSWORD :'search_password'   NOSUPERUSER NOCREATEDB NOCREATEROLE;

-- Only named roles may connect (PUBLIC has CONNECT by default).
REVOKE CONNECT ON DATABASE shweeain FROM PUBLIC;
GRANT CONNECT ON DATABASE shweeain TO shweeain_migrator, shweeain_core, shweeain_search;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;

-- One schema per bounded context, all owned by shweeain_owner. Tables come from each module's migrations.
CREATE SCHEMA location     AUTHORIZATION shweeain_owner;
CREATE SCHEMA reference    AUTHORIZATION shweeain_owner;
CREATE SCHEMA profile      AUTHORIZATION shweeain_owner;
CREATE SCHEMA listing      AUTHORIZATION shweeain_owner;
CREATE SCHEMA media        AUTHORIZATION shweeain_owner;
CREATE SCHEMA search       AUTHORIZATION shweeain_owner;
CREATE SCHEMA alert        AUTHORIZATION shweeain_owner;
CREATE SCHEMA wanted       AUTHORIZATION shweeain_owner;
CREATE SCHEMA moderation   AUTHORIZATION shweeain_owner;
CREATE SCHEMA messaging    AUTHORIZATION shweeain_owner;
CREATE SCHEMA notification AUTHORIZATION shweeain_owner;
CREATE SCHEMA admin        AUTHORIZATION shweeain_owner;

-- Runtime access. Default privileges apply to tables the owner creates later, so migrations need no GRANTs.
DO $$
DECLARE
  s text;
BEGIN
  -- Core.Api hosts these modules (BOUNDED_CONTEXTS.md §2). admin is excluded: audit-log grants come with Phase 20.
  FOREACH s IN ARRAY ARRAY['location','reference','profile','listing','media','wanted','moderation','notification','messaging'] LOOP
    EXECUTE format('GRANT USAGE ON SCHEMA %I TO shweeain_core', s);
    EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_core', s);
    EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO shweeain_core', s);
  END LOOP;

  -- Search owns its read model and the Saved Search & Alerts context (ADR-0016).
  EXECUTE 'GRANT USAGE ON SCHEMA search TO shweeain_search';
  EXECUTE 'GRANT USAGE ON SCHEMA alert TO shweeain_search';
  EXECUTE 'ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA alert GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_search';
  EXECUTE 'ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA search GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_search';
  EXECUTE 'ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA search GRANT USAGE, SELECT ON SEQUENCES TO shweeain_search';
END
$$;

-- Keycloak keeps its data in a separate database and role; the application roles cannot connect to it.
CREATE ROLE keycloak LOGIN PASSWORD :'keycloak_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE keycloak OWNER keycloak;
REVOKE CONNECT ON DATABASE keycloak FROM PUBLIC;
GRANT CONNECT ON DATABASE keycloak TO keycloak;
SQL
