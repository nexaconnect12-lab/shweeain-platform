using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Wanted.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WantedOwnerDeleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "owner_deleted_at",
                schema: "wanted",
                table: "wanted_ad",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "owner_deleted_at",
                schema: "wanted",
                table: "wanted_ad");
        }
    }
}
