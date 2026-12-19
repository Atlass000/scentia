using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Community.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCommunity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "community");

            migrationBuilder.CreateTable(
                name: "ratings",
                schema: "community",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Stars = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ratings", x => new { x.UserId, x.FragranceId });
                    table.CheckConstraint("ck_ratings_stars", "\"Stars\" between 1 and 5");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ratings_FragranceId",
                schema: "community",
                table: "ratings",
                column: "FragranceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ratings",
                schema: "community");
        }
    }
}
