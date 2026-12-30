import { formatDateRangeLabel } from '@/lib/reportDateRange';
import { ExportMenu, type ExportFormatOption } from './ExportMenu';
import { exportReportToCsv, exportReportToExcel, exportReportToPdf, type ReportSection } from '../exportUtils';
import {
  displayedCost,
  displayedGroupCost,
  displayedProfit,
  displayedTotalCost,
  displayedTotalProfit,
  DEFAULT_PROFIT_LABELS,
  grandAmount,
  type HiddenProfitColumns,
  type ProfitHeadGroup,
  type ProfitLabels,
  type ProfitReportRow,
  type ProfitTotals,
} from '../profitReport';
import type { ReportDateRange } from '../types';

interface ProfitExportButtonsProps {
  range: ReportDateRange;
  rows: ProfitReportRow[];
  /** The report's own name, e.g. "OP Report" or "Laboratory Report" — the PDF's title and,
   * lower-cased and hyphenated, the start of every file name. */
  title: string;
  labels?: ProfitLabels;
  /** Leaves the Margin % column out — OP Report doesn't show margin (ADR-126). */
  hideMargin?: boolean;
  /** Columns the screen leaves out. The export drops Type (a sub-report's fixed type, ADR-155),
   * and Revenue, Running cost and Cost as OP Report does (ADR-158); it keeps the rest. */
  hidden?: HiddenProfitColumns;
  /** Adds the doctor's share and running cost columns (Radiology OP Report, ADR-155). */
  showCostSplit?: boolean;
  /** Adds the Token column after Service (Consultation OP Report, ADR-200). */
  showToken?: boolean;
  /** Discount after the shares, as on screen (OP Report, ADR-165). */
  discountLast?: boolean;
  /** OP Report's All Services (ADR-171): the lines head by head, each followed by a subtotal line. */
  headGroups?: ProfitHeadGroup[];
  /** Adds a total line at the end (OP Report, ADR-171). */
  totals?: ProfitTotals;
}

type Cell = string | number;

/** Exports every row matching the current date filter — not just the current page — same
 * "a full report, not a screenshot of one page" reasoning as the Income & Expense report's
 * ExportButtons. "—" (not a blank cell) for an unknown cost/profit/margin, so an exported
 * file can't be misread as a confirmed zero. A subtotal or total line names itself in the first
 * column and leaves the other text columns blank. */
function buildSections(
  rows: ProfitReportRow[],
  labels: ProfitLabels,
  hideMargin: boolean,
  hidden: HiddenProfitColumns,
  showCostSplit: boolean,
  showToken: boolean,
  discountLast: boolean,
  headGroups: ProfitHeadGroup[] | undefined,
  totals: ProfitTotals | undefined,
): ReportSection[] {
  // The Date stays even for a single day — a file is read away from the screen's heading. Type
  // goes when the report fixes it (ADR-155); Revenue and the running cost when the screen drops
  // them (ADR-158).
  const columns: { header: string; cell: (row: ProfitReportRow) => Cell; total?: (sums: ProfitTotals, cost: number | null) => Cell; show: boolean }[] = [
    { header: 'Date', cell: (row) => row.date, show: true },
    { header: 'Invoice', cell: (row) => row.invoiceNumber ?? row.invoiceId, show: true },
    { header: 'Patient', cell: (row) => row.patientName, show: true },
    { header: 'Type', cell: (row) => row.billingType, show: !hidden.type },
    { header: 'Service', cell: (row) => row.serviceLabel, show: true },
    { header: 'Token', cell: (row) => row.tokenLabel ?? '—', show: showToken },
    { header: 'Qty', cell: (row) => row.quantity, show: true },
    { header: 'Charge', cell: (row) => row.charge, total: (sums) => sums.totalCharge, show: true },
    { header: 'Discount', cell: (row) => row.discount, total: (sums) => sums.totalDiscount, show: !discountLast },
    { header: 'Revenue', cell: (row) => row.revenue, total: (sums) => sums.totalRevenue, show: !hidden.revenue },
    { header: "Doctor's share", cell: (row) => row.doctorShare ?? '—', total: (sums) => sums.totalDoctorShare, show: showCostSplit },
    { header: 'Running cost', cell: (row) => row.runningCost ?? '—', total: (sums) => sums.totalRunningCost, show: showCostSplit && !hidden.runningCost },
    { header: labels.cost, cell: (row) => displayedCost(row, labels) ?? '—', total: (_sums, cost) => cost ?? '—', show: !hidden.cost },
    { header: labels.profit, cell: (row) => displayedProfit(row, labels) ?? '—', total: (sums) => displayedTotalProfit(sums, labels), show: true },
    { header: 'Discount', cell: (row) => row.discount, total: (sums) => sums.totalDiscount, show: discountLast },
    {
      header: 'Margin %',
      cell: (row) => (row.marginPercent === null ? '—' : row.marginPercent),
      total: (sums) => (sums.overallMarginPercent === null ? '—' : sums.overallMarginPercent),
      show: !hideMargin,
    },
  ];
  const shown = columns.filter((column) => column.show);
  const lineOf = (row: ProfitReportRow) => shown.map((column) => column.cell(row));
  const totalLineOf = (label: string, sums: ProfitTotals, cost: number | null) =>
    shown.map((column, index) => (index === 0 ? label : column.total ? column.total(sums, cost) : ''));

  const lines: Cell[][] = headGroups
    ? headGroups.flatMap((group) => [...group.rows.map(lineOf), totalLineOf(`${group.label} subtotal`, group.totals, displayedGroupCost(group, labels))])
    : rows.map(lineOf);
  if (totals) {
    lines.push(totalLineOf('Total Amount', totals, displayedTotalCost(totals, labels)));
    // ADR-202: the Total Amount less the discount, under the Charge column.
    lines.push(shown.map((column, index) => (index === 0 ? 'Grand Amount (Total Amount - Discount)' : column.header === 'Charge' ? grandAmount(totals) : '')));
  }

  return [
    {
      heading: 'Billed Services',
      headers: shown.map((column) => column.header),
      rows: lines,
    },
  ];
}

export function ProfitExportButtons({
  range,
  rows,
  title,
  labels = DEFAULT_PROFIT_LABELS,
  hideMargin = false,
  hidden = {},
  showCostSplit = false,
  showToken = false,
  discountLast = false,
  headGroups,
  totals,
}: ProfitExportButtonsProps) {
  const filenameBase = `${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}_${range.from}_to_${range.to}`;

  async function handleExport(format: ExportFormatOption) {
    const sections = buildSections(rows, labels, hideMargin, hidden, showCostSplit, showToken, discountLast, headGroups, totals);
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else exportReportToPdf(`${filenameBase}.pdf`, `${title} (${formatDateRangeLabel(range.from, range.to)})`, sections);
  }

  return <ExportMenu onExport={handleExport} />;
}
