import { branding } from '@/config/branding';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { REPORT_PRINT_STYLE } from '@/features/branding/reportPrintStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { formatCurrency, formatShortInvoiceNumber } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatDateRangeLabel, formatReportDate } from '@/lib/reportDateRange';
import {
  displayedTotalCost,
  displayedCost,
  displayedProfit,
  displayedTotalProfit,
  displayedUnknownRevenue,
  displayedGroupCost,
  DEFAULT_PROFIT_LABELS,
  grandAmount,
  profitTableColumnCounts,
  sortRowsByInvoiceAscending,
  type HiddenProfitColumns,
  type ProfitHeadGroup,
  type ProfitLabels,
  type ProfitReportRow,
  type ProfitTotals,
} from '../profitReport';
import { consultantLabel } from '../consultantLabel';
import type { ReportDateRange } from '../types';
import { serverNow } from '@/lib/hospitalTime';

interface ProfitReportPrintProps {
  title: string;
  range: ReportDateRange;
  /** Human-readable filters in force, e.g. "Department: Orthopaedics" — printed under the title. */
  filterSummary: string[];
  /** Every row matching the filters, not just the page on screen. */
  rows: ProfitReportRow[];
  totals: ProfitTotals;
  labels?: ProfitLabels;
  /** Columns to leave out, as on screen (ADR-126). OP Report's consultant cost printout also
   * leaves out Charge and Hospital Cost (ADR-226, consultantCostPrintColumns). */
  hidden?: HiddenProfitColumns;
  /** The doctor's share and running cost columns, as on screen (Radiology OP Report, ADR-155). */
  showCostSplit?: boolean;
  /** The Token column, as on screen (Consultation OP Report, ADR-200). */
  showToken?: boolean;
  /** Discount after the shares, as on screen (OP Report, ADR-165). */
  discountLast?: boolean;
  /** OP Report's All Services (ADR-171): the lines head by head, each with a heading and a
   * subtotal, in place of `rows`' own order. */
  headGroups?: ProfitHeadGroup[];
}

function money(value: number | null): string {
  return value === null ? '—' : formatCurrency(value);
}

/**
 * The printed profit report (ADR-124): hospital name, report title, date range and filters,
 * the summary figures, then every billed line with a totals row. The lines print oldest bill
 * first, in invoice number order (within each head on All Services), with a serial number (S.No.)
 * running straight through the printout; the screen keeps latest first (ADR-165). Hidden on screen and shown
 * alone once printing starts (index.css's `.print-target` rule), the same convention as
 * PatientReportsPage. Paper size and orientation come from Theme & Branding → Print's
 * "Reports" setting via PrintPageStyle; the full 14 columns read best on landscape. Dates read
 * "06 Nov 2026", and columns the filters already fix are left out, as on screen (ADR-126).
 */
