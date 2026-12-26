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

/** The Lab OP Report sorted by Report Generation Time (ADR-274): earliest or latest report first. */
export type ReportTimeSort = 'asc' | 'desc';

/** The heading's clicks: ascending, descending, then back to the report's own order. */
export function nextReportTimeSort(sort: ReportTimeSort | undefined): ReportTimeSort | undefined {
  if (!sort) return 'asc';
  return sort === 'asc' ? 'desc' : undefined;
}

/** The bills by report time. A bill with no results saved yet goes last either way; bills with
 * the same time, or none, keep the report's order. */
export function sortBillsByReportTime(bills: LabBillGroup[], reportTimes: ReadonlyMap<string, string>, sort: ReportTimeSort): LabBillGroup[] {
  const timed: { bill: LabBillGroup; time: number }[] = [];
  const untimed: LabBillGroup[] = [];
  for (const bill of bills) {
    const time = Date.parse(reportTimes.get(bill.invoiceId) ?? '');
    if (Number.isNaN(time)) untimed.push(bill);
    else timed.push({ bill, time });
  }
  timed.sort((a, b) => (sort === 'asc' ? a.time - b.time : b.time - a.time));
  return [...timed.map(({ bill }) => bill), ...untimed];
}
