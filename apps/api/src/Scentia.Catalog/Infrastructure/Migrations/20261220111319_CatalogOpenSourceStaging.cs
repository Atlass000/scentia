using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CatalogOpenSourceStaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhotoAuthor",
                schema: "catalog",
                table: "fragrances",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoLicence",
                schema: "catalog",
                table: "fragrances",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoSourceUrl",
                schema: "catalog",
                table: "fragrances",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoUrl",
                schema: "catalog",
                table: "fragrances",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "source_sync_state",
                schema: "catalog",
                columns: table => new
                {
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Cursor = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastAdded = table.Column<int>(type: "integer", nullable: false),
                    LastDuplicates = table.Column<int>(type: "integer", nullable: false),
                    LastBlocked = table.Column<int>(type: "integer", nullable: false),
                    LastInvalid = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_sync_state", x => x.Source);
                });

            migrationBuilder.CreateTable(
                name: "staging_candidates",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    NameKey = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Licence = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Author = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RetrievedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PhotoUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PhotoLicence = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PhotoAuthor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PhotoSourceUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staging_candidates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_staging_candidates_NameKey",
                schema: "catalog",
                table: "staging_candidates",
                column: "NameKey");

            migrationBuilder.CreateIndex(
                name: "IX_staging_candidates_Source_SourceId",
                schema: "catalog",
                table: "staging_candidates",
                columns: new[] { "Source", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_staging_candidates_Status_CreatedAt",
                schema: "catalog",
                table: "staging_candidates",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "source_sync_state",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "staging_candidates",
                schema: "catalog");

            migrationBuilder.DropColumn(
                name: "PhotoAuthor",
                schema: "catalog",
                table: "fragrances");

            migrationBuilder.DropColumn(
                name: "PhotoLicence",
                schema: "catalog",
                table: "fragrances");

            migrationBuilder.DropColumn(
                name: "PhotoSourceUrl",
                schema: "catalog",
                table: "fragrances");

            migrationBuilder.DropColumn(
                name: "PhotoUrl",
                schema: "catalog",
                table: "fragrances");
        }
    }
}
