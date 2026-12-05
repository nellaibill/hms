using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Masters.Migrations
{
    /// <summary>
    /// ADR-196: a radiology service can have Radiology Billing ask how many are billed (e.g. 2
    /// Digital X-ray films), the line charging price × quantity. Off for every service except the
    /// one named exactly "Digital X-ray", which the hospital asked for; any other can be switched
    /// on in Masters → Diagnostic Services.
    /// </summary>
    public partial class AddDiagnosticServiceQuantityAtBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "quantity_at_billing",
                schema: "masters",
                table: "diagnostic_services",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                """
                UPDATE masters.diagnostic_services
                SET quantity_at_billing = TRUE
                WHERE service_type = 'Radiology'
                  AND lower(btrim(name)) = 'digital x-ray';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "quantity_at_billing",
                schema: "masters",
                table: "diagnostic_services");
        }
    }
}
