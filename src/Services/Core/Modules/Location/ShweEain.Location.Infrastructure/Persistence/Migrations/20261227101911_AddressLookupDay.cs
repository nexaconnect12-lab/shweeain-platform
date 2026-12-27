using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// How many addresses were asked for outside, per country and day, for the limit across all members (used only in SQL,
    /// not part of the EF model). It holds no postal code and nobody's name.
    /// </summary>
    public partial class AddressLookupDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE location.address_lookup_day (
                  country_code char(2) NOT NULL CONSTRAINT fk_address_lookup_day_country REFERENCES location.country (code),
                  day date NOT NULL,
                  asked integer NOT NULL,
                  day_limit integer NOT NULL,
                  CONSTRAINT pk_address_lookup_day PRIMARY KEY (country_code, day)
                );
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT SELECT, INSERT, UPDATE ON location.address_lookup_day TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE location.address_lookup_day;");
        }
    }
}
