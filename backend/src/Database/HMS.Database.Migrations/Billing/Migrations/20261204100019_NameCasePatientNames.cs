using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-182: rewrites the copy of the patient's name on bills, discount requests and cancel (revert) requests in name case: each word's first letter capital, the rest
    /// small ("SUDALAIAMMAL" → "Sudalaiammal", "ESAKKI MUTHU" → "Esakki Muthu"). PostgreSQL's
    /// initcap starts a new word after any character that isn't a letter or digit, the same rule
    /// as HMS.Shared.Kernel.NameCase, which keeps new names this way. Data only, no schema
    /// change; names already in name case are left alone. Down does nothing: the old casing
    /// isn't kept.
    /// </summary>
    public partial class NameCasePatientNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE billing.invoices
                SET patient_name = initcap(patient_name)
                WHERE patient_name <> initcap(patient_name);
                """);

            migrationBuilder.Sql(
                """
                UPDATE billing.invoice_discount_requests
                SET patient_name = initcap(patient_name)
                WHERE patient_name <> initcap(patient_name);
                """);

            migrationBuilder.Sql(
                """
                UPDATE billing.invoice_revert_requests
                SET patient_name = initcap(patient_name)
                WHERE patient_name <> initcap(patient_name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
