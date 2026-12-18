using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CatalogReviewAndAliases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fragrance_aliases",
                schema: "catalog",
                columns: table => new
                {
                    FromId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IntoId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fragrance_aliases", x => x.FromId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fragrance_aliases_IntoId",
                schema: "catalog",
                table: "fragrance_aliases",
                column: "IntoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fragrance_aliases",
                schema: "catalog");
        }
    }
}
