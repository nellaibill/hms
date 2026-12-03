using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Patients.Migrations
{
    /// <summary>
    /// ADR-173: numbers no longer carry leading zeros. Rewrites the UHIDs and OP/IP Nos already
    /// issued in the old six-digit form (P-2026-040123 → P-2026-40123, OP-2026-000045 →
    /// OP-2026-45). Data only, no schema change. Only values in that form are touched, so running
    /// it on a database with no such values changes nothing. Each value comes from a sequence that
    /// never repeats, so no two values can end up the same. Billing, Laboratory and Pharmacy have
    /// their own migration of the same name for their copies of these numbers.
    /// </summary>
    public partial class RemoveLeadingZerosFromNumbers : Migration
    {
        private static readonly (string Table, string Column)[] Columns =
        [
            ("patients.patients", "uhid"),
            ("patients.patient_visits", "visit_number"),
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
