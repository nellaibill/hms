using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Laboratory.Migrations
{
    /// <summary>
    /// ADR-173: numbers no longer carry leading zeros. Rewrites the lab order numbers already
    /// issued in the old six-digit form (LAB-2026-000001 → LAB-2026-1), and the UHID copies on
    /// lab orders (P-2026-040123 → P-2026-40123) so they match the Patients module's own
    /// migration of the same name. Data only, no schema change. Only values in that form are
    /// touched, so running it on a database with no such values changes nothing.
    /// </summary>
    public partial class RemoveLeadingZerosFromNumbers : Migration
    {
        private static readonly (string Table, string Column)[] Columns =
        [
            ("laboratory.lab_orders", "lab_order_number"),
            ("laboratory.lab_orders", "patient_uhid"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, column) in Columns)
            {
                migrationBuilder.Sql(
                    $$"""
                    UPDATE {{table}}
                    SET {{column}} = regexp_replace({{column}}, '^([A-Z]+-[0-9]{4}-)0+([0-9])', '\1\2')
                    WHERE {{column}} ~ '^[A-Z]+-[0-9]{4}-0[0-9]';
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to the six-digit form the earlier code issued.
            foreach (var (table, column) in Columns)
            {
                migrationBuilder.Sql(
                    $$"""
                    UPDATE {{table}}
                    SET {{column}} = substring({{column}} from '^[A-Z]+-[0-9]{4}-')
                        || lpad(substring({{column}} from '^[A-Z]+-[0-9]{4}-([0-9]+)$'), 6, '0')
                    WHERE {{column}} ~ '^[A-Z]+-[0-9]{4}-[1-9][0-9]{0,4}$';
                    """);
            }
        }
    }
}
