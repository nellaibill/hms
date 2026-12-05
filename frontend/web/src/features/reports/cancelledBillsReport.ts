import type { CancelledBillResponse } from '@hms/shared';
import type { ReportSection } from './exportUtils';

/** The Cancelled Bills report's filters (ADR-188): one consultant, and a free-text search. */
export interface CancelledBillsFilter {
  consultantId?: string;
  search?: string;
}

export interface CancelledBillsTotals {
  bills: number;
  netAmount: number;
  refundedAmount: number;
}

/** The bills the filters keep: a consultant keeps the bills with a line billed to them; the
 * search matches the bill number, patient, UHID, reason, or who asked for or approved it. */
export function filterCancelledBills(bills: readonly CancelledBillResponse[], filter: CancelledBillsFilter): CancelledBillResponse[] {
  const term = filter.search?.trim().toLowerCase();
  return bills.filter((bill) => {
    if (filter.consultantId && !bill.consultantIds.some((id) => id.toLowerCase() === filter.consultantId!.toLowerCase())) return false;
    if (!term) return true;
    return [bill.invoiceNumber, bill.patientName, bill.patientUhid, bill.reason, bill.requestedByName, bill.cancelledByName].some((value) =>
      value?.toLowerCase().includes(term),
    );
  });
}

export function sumCancelledBills(bills: readonly CancelledBillResponse[]): CancelledBillsTotals {
  return bills.reduce<CancelledBillsTotals>(
    (totals, bill) => ({
      bills: totals.bills + 1,
      netAmount: totals.netAmount + bill.netAmount,
      refundedAmount: totals.refundedAmount + bill.refundedAmount,
    }),
    { bills: 0, netAmount: 0, refundedAmount: 0 },
  );
}

/** Who cancelled the bill as the report shows it — the approver, or a note that approval was
 * switched off and the bill was cancelled at once (ADR-136). */
export function cancelledByLabel(bill: CancelledBillResponse): string {
  if (bill.autoApproved) return `${bill.cancelledByName ?? 'Billing staff'} (approval off)`;
  return bill.cancelledByName ?? 'Super Admin';
}

export interface CancelledBillsExportLabels {
  /** A timestamp as the report shows it, in India time. */
  formatDateTime: (iso: string) => string;
  formatDate: (iso: string | null | undefined) => string;
  doctorLabel: (bill: CancelledBillResponse) => string;
}

/** The report as one section of plain rows, ending in a totals row — for CSV / Excel / PDF. */
export function buildCancelledBillsExportSection(bills: readonly CancelledBillResponse[], labels: CancelledBillsExportLabels): ReportSection {
  const totals = sumCancelledBills(bills);
  return {
    heading: 'Cancelled bills',
    headers: ['Cancelled On', 'Bill No', 'Bill Date', 'Patient', 'UHID', 'Doctor', 'Bill Amount', 'Refunded', 'Reason', 'Requested By', 'Approved By'],
    rows: [
      ...bills.map((bill) => [
        labels.formatDateTime(bill.cancelledAt),
        bill.invoiceNumber,
        labels.formatDate(bill.billedAt),
        bill.patientName,
        bill.patientUhid,
        labels.doctorLabel(bill),
        bill.netAmount,
        bill.refundedAmount,
        bill.reason,
        bill.requestedByName ?? '',
        cancelledByLabel(bill),
      ]),
      [`Total (${totals.bills} bill${totals.bills === 1 ? '' : 's'})`, '', '', '', '', '', totals.netAmount, totals.refundedAmount, '', '', ''],
    ],
  };
}
