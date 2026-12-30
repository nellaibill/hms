import { Fragment, type Ref } from 'react';
import { Link } from 'react-router-dom';
import { formatCurrency, formatShortInvoiceNumber } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatReportDate } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import { consultantLabel } from '../consultantLabel';
import { REPORT_SCROLL_BOX_CLASS } from '../reportScrollBox';
import {
  DEFAULT_PROFIT_LABELS,
  displayedCost,
  displayedGroupCost,
  displayedProfit,
  displayedTotalCost,
  displayedTotalProfit,
  grandAmount,
  profitTableColumnCounts,
  roundToPaise,
  type HiddenProfitColumns,
  type ProfitHeadGroup,
  type ProfitLabels,
  type ProfitReportRow,
  type ProfitTotals,
} from '../profitReport';
import { PatientNameLink } from '@/components/PatientNameLink';
import { OpdTokenBadge } from '@/features/opd/components/OpdTokenBadge';

interface ProfitTableProps {
  rows: ProfitReportRow[];
  /** Column headings for cost/profit — OP Report passes OP_REPORT_PROFIT_LABELS (ADR-124). */
  labels?: ProfitLabels;
  /** Columns to leave out — OP Report drops the ones its filters already fix (ADR-126). */
  hidden?: HiddenProfitColumns;
  /** Show the doctor's share and running cost that make up the cost (the Radiology report, ADR-140). */
  showCostSplit?: boolean;
  /** The Token column after Consultant: each consultation's OPD token (Consultation OP Report, ADR-200). */
  showToken?: boolean;
  /** OP Report puts Discount after the shares (ADR-165): Charge = the shares + the discount. */
  discountLast?: boolean;
  /** OP Report's All Services (ADR-171): every head of the whole report, in order. `rows` (one
   * page of them) then get a heading row where a head starts and its subtotal where it ends. */
  headGroups?: ProfitHeadGroup[];
  /** The Total Amount row under the table, then the Grand Amount (Total Amount − Discount,
   * ADR-202). OP Report passes it on the last page (ADR-171). */
  grandTotal?: { totals: ProfitTotals; lineCount: number };
  /** OP Report (ADR-269): the table scrolls inside its own box, about a screen high, with the
   * column headings pinned at the top. `scrollRef` is that box. */
  scrollable?: boolean;
  scrollRef?: Ref<HTMLDivElement>;
}

/** "—" in the Discount column means none was given; "—" for cost/profit/margin means unknown (Pharmacy, a Laboratory package, or a service
 * never costed) — never rendered as ₹0 or 0%, which would misreport it as confirmed free. */
function formatMaybeCurrency(value: number | null): string {
  return value === null ? '—' : formatCurrency(value);
}

function lineItems(count: number): string {
  return `${count} line item${count === 1 ? '' : 's'}`;
}

