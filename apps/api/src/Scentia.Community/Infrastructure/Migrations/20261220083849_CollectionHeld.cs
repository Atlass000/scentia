using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Community.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CollectionHeld : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Held",
                schema: "community",
                table: "collections",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Held",
                schema: "community",
                table: "collections");
        }
    }
}
