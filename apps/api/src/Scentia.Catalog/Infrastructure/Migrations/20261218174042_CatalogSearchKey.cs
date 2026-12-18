using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Catalog.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CatalogSearchKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchKey",
                schema: "catalog",
                table: "fragrances_v2",
                type: "character varying(320)",
                maxLength: 320,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_fragrances_v2_SearchKey",
                schema: "catalog",
                table: "fragrances_v2",
                column: "SearchKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_fragrances_v2_SearchKey",
                schema: "catalog",
                table: "fragrances_v2");

            migrationBuilder.DropColumn(
                name: "SearchKey",
                schema: "catalog",
                table: "fragrances_v2");
        }
    }
}
