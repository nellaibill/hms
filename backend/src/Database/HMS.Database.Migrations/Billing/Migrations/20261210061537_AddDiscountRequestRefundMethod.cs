using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscountRequestRefundMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "refund_method",
                schema: "billing",
                table: "invoice_discount_requests",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_reference",
                schema: "billing",
                table: "invoice_discount_requests",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "refund_method",
                schema: "billing",
                table: "invoice_discount_requests");

            migrationBuilder.DropColumn(
                name: "refund_reference",
                schema: "billing",
                table: "invoice_discount_requests");
        }
    }
}
