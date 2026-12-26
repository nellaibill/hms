import { ArrowDown, ArrowUp, ArrowUpDown, ChevronRight, Loader2 } from 'lucide-react';
import { Fragment, useState, type Ref } from 'react';
import { Link } from 'react-router-dom';
import { PatientNameLink } from '@/components/PatientNameLink';
import { formatCurrency, formatShortInvoiceNumber } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatReportDate, formatReportDateTime } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import type { BillSort, BillSortColumn, LabBillGroup } from '../labBillGroups';
import { REPORT_SCROLL_BOX_CLASS } from '../reportScrollBox';
import {
  displayedProfit,
  displayedTotalProfit,
  grandAmount,
  type HiddenProfitColumns,
  type ProfitLabels,
  type ProfitTotals,
} from '../profitReport';

interface LabBillGroupTableProps {
  /** One page of bills. */
  bills: LabBillGroup[];
  labels: ProfitLabels;
  hidden: HiddenProfitColumns;
  /** The Total Amount and Grand Amount rows under the table, on the last page — as ProfitTable. */
  grandTotal?: { totals: ProfitTotals; lineCount: number };
  /** ADR-270: each bill's lab report time (when results were last saved on its lab order), by
   * bill id, shown as Report Generation Time next to Consultant. A bill not in it shows "—". */
  reportTimes?: ReadonlyMap<string, string>;
  /** ADR-274: the order the bills are in. The page sorts, as a sort covers every page of bills. */
  sort: BillSort;
  /** The report times a sort by Report Generation Time needs are still loading. */
  isSortLoading?: boolean;
  onSortClick: (column: BillSortColumn) => void;
  /** Scrolls inside its own box with the headings pinned, as ProfitTable's (ADR-269). */
  scrollable?: boolean;
  scrollRef?: Ref<HTMLDivElement>;
}

function testCount(count: number): string {
  return `${count} test${count === 1 ? '' : 's'}`;
}

/** "26 Dec 2026, 6:57 pm", the time dropping under the date when the table is short of room. */
function ReportTime({ iso }: { iso: string | undefined }) {
  const [date, time] = formatReportDateTime(iso).split(', ');
  if (!time) return <>—</>;
  return (
    <>
      <span className="whitespace-nowrap">{date},</span> <span className="whitespace-nowrap">{time}</span>
    </>
  );
}

const SORT_TITLES = {
  billed: {
    none: 'Click to sort: earliest bill first.',
    asc: 'Earliest bill first. Click for latest first.',
    desc: 'Latest bill first. Click for earliest first.',
  },
  report: {
    none: 'Click to sort: earliest report first.',
    asc: 'Earliest report first. Click for latest first.',
    desc: 'Latest report first. Click to go back to the latest bills first.',
  },
};

interface SortHeadingProps {
  label: string;
  column: BillSortColumn;
  sort: BillSort;
  isSorting?: boolean;
  onSortClick: (column: BillSortColumn) => void;
}

/** A column heading that sorts the bills when clicked, with an arrow for the order they are in. */
function SortHeading({ label, column, sort, isSorting = false, onSortClick }: SortHeadingProps) {
  const direction = sort.by === column ? sort.direction : undefined;
  const Icon = isSorting ? Loader2 : direction === 'asc' ? ArrowUp : direction === 'desc' ? ArrowDown : ArrowUpDown;
  return (
    <th className="px-4 py-2.5" aria-sort={direction && (direction === 'asc' ? 'ascending' : 'descending')}>
      <button
        type="button"
        className="inline-flex items-center gap-1 rounded-sm text-left uppercase tracking-wide hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        title={SORT_TITLES[column][direction ?? 'none']}
        aria-busy={isSorting}
        onClick={() => onSortClick(column)}
      >
        {label}
        <Icon className={cn('h-3.5 w-3.5 shrink-0', isSorting ? 'animate-spin' : !direction && 'opacity-60')} aria-hidden />
      </button>
    </th>
  );
}

