using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scentia.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CheckoutLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckoutStartedAt",
                schema: "billing",
                table: "subscriptions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckoutStartedAt",
                schema: "billing",
                table: "subscriptions");
        }
    }
}
