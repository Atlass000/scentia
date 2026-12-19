using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Community.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFragranceScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fragrance_scores",
                schema: "community",
                columns: table => new
                {
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Raters = table.Column<int>(type: "integer", nullable: false),
                    RatersWeighted = table.Column<double>(type: "double precision", nullable: false),
                    Score = table.Column<double>(type: "double precision", nullable: true),
                    Confidence = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Savers30d = table.Column<int>(type: "integer", nullable: false),
                    Events7d = table.Column<int>(type: "integer", nullable: false),
                    EventsPrev28d = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fragrance_scores", x => x.FragranceId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fragrance_scores",
                schema: "community");
        }
    }
}
