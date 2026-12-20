using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FeedMatchingAndPriceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "KeepHistory",
                schema: "catalog",
                table: "sellers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "MatchedByName",
                schema: "catalog",
                table: "feed_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Queued",
                schema: "catalog",
                table: "feed_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "feed_matches",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SellerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RowKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VariantId = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    FeedBrand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FeedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeMl = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_feed_matches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_feed_matches_sellers_SellerId",
                        column: x => x.SellerId,
                        principalSchema: "catalog",
                        principalTable: "sellers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_feed_matches_variants_VariantId",
                        column: x => x.VariantId,
                        principalSchema: "catalog",
                        principalTable: "variants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "match_candidates",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SellerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RowKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FeedBrand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FeedName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeMl = table.Column<int>(type: "integer", nullable: true),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Candidates = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_match_candidates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_match_candidates_sellers_SellerId",
                        column: x => x.SellerId,
                        principalSchema: "catalog",
                        principalTable: "sellers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "offer_price_points",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VariantId = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    SellerId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeMl = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    SeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Retracted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_offer_price_points", x => x.Id);
                    table.CheckConstraint("ck_offer_price_points_price", "\"Price\" >= 50 AND \"Price\" <= 100000");
                    table.ForeignKey(
                        name: "FK_offer_price_points_sellers_SellerId",
                        column: x => x.SellerId,
                        principalSchema: "catalog",
                        principalTable: "sellers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_offer_price_points_variants_VariantId",
                        column: x => x.VariantId,
                        principalSchema: "catalog",
                        principalTable: "variants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_feed_matches_SellerId_RowKey",
                schema: "catalog",
                table: "feed_matches",
                columns: new[] { "SellerId", "RowKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_feed_matches_VariantId",
                schema: "catalog",
                table: "feed_matches",
                column: "VariantId");

            migrationBuilder.CreateIndex(
                name: "IX_match_candidates_SellerId_RowKey",
                schema: "catalog",
                table: "match_candidates",
                columns: new[] { "SellerId", "RowKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_match_candidates_Status_LastSeenAt",
                schema: "catalog",
                table: "match_candidates",
                columns: new[] { "Status", "LastSeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_offer_price_points_SeenAt",
                schema: "catalog",
                table: "offer_price_points",
                column: "SeenAt");

            migrationBuilder.CreateIndex(
                name: "IX_offer_price_points_SellerId_VariantId_SizeMl_SeenAt",
                schema: "catalog",
                table: "offer_price_points",
                columns: new[] { "SellerId", "VariantId", "SizeMl", "SeenAt" });

            migrationBuilder.CreateIndex(
                name: "IX_offer_price_points_VariantId",
                schema: "catalog",
                table: "offer_price_points",
                column: "VariantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "feed_matches",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "match_candidates",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "offer_price_points",
                schema: "catalog");

            migrationBuilder.DropColumn(
                name: "KeepHistory",
                schema: "catalog",
                table: "sellers");

            migrationBuilder.DropColumn(
                name: "MatchedByName",
                schema: "catalog",
                table: "feed_runs");

            migrationBuilder.DropColumn(
                name: "Queued",
                schema: "catalog",
                table: "feed_runs");
        }
    }
}
