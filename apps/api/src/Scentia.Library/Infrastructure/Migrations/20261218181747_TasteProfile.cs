using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Library.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TasteProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "taste_profiles",
                schema: "library",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LikedNotes = table.Column<List<string>>(type: "text[]", nullable: false),
                    AvoidedNotes = table.Column<List<string>>(type: "text[]", nullable: false),
                    LikedFamilies = table.Column<List<string>>(type: "text[]", nullable: false),
                    Strength = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Seasons = table.Column<List<string>>(type: "text[]", nullable: false),
                    QuizAnswers = table.Column<List<string>>(type: "text[]", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taste_profiles", x => x.UserId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "taste_profiles",
                schema: "library");
        }
    }
}