export function ProfitTable({
  rows,
  labels = DEFAULT_PROFIT_LABELS,
  hidden = {},
  showCostSplit = false,
  showToken = false,
  discountLast = false,
  headGroups,
  grandTotal,
  scrollable = false,
  scrollRef,
}: ProfitTableProps) {
  const discountHeader = <th className="px-4 py-2.5 text-right">Discount</th>;
  const columns = profitTableColumnCounts(hidden, showCostSplit, showToken);
  const groupOfRow = new Map<string, ProfitHeadGroup>();
  for (const group of headGroups ?? []) for (const row of group.rows) groupOfRow.set(row.id, group);

  // The money cells of a subtotal or the grand total, lined up under the same columns as a line.
  function totalsCells(totals: ProfitTotals, cost: number | null) {
    const discountCell = (
      <td className={`px-4 py-2.5 text-right ${totals.totalDiscount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>
        {totals.totalDiscount > 0 ? `−${formatCurrency(totals.totalDiscount)}` : '—'}
      </td>
    );
    return (
      <>
        <td className={`px-4 py-2.5 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(totals.totalCharge)}</td>
        {!discountLast && discountCell}
        {!hidden.revenue && <td className="px-4 py-2.5 text-right">{formatCurrency(totals.totalRevenue)}</td>}
        {showCostSplit && <td className="px-4 py-2.5 text-right">{formatCurrency(totals.totalDoctorShare)}</td>}
        {showCostSplit && !hidden.runningCost && <td className="px-4 py-2.5 text-right">{formatCurrency(totals.totalRunningCost)}</td>}
        {!hidden.cost && <td className="px-4 py-2.5 text-right">{formatMaybeCurrency(cost)}</td>}
        <td className="px-4 py-2.5 text-right text-success">{formatCurrency(displayedTotalProfit(totals, labels))}</td>
        {discountLast && discountCell}
        {!hidden.margin && <td className="px-4 py-2.5 text-right">{totals.overallMarginPercent === null ? '—' : `${totals.overallMarginPercent}%`}</td>}
      </>
    );
  }

  return (
    <div ref={scrollRef} className={cn('overflow-x-auto rounded-lg border border-border', scrollable && REPORT_SCROLL_BOX_CLASS)}>
      {/* 1250px with every column; each hidden one frees about 100px. */}
      <table className="w-full text-sm" style={{ minWidth: 1250 + (showCostSplit ? 200 : 0) + (showToken ? 80 : 0) - 100 * Object.values(hidden).filter(Boolean).length }}>
        <thead className={cn('bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground', scrollable && 'sticky top-0 z-10')}>
          <tr>
            {!hidden.date && <th className="px-4 py-2.5">Date</th>}
            <th className="px-4 py-2.5">Invoice</th>
            <th className="px-4 py-2.5">Patient</th>
            {!hidden.type && <th className="px-4 py-2.5">Type</th>}
            <th className="px-4 py-2.5">Service</th>
            {!hidden.department && <th className="px-4 py-2.5">Department</th>}
            {!hidden.consultant && <th className="px-4 py-2.5">Consultant</th>}
            {showToken && <th className="px-4 py-2.5 text-center">Token</th>}
            <th className="px-4 py-2.5 text-right">Qty</th>
            <th className="px-4 py-2.5 text-right">Charge</th>
            {!discountLast && discountHeader}
            {!hidden.revenue && <th className="px-4 py-2.5 text-right">Revenue</th>}
            {showCostSplit && <th className="px-4 py-2.5 text-right">Doctor&apos;s share</th>}
            {showCostSplit && !hidden.runningCost && <th className="px-4 py-2.5 text-right">Running cost</th>}
            {!hidden.cost && <th className="px-4 py-2.5 text-right">{labels.cost}</th>}
            <th className="px-4 py-2.5 text-right">{labels.profit}</th>
            {discountLast && discountHeader}
            {!hidden.margin && <th className="px-4 py-2.5 text-right">Margin</th>}
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {rows.map((row, index) => {
            const profit = displayedProfit(row, labels);
            const discountCell = (
              <td className={`px-4 py-3 text-right ${row.discount > 0 ? 'text-foreground' : 'text-muted-foreground'}`}>
                {row.discount > 0 ? `−${formatCurrency(row.discount)}` : '—'}
              </td>
            );
            const group = groupOfRow.get(row.id);
            const startsHead = group !== undefined && (index === 0 || groupOfRow.get(rows[index - 1].id) !== group);
            const endsHead = group !== undefined && group.rows[group.rows.length - 1].id === row.id;
            return (
            <Fragment key={row.id}>
            {startsHead && (
              <tr className="bg-muted/60" data-head={group.billingType}>
                <td colSpan={columns.total} className="px-4 py-2 text-xs font-semibold uppercase tracking-wide text-foreground">
                  {group.label}
                  <span className="ml-2 font-normal normal-case tracking-normal text-muted-foreground">
                    {lineItems(group.rows.length)}
                    {group.rows[0].id !== row.id && ' · continued from the previous page'}
                  </span>
                </td>
              </tr>
            )}
            <tr className="hover:bg-muted/30">
              {!hidden.date && (
                <td className="px-4 py-3 font-mono text-xs text-muted-foreground">{formatReportDate(row.date)}</td>
              )}
              <td className="px-4 py-3">
                <Link
                  to={`/finance/accounts/${row.invoiceId}`}
                  title={row.invoiceNumber}
                  className="font-mono text-base text-blue-900 hover:underline dark:text-blue-200"
                >
                  {row.invoiceNumber ? formatShortInvoiceNumber(row.invoiceNumber) : row.invoiceId}
                </Link>
              </td>
              <td className="px-4 py-3">
                <PatientNameLink patientId={row.patientId} className="font-normal">
                  {row.patientName}
                </PatientNameLink>
              </td>
              {!hidden.type && <td className="px-4 py-3 text-muted-foreground">{row.billingType}</td>}
              <td className="px-4 py-3 text-muted-foreground">{row.serviceLabel}</td>
              {!hidden.department && <td className="px-4 py-3 text-muted-foreground">{resolveRecordLabel('department', row.departmentId)}</td>}
              {!hidden.consultant && <td className="px-4 py-3 text-muted-foreground">{consultantLabel(row.billedConsultantId)}</td>}
              {showToken && (
                <td className="px-4 py-3 text-center">
                  <OpdTokenBadge label={row.tokenLabel} queue={row.tokenQueue} />
                </td>
              )}
              <td className="px-4 py-3 text-right text-muted-foreground">{row.quantity}</td>
              <td className={`px-4 py-3 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(row.charge)}</td>
              {!discountLast && discountCell}
              {!hidden.revenue && <td className="px-4 py-3 text-right font-medium text-foreground">{formatCurrency(row.revenue)}</td>}
              {showCostSplit && <td className="px-4 py-3 text-right text-muted-foreground">{formatMaybeCurrency(row.doctorShare ?? null)}</td>}
              {showCostSplit && !hidden.runningCost && (
                <td className="px-4 py-3 text-right text-muted-foreground">{formatMaybeCurrency(row.runningCost ?? null)}</td>
              )}
              {!hidden.cost && (
                <td className="px-4 py-3 text-right text-muted-foreground">
                  {formatMaybeCurrency(displayedCost(row, labels))}
                  {row.costDiscount > 0 && displayedCost(row, labels) !== null && (
                    // ADR-113: the consultant's share takes the same percentage off as the fee. Worded
                    // so it reads on its own: which share, and how much of which discount (ADR-165).
                    <div
                      className="whitespace-nowrap text-xs"
                      title={`The ${formatCurrency(row.discount)} discount comes off the consultant's share and the hospital's part by the same percentage: ${formatCurrency(row.costDiscount)} from the consultant's ${formatCurrency((row.cost ?? 0) + row.costDiscount)}, ${formatCurrency(roundToPaise(row.discount - row.costDiscount))} from the hospital.`}
                    >
                      {formatCurrency((row.cost ?? 0) + row.costDiscount)} − {formatCurrency(row.costDiscount)} of the {formatCurrency(row.discount)} discount
                    </div>
                  )}
                </td>
              )}
              <td className={`px-4 py-3 text-right font-medium ${profit === null ? 'text-muted-foreground' : profit < 0 ? 'text-destructive' : 'text-success'}`}>
                {formatMaybeCurrency(profit)}
              </td>
              {discountLast && discountCell}
              {!hidden.margin && (
                <td className={`px-4 py-3 text-right ${row.marginPercent === null ? 'text-muted-foreground' : row.marginPercent < 0 ? 'text-destructive' : 'text-success'}`}>
                  {row.marginPercent === null ? '—' : `${row.marginPercent}%`}
                </td>
              )}
            </tr>
            {endsHead && (
              <tr className="bg-muted/30 font-semibold">
                <td colSpan={columns.leading} className="px-4 py-2.5 text-foreground">
                  {group.label} subtotal <span className="font-normal text-muted-foreground">· {lineItems(group.rows.length)}</span>
                </td>
                {totalsCells(group.totals, displayedGroupCost(group, labels))}
              </tr>
            )}
            </Fragment>
            );
          })}
        </tbody>
        {grandTotal && (
          <tfoot>
            <tr className="border-t-2 border-border bg-muted/60 font-bold">
              <td colSpan={columns.leading} className="px-4 py-3 text-foreground">
                Total Amount <span className="font-normal text-muted-foreground">· {lineItems(grandTotal.lineCount)}</span>
              </td>
              {totalsCells(grandTotal.totals, displayedTotalCost(grandTotal.totals, labels))}
            </tr>
            <tr className="border-t border-border bg-muted/60 font-bold">
              <td colSpan={columns.leading} className="px-4 py-3 text-foreground">
                Grand Amount <span className="font-normal text-muted-foreground">· Total Amount − Discount</span>
              </td>
              <td className={`px-4 py-3 text-right ${CHARGE_TEXT_CLASS}`}>{formatCurrency(grandAmount(grandTotal.totals))}</td>
              <td colSpan={columns.total - columns.leading - 1} />
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );
}
