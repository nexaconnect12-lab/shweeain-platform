-- One time, after an existing database first starts with the image postgis/postgis:17-3.7 (from 17-3.6).
-- New databases do not need it. Take a backup first; steps: infrastructure/docker/README.md, infrastructure/server/README.md.
--
-- The PostGIS functions in the database stay at 3.6 until the extension is updated. Text sorting is the same in both images
-- (glibc 2.41), so no index is rebuilt. From 17-3.5: run postgis-17-3.6.sql instead, it updates to the newest version too.
-- Running it again is safe.
\set ON_ERROR_STOP on
SET client_min_messages = error;

\connect shweeain
SET client_min_messages = error;
ALTER EXTENSION postgis UPDATE;

SELECT extversion AS postgis FROM pg_extension WHERE extname = 'postgis';
SELECT datname, datcollversion = pg_database_collation_actual_version(oid) AS sort_order_current
FROM pg_database WHERE datallowconn ORDER BY datname;
