using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdvertiserReplica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "advertiser",
                schema: "search",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    contact_verified = table.Column<bool>(type: "boolean", nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_advertiser", x => x.user_id);
                    table.CheckConstraint("ck_advertiser_type", "advertiser_type IN ('unknown', 'owner', 'authorised_tenant', 'agent')");
                    table.CheckConstraint("ck_advertiser_version", "last_version >= 0");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "advertiser",
                schema: "search");
        }
    }
}
