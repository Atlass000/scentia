using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Library.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "library");

            migrationBuilder.CreateTable(
                name: "anonymous_usage",
                schema: "library",
                columns: table => new
                {
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_anonymous_usage", x => new { x.Key, x.Day });
                });

            migrationBuilder.CreateTable(
                name: "favorites",
                schema: "library",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_favorites", x => new { x.UserId, x.FragranceId });
                });

            migrationBuilder.CreateTable(
                name: "search_history",
                schema: "library",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    NoteIds = table.Column<List<string>>(type: "text[]", nullable: false),
                    Preference = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ResultIds = table.Column<List<string>>(type: "text[]", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_search_history", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "usage_counters",
                schema: "library",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usage_counters", x => new { x.UserId, x.Day });
                });

            migrationBuilder.CreateIndex(
                name: "IX_anonymous_usage_Day",
                schema: "library",
                table: "anonymous_usage",
                column: "Day");

            migrationBuilder.CreateIndex(
                name: "IX_search_history_UserId_CreatedAt",
                schema: "library",
                table: "search_history",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anonymous_usage",
                schema: "library");

            migrationBuilder.DropTable(
                name: "favorites",
                schema: "library");

            migrationBuilder.DropTable(
                name: "search_history",
                schema: "library");

            migrationBuilder.DropTable(
                name: "usage_counters",
                schema: "library");
        }
    }
}
