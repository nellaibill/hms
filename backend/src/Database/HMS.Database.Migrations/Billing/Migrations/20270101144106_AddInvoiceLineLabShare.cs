using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceLineLabShare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "hospital_share_percent",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "outside_lab_id",
                schema: "billing",
                table: "invoice_line_items",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hospital_share_percent",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropColumn(
                name: "outside_lab_id",
                schema: "billing",
                table: "invoice_line_items");
        }
    }
}
