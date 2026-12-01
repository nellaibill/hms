using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-162: an "Others - Specify" procedure, injection or scan keeps the name typed at the
    /// counter. Empty on every existing line.
    /// </summary>
    public partial class AddInvoiceLineCustomServiceName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "custom_service_name",
                schema: "billing",
                table: "invoice_line_items",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "custom_service_name",
                schema: "billing",
                table: "invoice_line_items");
        }
    }
}
