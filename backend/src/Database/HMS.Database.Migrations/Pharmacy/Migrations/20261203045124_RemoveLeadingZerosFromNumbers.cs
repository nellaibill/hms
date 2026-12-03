using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HMS.Database.Migrations.Pharmacy.Migrations
{
    /// <summary>
    /// ADR-173: numbers no longer carry leading zeros. Rewrites every pharmacy document number
    /// already issued in the old six-digit form (PH-2026-000123 → PH-2026-123, GRN-, SR-, PO-,
    /// PR-, SP-, ST-, ADJ-, SC-, IND-), the stock ledger's copy of them (source_no), and the
    /// copies of UHIDs and admission numbers kept on bills and indents, so they match the
    /// Patients and IPD migrations of the same name. Supplier and payment references typed in by
    /// staff are left alone. Data only, no schema change. Only values in that form are touched,
    /// so running it on a database with no such values changes nothing.
    /// </summary>
    public partial class RemoveLeadingZerosFromNumbers : Migration
    {
        private static readonly (string Table, string Column)[] Columns =
        [
            ("pharmacy.pharmacy_goods_receipts", "receipt_no"),
            ("pharmacy.pharmacy_indents", "indent_no"),
            ("pharmacy.pharmacy_indents", "admission_number"),
            ("pharmacy.pharmacy_indents", "patient_uhid"),
            ("pharmacy.pharmacy_purchase_orders", "order_no"),
            ("pharmacy.pharmacy_purchase_returns", "return_no"),
            ("pharmacy.pharmacy_sales", "bill_no"),
            ("pharmacy.pharmacy_sales", "patient_uhid"),
            ("pharmacy.pharmacy_sale_returns", "return_no"),
            ("pharmacy.pharmacy_sale_returns", "bill_no"),
            ("pharmacy.pharmacy_stock_adjustments", "adjustment_no"),
            ("pharmacy.pharmacy_stock_counts", "count_no"),
            ("pharmacy.pharmacy_stock_transfers", "transfer_no"),
            ("pharmacy.pharmacy_supplier_payments", "payment_no"),
            ("pharmacy.pharmacy_stock_transactions", "source_no"),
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
