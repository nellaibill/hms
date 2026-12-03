using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.IPD.Migrations
{
    /// <summary>
    /// ADR-173: numbers no longer carry leading zeros. Rewrites the admission numbers already
    /// issued in the old six-digit form (ADM-2026-000007 → ADM-2026-7). Data only, no schema
    /// change. Only values in that form are touched, so running it on a database with no such
    /// values changes nothing.
    /// </summary>
    public partial class RemoveLeadingZerosFromNumbers : Migration
    {
        private static readonly (string Table, string Column)[] Columns =
        [
            ("ipd.admissions", "admission_number"),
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