function discountText(discount: number): string {
  return discount > 0 ? `−${formatCurrency(discount)}` : '—';
}

/**
 * The Lab OP Report's table (ADR-231): one row per bill instead of one per test. The row shows the
 * patient with the bill's number of tests, the consultant, and the bill's total charge, hospital
 * cost and discount; clicking it opens the bill's tests underneath, each with its own figures.
 * Same columns as the other sub-reports, less Service, which moves into the opened rows, plus two
 * after Consultant whose headings sort the bills (ADR-274): Report Billing Time, when the bill was
 * made, and Report Generation Time (ADR-270), when the lab saved the bill's results.
 */
export function LabBillGroupTable({
  bills,
  labels,
  hidden,
  reportTimes,
  sort,
  isSortLoading,
  onSortClick,
  grandTotal,
  scrollable = false,
  scrollRef,
}: LabBillGroupTableProps) {
  const [openBills, setOpenBills] = useState<Set<string>>(new Set());
  const toggle = (invoiceId: string) =>
    setOpenBills((current) => {
      const next = new Set(current);
      if (next.has(invoiceId)) next.delete(invoiceId);
      else next.add(invoiceId);
      return next;
    });

  // Date, Invoice, Patient, Consultant, the two report times, Qty come before the money columns.
  const leadingColumns = (hidden.date ? 0 : 1) + 2 + (hidden.consultant ? 0 : 1) + 2 + 1;

  return (
    <div ref={scrollRef} className={cn('overflow-x-auto rounded-lg border border-border', scrollable && REPORT_SCROLL_BOX_CLASS)}>
      <table className="w-full text-sm" style={{ minWidth: 900 }}>
        <thead className={cn('bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground', scrollable && 'sticky top-0 z-10')}>
          <tr>
            {!hidden.date && <th className="px-4 py-2.5">Date</th>}
            <th className="px-4 py-2.5">Invoice</th>
            <th className="px-4 py-2.5">Patient</th>
            {!hidden.consultant && <th className="px-4 py-2.5">Consultant</th>}
            <SortHeading label="Report Billing Time" column="billed" sort={sort} onSortClick={onSortClick} />
            <SortHeading label="Report Generation Time" column="report" sort={sort} isSorting={isSortLoading} onSortClick={onSortClick} />
            <th className="px-4 py-2.5 text-right">Qty</th>
            <th className="px-4 py-2.5 text-right">Charge</th>
            <th className="px-4 py-2.5 text-right">{labels.profit}</th>
            <th className="px-4 py-2.5 text-right">Discount</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {bills.map((bill) => {
            const first = bill.rows[0];
            const isOpen = openBills.has(bill.invoiceId);
            const consultantNames = [...new Set(bill.rows.map((row) => resolveRecordLabel('consultant', row.billedConsultantId)))];
            const quantity = bill.rows.reduce((sum, row) => sum + row.quantity, 0);
            return (
              <Fragment key={bill.invoiceId}>
                <tr className="cursor-pointer hover:bg-muted/30" onClick={() => toggle(bill.invoiceId)} aria-expanded={isOpen}>
                  {!hidden.date && (
                    <td className="px-4 py-3 font-mono text-xs text-muted-foreground">
                      <span className="inline-flex items-center gap-2">
                        <ChevronRight className={cn('h-4 w-4 shrink-0 transition-transform', isOpen && 'rotate-90')} />
                        {formatReportDate(first.date)}
                      </span>
                    </td>
                  )}
                  <td className="px-4 py-3">
                    <span className="inline-flex items-center gap-2">
                      {hidden.date && <ChevronRight className={cn('h-4 w-4 shrink-0 text-muted-foreground transition-transform', isOpen && 'rotate-90')} />}
                      <Link
                        to={`/finance/accounts/${bill.invoiceId}`}
                        title={first.invoiceNumber}
                        onClick={(event) => event.stopPropagation()}
                        className="font-mono text-base text-blue-900 hover:underline dark:text-blue-200"
                      >
                        {first.invoiceNumber ? formatShortInvoiceNumber(first.invoiceNumber) : bill.invoiceId}
                      </Link>
                    </span>
                  </td>
                  <td className="px-4 py-3">
                    <span onClick={(event) => event.stopPropagation()}>
                      <PatientNameLink patientId={first.patientId} className="font-normal">
                        {first.patientName}
                      </PatientNameLink>
                    </span>
                    <span className="ml-1 text-muted-foreground">({testCount(bill.rows.length)})</span>
                  </td>
                  {!hidden.consultant && <td className="px-4 py-3 text-muted-foreground">{consultantNames.join(', ')}</td>}
                  <td className="px-4 py-3 text-muted-foreground">
                    <ReportTime iso={first.createdAt} />
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">
                    <ReportTime iso={reportTimes?.get(bill.invoiceId)} />
                  </td>
                  <td className="px-4 py-3 text-right text-muted-foreground">{quantity}</td>
                  <td className={`px-4 py-3 text-right font-medium ${CHARGE_TEXT_CLASS}`}>{formatCurrency(bill.totals.totalCharge)}</td>
                  <td className="px-4 py-3 text-right font-medium text-success">{formatCurrency(displayedTotalProfit(bill.totals, labels))}</td>
                  <td className={`px-4 py-3 text-right ${bill.totals.totalDiscount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>
                    {discountText(bill.totals.totalDiscount)}
                  </td>
                </tr>
                {isOpen &&
                  bill.rows.map((row) => {
                    const profit = displayedProfit(row, labels);
                    return (
                      <tr key={row.id} className="bg-muted/20 text-xs">
                        <td colSpan={(hidden.date ? 0 : 1) + 1} />
                        <td className="py-2 pl-8 pr-4 text-muted-foreground">{row.serviceLabel}</td>
                        {!hidden.consultant && <td className="px-4 py-2 text-muted-foreground">{resolveRecordLabel('consultant', row.billedConsultantId)}</td>}
                        <td colSpan={2} />
                        <td className="px-4 py-2 text-right text-muted-foreground">{row.quantity}</td>
                        <td className={`px-4 py-2 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(row.charge)}</td>
                        <td className={`px-4 py-2 text-right ${profit === null ? 'text-muted-foreground' : profit < 0 ? 'text-destructive' : 'text-success'}`}>
                          {profit === null ? '—' : formatCurrency(profit)}
                        </td>
                        <td className={`px-4 py-2 text-right ${row.discount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>{discountText(row.discount)}</td>
                      </tr>
                    );
                  })}
              </Fragment>
            );
          })}
        </tbody>
        {grandTotal && (
          <tfoot>
            <tr className="border-t-2 border-border bg-muted/60 font-bold">
              <td colSpan={leadingColumns} className="px-4 py-3 text-foreground">
                Total Amount{' '}
                <span className="font-normal text-muted-foreground">
                  · {grandTotal.lineCount} line item{grandTotal.lineCount === 1 ? '' : 's'}
                </span>
              </td>
              <td className={`px-4 py-3 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(grandTotal.totals.totalCharge)}</td>
              <td className="px-4 py-3 text-right text-success">{formatCurrency(displayedTotalProfit(grandTotal.totals, labels))}</td>
              <td className={`px-4 py-3 text-right ${grandTotal.totals.totalDiscount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>
                {discountText(grandTotal.totals.totalDiscount)}
              </td>
            </tr>
            <tr className="border-t border-border bg-muted/60 font-bold">
              <td colSpan={leadingColumns} className="px-4 py-3 text-foreground">
                Grand Amount <span className="font-normal text-muted-foreground">· Total Amount − Discount</span>
              </td>
              <td className={`px-4 py-3 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(grandAmount(grandTotal.totals))}</td>
              <td colSpan={2} />
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );
}
