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

/** What the Lab OP Report is sorted by (ADR-274): when the bill was made (Report Billing Time) or
 * when its results were last saved (Report Generation Time). */
export type BillSortColumn = 'billed' | 'report';

export interface BillSort {
  by: BillSortColumn;
  direction: 'asc' | 'desc';
}

/** The report's usual order: latest bill first. */
export const DEFAULT_BILL_SORT: BillSort = { by: 'billed', direction: 'desc' };

/** A heading's clicks: earliest first, then latest first. After that Report Generation Time goes
 * back to the usual order, and Report Billing Time, whose latest first is that order, starts over. */
export function nextBillSort(sort: BillSort, by: BillSortColumn): BillSort {
  if (sort.by !== by) return { by, direction: 'asc' };
  if (sort.direction === 'asc') return { by, direction: 'desc' };
  return by === 'report' ? DEFAULT_BILL_SORT : { by, direction: 'asc' };
}

/** The bills in the sort's order. A bill with no results saved yet goes last either way by report
 * time; bills with the same time, or none, keep the report's order. */
export function sortBills(bills: LabBillGroup[], sort: BillSort, reportTimes?: ReadonlyMap<string, string>): LabBillGroup[] {
  const timed: { bill: LabBillGroup; time: number }[] = [];
  const untimed: LabBillGroup[] = [];
  for (const bill of bills) {
    const time = Date.parse((sort.by === 'billed' ? bill.rows[0].createdAt : reportTimes?.get(bill.invoiceId)) ?? '');
    if (Number.isNaN(time)) untimed.push(bill);
    else timed.push({ bill, time });
  }
  timed.sort((a, b) => (sort.direction === 'asc' ? a.time - b.time : b.time - a.time));
  return [...timed.map(({ bill }) => bill), ...untimed];
}
