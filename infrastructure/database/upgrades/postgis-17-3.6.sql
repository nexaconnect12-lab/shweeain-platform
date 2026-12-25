-- One time, after an existing database first starts with the image postgis/postgis:17-3.6 (from 17-3.5).
-- New databases do not need it. Take a backup first and stop everything that uses the database; steps: infrastructure/docker/README.md.
--
-- 1. The PostGIS functions in the database stay at 3.5 until the extension is updated.
-- 2. The image moved from Debian 11 to 13 and sorts text differently (glibc 2.31 to 2.41). Indexes on text built with the
--    old order can miss rows and let duplicates through, so all indexes are rebuilt before the new version is recorded.
-- Running it again is safe.
\set ON_ERROR_STOP on
SET client_min_messages = error;

\connect shweeain
SET client_min_messages = error;
ALTER EXTENSION postgis UPDATE;
REINDEX DATABASE shweeain;
ALTER DATABASE shweeain REFRESH COLLATION VERSION;

\connect keycloak
SET client_min_messages = error;
REINDEX DATABASE keycloak;
ALTER DATABASE keycloak REFRESH COLLATION VERSION;

-- New databases are made from template1; a mismatch there stops CREATE DATABASE (and so a restore).
\connect template1
SET client_min_messages = error;
REINDEX DATABASE template1;
ALTER DATABASE template1 REFRESH COLLATION VERSION;

\connect postgres
SET client_min_messages = error;
REINDEX DATABASE postgres;
ALTER DATABASE postgres REFRESH COLLATION VERSION;

SELECT datname, datcollversion = pg_database_collation_actual_version(oid) AS sort_order_current
FROM pg_database WHERE datallowconn ORDER BY datname;
