using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-161: a procedure line keeps the doctor's charge entered at billing (already inside its
    /// unit price). Empty on every existing line.
    /// </summary>
    public partial class AddInvoiceLineDoctorCharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "doctor_charge",
                schema: "billing",
                table: "invoice_line_items",
                type: "numeric(12,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "doctor_charge",
                schema: "billing",
                table: "invoice_line_items");
        }
    }
}
