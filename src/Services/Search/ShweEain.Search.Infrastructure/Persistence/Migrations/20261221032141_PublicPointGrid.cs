using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Owner decision 2026-12-21 (K-33/K-42, THREAT_MODEL T-23/T-31): the read model keeps only an approximate public
    /// point per listing. New rows are snapped by the indexer (<c>PublicPointGrid.Snap</c>); this migration snaps the rows
    /// indexed before, with the default 150 m cells and the same float8 arithmetic, recomputes every station distance from
    /// the snapped points (radius as recorded by the indexer, else the 2 000 m default) and records the grid in
    /// <c>search.index_setting</c>. An indexer configured with another cell size re-snaps at its next start; run
    /// <c>rebuild-search-index</c> to compute the cells from the exact points again. Running it twice changes nothing
    /// (a cell centre snaps to itself). Down cannot bring the exact points back (the rebuild does).
    /// </summary>
    public partial class PublicPointGrid : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                WITH p AS (
                  SELECT listing_id, ST_X(location::geometry) AS lon,
                         GREATEST(-90::float8, LEAST(90::float8,
                           (floor(ST_Y(location::geometry) / (150::float8 / 111320::float8)) + 0.5) * (150::float8 / 111320::float8))) AS lat
                  FROM search.room_listing_index
                ), s AS (
                  SELECT listing_id, lat, lon,
                         CASE WHEN cos(lat * (pi() / 180)) > 150::float8 / (111320::float8 * 360)
                              THEN 150::float8 / (111320::float8 * cos(lat * (pi() / 180))) ELSE 360::float8 END AS step
                  FROM p
                )
                UPDATE search.room_listing_index r
                SET location = ST_SetSRID(ST_MakePoint(GREATEST(-180::float8, LEAST(180::float8, (floor(s.lon / s.step) + 0.5) * s.step)), s.lat), 4326)::geography
                FROM s WHERE r.listing_id = s.listing_id;

                DELETE FROM search.listing_station_distance;
                INSERT INTO search.listing_station_distance (station_id, distance_m, listing_id)
                SELECT s.station_id, round(ST_Distance(r.location, s.location))::int, r.listing_id
                FROM search.room_listing_index r
                JOIN search.transit_station s ON s.country_code = r.country_code
                 AND ST_DWithin(r.location, s.location,
                       COALESCE((SELECT value::int FROM search.index_setting WHERE name = 'station_distance_meters'), 2000) + 0.5);

                INSERT INTO search.index_setting (name, value, updated_at) VALUES ('public_point_cell_meters', '150', now())
                ON CONFLICT (name) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM search.index_setting WHERE name = 'public_point_cell_meters';");
        }
    }
}
