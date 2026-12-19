using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Community.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewsAndReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "nicknames",
                schema: "community",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Normalized = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_nicknames", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "reports",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "reviews",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    FragranceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Text = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false),
                    Chips = table.Column<string[]>(type: "text[]", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reviews", x => x.Id);
                    table.CheckConstraint("ck_reviews_status", "\"Status\" in ('pending','published','rejected','hidden')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_nicknames_Normalized",
                schema: "community",
                table: "nicknames",
                column: "Normalized",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_ReporterId_TargetType_TargetId",
                schema: "community",
                table: "reports",
                columns: new[] { "ReporterId", "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_TargetId",
                schema: "community",
                table: "reports",
                column: "TargetId");

            migrationBuilder.CreateIndex(
                name: "IX_reviews_FragranceId_Status",
                schema: "community",
                table: "reviews",
                columns: new[] { "FragranceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_reviews_Status",
                schema: "community",
                table: "reviews",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_reviews_UserId_FragranceId",
                schema: "community",
                table: "reviews",
                columns: new[] { "UserId", "FragranceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nicknames",
                schema: "community");

            migrationBuilder.DropTable(
                name: "reports",
                schema: "community");

            migrationBuilder.DropTable(
                name: "reviews",
                schema: "community");
        }
    }
}
