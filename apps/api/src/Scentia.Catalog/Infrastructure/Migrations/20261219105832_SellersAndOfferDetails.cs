using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SellersAndOfferDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_offers_VariantId",
                schema: "catalog",
                table: "offers");

            migrationBuilder.AddColumn<bool>(
                name: "InStock",
                schema: "catalog",
                table: "offers",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellerId",
                schema: "catalog",
                table: "offers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SizeMl",
                schema: "catalog",
                table: "offers",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                schema: "catalog",
                table: "offers",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "Sponsored",
                schema: "catalog",
                table: "offers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "sellers",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SiteUrl = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    SourceType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sellers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_offers_VariantId_SellerId_SizeMl",
                schema: "catalog",
                table: "offers",
                columns: new[] { "VariantId", "SellerId", "SizeMl" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sellers",
                schema: "catalog");

            migrationBuilder.DropIndex(
                name: "IX_offers_VariantId_SellerId_SizeMl",
                schema: "catalog",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "InStock",
                schema: "catalog",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "SellerId",
                schema: "catalog",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "SizeMl",
                schema: "catalog",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "Source",
                schema: "catalog",
                table: "offers");

            migrationBuilder.DropColumn(
                name: "Sponsored",
                schema: "catalog",
                table: "offers");

            migrationBuilder.CreateIndex(
                name: "IX_offers_VariantId",
                schema: "catalog",
                table: "offers",
                column: "VariantId");
        }
    }
}
