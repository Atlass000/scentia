using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Referrals.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialReferrals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "referrals");

            migrationBuilder.CreateTable(
                name: "codes",
                schema: "referrals",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Uses = table.Column<int>(type: "integer", nullable: false),
                    RewardDaysEarned = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_codes", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "grants",
                schema: "referrals",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grants", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "redemptions",
                schema: "referrals",
                columns: table => new
                {
                    RedeemerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CodeUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RedeemedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RewardedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_redemptions", x => x.RedeemerId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_codes_Code",
                schema: "referrals",
                table: "codes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_redemptions_CodeUserId",
                schema: "referrals",
                table: "redemptions",
                column: "CodeUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "codes",
                schema: "referrals");

            migrationBuilder.DropTable(
                name: "grants",
                schema: "referrals");

            migrationBuilder.DropTable(
                name: "redemptions",
                schema: "referrals");
        }
    }
}
