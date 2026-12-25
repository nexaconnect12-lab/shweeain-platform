-- Rows per table of the current database, one "schema.table count" per line. Backup and restore compare the two lists.
SELECT format('%I.%I ', schemaname, tablename)
       || (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', schemaname, tablename), false, true, '')))[1]::text
FROM pg_tables
WHERE schemaname NOT IN ('pg_catalog', 'information_schema') AND tablename <> 'spatial_ref_sys'
ORDER BY schemaname COLLATE "C", tablename COLLATE "C";
