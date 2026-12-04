using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Pharmacy.Migrations
{
    /// <summary>
    /// ADR-182: rewrites the copy of the patient's name on indents, and on sales and returns of a registered patient (a walk-in's name stays as typed) in name case: each word's first letter capital, the rest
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
                UPDATE pharmacy.pharmacy_indents
                SET patient_name = initcap(patient_name)
                WHERE patient_name <> initcap(patient_name);
                """);

            migrationBuilder.Sql(
                """
                UPDATE pharmacy.pharmacy_sales
                SET customer_name = initcap(customer_name)
                WHERE patient_id IS NOT NULL AND customer_name <> initcap(customer_name);
                """);

            migrationBuilder.Sql(
                """
                UPDATE pharmacy.pharmacy_sale_returns
                SET customer_name = initcap(customer_name)
                WHERE patient_id IS NOT NULL AND customer_name <> initcap(customer_name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
