using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "fragrances",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    House = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    HouseSlug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    Concentration = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Gender = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Family = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SaveCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Perfumers = table.Column<List<string>>(type: "text[]", nullable: false),
                    UnmappedNotes = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fragrances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "source_cache",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CatalogIds = table.Column<List<string>>(type: "text[]", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_cache", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "accords",
                schema: "catalog",
                columns: table => new
                {
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Strength = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accords", x => new { x.FragranceId, x.Name });
                    table.ForeignKey(
                        name: "FK_accords_fragrances_FragranceId",
                        column: x => x.FragranceId,
                        principalSchema: "catalog",
                        principalTable: "fragrances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fragrance_notes",
                schema: "catalog",
                columns: table => new
                {
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Tier = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    NoteId = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fragrance_notes", x => new { x.FragranceId, x.Tier, x.NoteId });
                    table.ForeignKey(
                        name: "FK_fragrance_notes_fragrances_FragranceId",
                        column: x => x.FragranceId,
                        principalSchema: "catalog",
                        principalTable: "fragrances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fragrance_sources",
                schema: "catalog",
                columns: table => new
                {
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Attribution = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    License = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FetchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fragrance_sources", x => new { x.FragranceId, x.Source, x.SourceId });
                    table.ForeignKey(
                        name: "FK_fragrance_sources_fragrances_FragranceId",
                        column: x => x.FragranceId,
                        principalSchema: "catalog",
                        principalTable: "fragrances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fragrance_notes_NoteId",
                schema: "catalog",
                table: "fragrance_notes",
                column: "NoteId");

            migrationBuilder.CreateIndex(
                name: "IX_fragrances_HouseSlug",
                schema: "catalog",
                table: "fragrances",
                column: "HouseSlug");

            migrationBuilder.CreateIndex(
                name: "IX_fragrances_Status",
                schema: "catalog",
                table: "fragrances",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_source_cache_ExpiresAt",
                schema: "catalog",
                table: "source_cache",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "accords",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "fragrance_notes",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "fragrance_sources",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "source_cache",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "fragrances",
                schema: "catalog");
        }
    }
}
