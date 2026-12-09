import { getProfitTotals, type ProfitReportRow, type ProfitTotals } from './profitReport';

/** One bill's lab lines on the Lab OP Report (ADR-231), in the report's order. */
export interface LabBillGroup {
  invoiceId: string;
  rows: ProfitReportRow[];
  totals: ProfitTotals;
}

/** The report's lines gathered bill by bill, each bill where its first line was (latest first). */
export function groupRowsByBill(rows: ProfitReportRow[]): LabBillGroup[] {
  const byInvoice = new Map<string, ProfitReportRow[]>();
  for (const row of rows) {
    const lines = byInvoice.get(row.invoiceId);
    if (lines) lines.push(row);
    else byInvoice.set(row.invoiceId, [row]);
  }
  return [...byInvoice.entries()].map(([invoiceId, lines]) => ({ invoiceId, rows: lines, totals: getProfitTotals(lines) }));
}