export function ProfitReportPrint({
  title,
  range,
  filterSummary,
  rows,
  totals,
  labels = DEFAULT_PROFIT_LABELS,
  hidden = {},
  showCostSplit = false,
  showToken = false,
  discountLast = false,
  headGroups,
}: ProfitReportPrintProps) {
  const discountHeader = <th className="py-1 pr-2 text-right font-semibold">Discount</th>;
  // The money cells of a head's subtotal or the grand total, under the same columns as a line.
  function totalsCells(sums: ProfitTotals, cost: number | null) {
    const discountCell = <td className="py-1.5 pr-2 text-right whitespace-nowrap">{sums.totalDiscount > 0 ? `−${formatCurrency(sums.totalDiscount)}` : '—'}</td>;
    return (
      <>
        {!hidden.charge && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(sums.totalCharge)}</td>}
        {!discountLast && discountCell}
        {!hidden.revenue && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(sums.totalRevenue)}</td>}
        {showCostSplit && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(sums.totalDoctorShare)}</td>}
        {showCostSplit && !hidden.runningCost && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(sums.totalRunningCost)}</td>}
        {!hidden.cost && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{money(cost)}</td>}
        {!hidden.profit && <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(displayedTotalProfit(sums, labels))}</td>}
        {discountLast && discountCell}
        {!hidden.margin && <td className="py-1.5 text-right">{sums.overallMarginPercent === null ? '—' : `${sums.overallMarginPercent}%`}</td>}
      </>
    );
  }
  const { data: brandingConfig } = useBrandingQuery();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;
  // The same cards as ProfitSummaryCards, less the hidden ones (ADR-126/158).
  const summaryCells = (
    [
      // OP Report (ADR-165): Total Charge first, the discount last, as on screen.
      ['Total Charge', formatCurrency(totals.totalCharge), discountLast && !hidden.charge],
      ['Total Revenue', formatCurrency(totals.totalRevenue), !hidden.revenue],
      ['Total Discount', formatCurrency(totals.totalDiscount), !discountLast],
      [`Total ${labels.cost}`, formatCurrency(displayedTotalCost(totals, labels)), !hidden.cost],
      ["Total Doctor's share", formatCurrency(totals.totalDoctorShare), Boolean(hidden.cost && showCostSplit)],
      [`Total ${labels.profit}`, formatCurrency(displayedTotalProfit(totals, labels)), !hidden.profit],
      ['Margin', totals.overallMarginPercent === null ? '—' : `${totals.overallMarginPercent}%`, !hidden.margin],
      ['Total Discount', formatCurrency(totals.totalDiscount), discountLast],
    ] as const
  ).filter(([, , shown]) => shown);
  // Columns before Charge that the totals row spans: S.No., Date, Invoice, Patient, Type,
  // Service, Department, Consultant, Qty — less whichever are hidden. S.No. is print-only, so it
  // is added to the screen table's counts.
  const columnCounts = profitTableColumnCounts(hidden, showCostSplit, showToken);
  const leadingColumns = columnCounts.leading + 1;
  const allColumns = columnCounts.total + 1;

  // Oldest bill first by invoice number, each head on its own (All Services), and the lines
  // numbered 1, 2, 3… straight through the printout, so the last S.No. matches the line count.
  const printGroups = headGroups?.map((group) => ({ ...group, rows: sortRowsByInvoiceAscending(group.rows) }));
  const printRows = printGroups ? printGroups.flatMap((group) => group.rows) : sortRowsByInvoiceAscending(rows);
  const serialNumbers = new Map(printRows.map((row, index) => [row.id, index + 1]));

  function renderRow(row: ProfitReportRow) {
    const discountCell = <td className="py-1 pr-2 text-right whitespace-nowrap">{row.discount > 0 ? `−${formatCurrency(row.discount)}` : '—'}</td>;
    return (
      <tr key={row.id} className="break-inside-avoid border-b border-gray-300 align-top">
        <td className="py-1 pr-2 text-right">{serialNumbers.get(row.id)}</td>
        {!hidden.date && <td className="py-1 pr-2 whitespace-nowrap">{formatReportDate(row.date)}</td>}
        <td className="py-1 pr-2 whitespace-nowrap">{row.invoiceNumber ? formatShortInvoiceNumber(row.invoiceNumber) : row.invoiceId}</td>
        <td className="py-1 pr-2">{row.patientName}</td>
        {!hidden.type && <td className="py-1 pr-2">{row.billingType}</td>}
        <td className="py-1 pr-2">{row.serviceLabel}</td>
        {!hidden.department && <td className="py-1 pr-2">{resolveRecordLabel('department', row.departmentId)}</td>}
        {!hidden.consultant && <td className="py-1 pr-2">{consultantLabel(row.billedConsultantId)}</td>}
        {showToken && <td className="py-1 pr-2 whitespace-nowrap">{row.tokenLabel ?? '—'}</td>}
        <td className="py-1 pr-2 text-right">{row.quantity}</td>
        {!hidden.charge && <td className="py-1 pr-2 text-right whitespace-nowrap">{formatCurrency(row.charge)}</td>}
        {!discountLast && discountCell}
        {!hidden.revenue && <td className="py-1 pr-2 text-right whitespace-nowrap">{formatCurrency(row.revenue)}</td>}
        {showCostSplit && <td className="py-1 pr-2 text-right whitespace-nowrap">{money(row.doctorShare ?? null)}</td>}
        {showCostSplit && !hidden.runningCost && <td className="py-1 pr-2 text-right whitespace-nowrap">{money(row.runningCost ?? null)}</td>}
        {!hidden.cost && <td className="py-1 pr-2 text-right whitespace-nowrap">{money(displayedCost(row, labels))}</td>}
        {!hidden.profit && <td className="py-1 pr-2 text-right whitespace-nowrap">{money(displayedProfit(row, labels))}</td>}
        {discountLast && discountCell}
        {!hidden.margin && <td className="py-1 text-right">{row.marginPercent === null ? '—' : `${row.marginPercent}%`}</td>}
      </tr>
    );
  }

  return (
    <div className="print-target hidden bg-white p-6 text-black print:block" style={REPORT_PRINT_STYLE}>
      <PrintPageStyle document="report" />
      <div className="flex flex-col items-center gap-1 border-b-2 border-black pb-3 text-center">
        <span className="text-2xl font-bold tracking-tight">{hospitalName}</span>
        <span className="text-sm font-semibold">{title}</span>
      </div>

      <div className="mt-3 flex items-start justify-between gap-6 text-sm">
        <span>
          {formatDateRangeLabel(range.from, range.to)}
          {filterSummary.length > 0 ? ` · ${filterSummary.join(' · ')}` : ''}
        </span>
        <span className="whitespace-nowrap text-gray-600">Printed {serverNow().toLocaleString('en-IN')}</span>
      </div>

      <div className="mt-3 grid border border-black text-sm" style={{ gridTemplateColumns: `repeat(${summaryCells.length}, minmax(0, 1fr))` }}>
        {summaryCells.map(([label, value]) => (
          <div key={label} className="flex flex-col gap-0.5 border-r border-black px-2 py-1.5 last:border-r-0">
            <span className="text-xs text-gray-600">{label}</span>
            <span className="font-semibold">{value}</span>
          </div>
        ))}
      </div>
      {/* About the Hospital Cost, so not on the consultant cost printout (ADR-226). */}
      {!hidden.profit && displayedUnknownRevenue(totals, labels) > 0 && (
        <p className="mt-1 text-xs text-gray-600">{formatCurrency(displayedUnknownRevenue(totals, labels))} billed has no cost data yet and isn't reflected in the figures above.</p>
      )}

      <table className="mt-3 w-full border-collapse text-[11px]">
        <thead>
          <tr className="border-y-2 border-black text-left">
            <th className="py-1 pr-2 text-right font-semibold">S.No.</th>
            {!hidden.date && <th className="py-1 pr-2 font-semibold">Date</th>}
            <th className="py-1 pr-2 font-semibold">Invoice</th>
            <th className="py-1 pr-2 font-semibold">Patient</th>
            {!hidden.type && <th className="py-1 pr-2 font-semibold">Type</th>}
            <th className="py-1 pr-2 font-semibold">Service</th>
            {!hidden.department && <th className="py-1 pr-2 font-semibold">Department</th>}
            {!hidden.consultant && <th className="py-1 pr-2 font-semibold">Consultant</th>}
            {showToken && <th className="py-1 pr-2 font-semibold">Token</th>}
            <th className="py-1 pr-2 text-right font-semibold">Qty</th>
            {!hidden.charge && <th className="py-1 pr-2 text-right font-semibold">Charge</th>}
            {!discountLast && discountHeader}
            {!hidden.revenue && <th className="py-1 pr-2 text-right font-semibold">Revenue</th>}
            {showCostSplit && <th className="py-1 pr-2 text-right font-semibold">Doctor&apos;s share</th>}
            {showCostSplit && !hidden.runningCost && <th className="py-1 pr-2 text-right font-semibold">Running cost</th>}
            {!hidden.cost && <th className="py-1 pr-2 text-right font-semibold">{labels.cost}</th>}
            {!hidden.profit && <th className="py-1 pr-2 text-right font-semibold">{labels.profit}</th>}
            {discountLast && discountHeader}
            {!hidden.margin && <th className="py-1 text-right font-semibold">Margin</th>}
          </tr>
        </thead>
        {printGroups ? (
          printGroups.map((group) => (
            <tbody key={group.billingType}>
              <tr className="break-after-avoid border-b border-black">
                <td className="pt-2.5 pb-1 text-xs font-bold uppercase tracking-wide" colSpan={allColumns}>
                  {group.label} <span className="font-normal normal-case tracking-normal">· {group.rows.length} line item{group.rows.length === 1 ? '' : 's'}</span>
                </td>
              </tr>
              {group.rows.map(renderRow)}
              <tr className="break-inside-avoid border-b border-black font-semibold">
                <td className="py-1.5 pr-2" colSpan={leadingColumns}>
                  {group.label} subtotal
                </td>
                {totalsCells(group.totals, displayedGroupCost(group, labels))}
              </tr>
            </tbody>
          ))
        ) : (
          <tbody>{printRows.map(renderRow)}</tbody>
        )}
        <tfoot>
          <tr className="border-y-2 border-black font-bold">
            <td className="py-1.5 pr-2" colSpan={leadingColumns}>
              {hidden.charge ? 'Total' : 'Total Amount'} · {rows.length} line item{rows.length === 1 ? '' : 's'}
            </td>
            {totalsCells(totals, displayedTotalCost(totals, labels))}
          </tr>
          {/* ADR-202: what the patients were billed after discounts. It's the charge less the
              discount, so the consultant cost printout (ADR-226) leaves it out with the Charge. */}
          {!hidden.charge && (
            <tr className="border-b-2 border-black font-bold">
              <td className="py-1.5 pr-2" colSpan={leadingColumns}>
                Grand Amount · Total Amount − Discount
              </td>
              <td className="py-1.5 pr-2 text-right whitespace-nowrap">{formatCurrency(grandAmount(totals))}</td>
              <td colSpan={allColumns - leadingColumns - 1} />
            </tr>
          )}
        </tfoot>
      </table>
    </div>
  );
}
