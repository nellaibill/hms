using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-211: a scan (Radiology line) keeps when the scan room marked it done, printing its
    /// label, and who did. Empty on every existing line, so every scan billed before starts as
    /// pending.
    /// </summary>
    public partial class AddInvoiceLineScanCompleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "scan_completed_at",
                schema: "billing",
                table: "invoice_line_items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "scan_completed_by",
                schema: "billing",
                table: "invoice_line_items",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "scan_completed_at",
                schema: "billing",
                table: "invoice_line_items");

            migrationBuilder.DropColumn(
                name: "scan_completed_by",
                schema: "billing",
                table: "invoice_line_items");
        }
    }
}
