using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// How many of the day's addresses were asked for by people searching, so that they can be held to their part of the
    /// limit (K-156). Used only in SQL, like the table.
    /// </summary>
    public partial class AddressLookupsBySearchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE location.address_lookup_day ADD COLUMN asked_by_searchers integer NOT NULL DEFAULT 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE location.address_lookup_day DROP COLUMN asked_by_searchers;");
        }
    }
}
