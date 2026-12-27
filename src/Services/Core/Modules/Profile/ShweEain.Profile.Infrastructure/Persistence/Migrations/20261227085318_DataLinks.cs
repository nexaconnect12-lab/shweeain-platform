using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Profile.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DataLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_link",
                schema: "profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    downloads = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_link", x => x.user_id);
                    table.CheckConstraint("ck_data_link_values", "octet_length(token_hash) = 32 AND downloads >= 0 AND expires_at > created_at");
                    table.ForeignKey(
                        name: "fk_data_link_user_profile",
                        column: x => x.user_id,
                        principalSchema: "profile",
                        principalTable: "user_profile",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_data_link_token_hash",
                schema: "profile",
                table: "data_link",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_link",
                schema: "profile");
        }
    }
}
