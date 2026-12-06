using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Billing.Migrations
{
    /// <summary>
    /// ADR-203: no bill is left with no encounter type. A bill saved without a visit (a counter
    /// bill for a patient with no visit on record, a pharmacy sale, or one moved by Edit Bill to
    /// such a patient) was saved with none. OP Accounts listed it under OP, but OP Report and
    /// Collection Summary, which keep to OP and Emergency bills, left it out. Each bill still
    /// without one gets, in order: its visit's type (patients.patient_visits, same database,
    /// skipped when that table isn't there yet), IP if it is an IPD final bill (an InpatientCharge
    /// line), and OP otherwise. Only bills still without one are touched, so a value already set
    /// (by hand or by ADR-134's migration) stays. Down does nothing: the empty values aren't kept.
    /// </summary>
    public partial class BackfillInvoiceEncounterTypeOp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF to_regclass('patients.patient_visits') IS NOT NULL THEN
                        UPDATE billing.invoices i
                        SET encounter_type = v.visit_type
                        FROM patients.patient_visits v
                        WHERE v.visit_id = i.visit_id
                          AND i.encounter_type IS NULL;
                    END IF;
                END $$;

                UPDATE billing.invoices i
                SET encounter_type = 'IP'
                WHERE i.encounter_type IS NULL
                  AND EXISTS (
                      SELECT 1
                      FROM billing.invoice_line_items li
                      WHERE li.invoice_id = i.id
                        AND li.billing_type = 'InpatientCharge');

                UPDATE billing.invoices
                SET encounter_type = 'OP'
                WHERE encounter_type IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
