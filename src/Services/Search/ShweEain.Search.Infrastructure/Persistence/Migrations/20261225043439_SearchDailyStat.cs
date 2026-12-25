using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SearchDailyStat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "search_daily_stat",
                schema: "search",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    place = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    searches = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_search_daily_stat", x => new { x.day, x.country_code, x.kind, x.place });
                    table.CheckConstraint("ck_search_daily_stat_kind", "kind IN ('total', 'no_result', 'station', 'line', 'area')");
                    table.CheckConstraint("ck_search_daily_stat_place", "(place = '') = (kind IN ('total', 'no_result'))");
                    table.CheckConstraint("ck_search_daily_stat_searches", "searches > 0");
                });

            // Counted by Search.Api alone (its only table in this schema that it writes); the indexer has no business here.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    GRANT SELECT, INSERT, UPDATE, DELETE ON search.search_daily_stat TO shweeain_search_api;
                  END IF;
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search') THEN
                    REVOKE ALL ON search.search_daily_stat FROM shweeain_search;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "search_daily_stat",
                schema: "search");
        }
    }
}
