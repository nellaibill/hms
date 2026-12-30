using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Platform.Migrations
{
    /// <inheritdoc />
    public partial class AddLaboratoryEnabledModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "enabled_modules",
                schema: "platform",
                table: "tenants",
                type: "text",
                nullable: false,
                defaultValue: "patient-management,clinical-care,diagnostics,pharmacy,support-services,finance-billing,records-compliance,workforce-admin,engagement,reports-analytics,identity-administration,discharge-summary,laboratory",
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "patient-management,clinical-care,diagnostics,pharmacy,support-services,finance-billing,records-compliance,workforce-admin,engagement,reports-analytics,identity-administration,discharge-summary");

            // ADR-217: the new default only covers hospitals registered from now on. Login
            // strips permissions whose module isn't in enabled_modules, so without this every
            // existing hospital's Lab Technicians lose laboratory.create/edit (ADR-215) at
            // sign-in and the lab stays read-only. Every hospital that has "diagnostics" gets
            // it: laboratory.* only opens Laboratory Workflow steps diagnostics.* already opens.
            migrationBuilder.Sql(
                """
                UPDATE platform.tenants
                SET enabled_modules = enabled_modules || ',laboratory'
                WHERE 'diagnostics' = ANY (string_to_array(enabled_modules, ','))
                  AND NOT ('laboratory' = ANY (string_to_array(enabled_modules, ',')));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The backfill isn't undone: it can't tell backfilled hospitals from ones a Platform
            // Admin gave the module, and removing it would bring back the read-only lab.
            migrationBuilder.AlterColumn<string>(
                name: "enabled_modules",
                schema: "platform",
                table: "tenants",
                type: "text",
                nullable: false,
                defaultValue: "patient-management,clinical-care,diagnostics,pharmacy,support-services,finance-billing,records-compliance,workforce-admin,engagement,reports-analytics,identity-administration,discharge-summary",
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "patient-management,clinical-care,diagnostics,pharmacy,support-services,finance-billing,records-compliance,workforce-admin,engagement,reports-analytics,identity-administration,discharge-summary,laboratory");
        }
    }
}
