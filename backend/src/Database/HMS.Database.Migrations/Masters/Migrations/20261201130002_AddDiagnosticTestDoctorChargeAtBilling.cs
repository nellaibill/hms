using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Masters.Migrations
{
    /// <summary>
    /// ADR-161: a procedure can take a doctor's charge entered at billing, added on top of its
    /// price. Off for every existing item; a hospital turns it on per procedure in the Price List
    /// (for LHS, scripts/data-fixes/2026-12-01-lhs-procedure-doctor-charge.sql).
    /// </summary>
    public partial class AddDiagnosticTestDoctorChargeAtBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "doctor_charge_at_billing",
                schema: "masters",
                table: "diagnostic_tests",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "doctor_charge_at_billing",
                schema: "masters",
                table: "diagnostic_tests");
        }
    }
}
