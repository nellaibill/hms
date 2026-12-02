using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Masters.Migrations
{
    /// <summary>
    /// ADR-169: a procedure gets a doctor's share, as a scan has (ADR-140), so its price splits into
    /// the doctor's share, the hospital's running cost and the profit. Existing procedures' cost
    /// moves into the doctor's share, which is how the reports already counted it; for LHS,
    /// scripts/data-fixes/2026-12-02-lhs-procedure-doctor-share.sql then splits it as the tariff
    /// sheet does.
    /// </summary>
    public partial class AddDiagnosticTestDoctorCharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "doctor_charge",
                schema: "masters",
                table: "diagnostic_tests",
                type: "numeric(10,2)",
                nullable: false,
                defaultValue: 0m);

            // Until now a procedure's one cost figure was all the doctor's in the reports (ADR-124),
            // so it becomes the doctor's share and the running cost starts at 0: no report changes
            // until a hospital splits it. A procedure whose doctor's charge is entered at billing
            // (ADR-161) already holds only the running cost there, so it is left alone.
            migrationBuilder.Sql("""
                UPDATE masters.diagnostic_tests
                SET doctor_charge = cost_price, cost_price = 0
                WHERE service_type = 'Procedure' AND doctor_charge_at_billing = false AND cost_price > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE masters.diagnostic_tests
                SET cost_price = cost_price + doctor_charge
                WHERE service_type = 'Procedure' AND doctor_charge > 0;
                """);

            migrationBuilder.DropColumn(
                name: "doctor_charge",
                schema: "masters",
                table: "diagnostic_tests");
        }
    }
}
