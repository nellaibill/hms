import { formatDateRangeLabel } from '@/lib/reportDateRange';
import { ExportMenu, type ExportFormatOption } from './ExportMenu';
import { exportReportToCsv, exportReportToExcel, exportReportToPdf, type ReportSection } from '../exportUtils';
import { displayedCost, displayedProfit, DEFAULT_PROFIT_LABELS, type HiddenProfitColumns, type ProfitLabels, type ProfitReportRow } from '../profitReport';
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
  /** Discount after the shares, as on screen (OP Report, ADR-165). */
  discountLast?: boolean;
}

/** Exports every row matching the current date filter — not just the current page — same
 * "a full report, not a screenshot of one page" reasoning as the Income & Expense report's
 * ExportButtons. "—" (not a blank cell) for an unknown cost/profit/margin, so an exported
 * file can't be misread as a confirmed zero. */
function buildSections(
  rows: ProfitReportRow[],
  labels: ProfitLabels,
  hideMargin: boolean,
  hidden: HiddenProfitColumns,
  showCostSplit: boolean,
  discountLast: boolean,
): ReportSection[] {
  // The Date stays even for a single day — a file is read away from the screen's heading. Type
  // goes when the report fixes it (ADR-155); Revenue and the running cost when the screen drops
  // them (ADR-158).
  const columns: { header: string; cell: (row: ProfitReportRow) => string | number; show: boolean }[] = [
    { header: 'Date', cell: (row) => row.date, show: true },
    { header: 'Invoice', cell: (row) => row.invoiceNumber ?? row.invoiceId, show: true },
    { header: 'Patient', cell: (row) => row.patientName, show: true },
    { header: 'Type', cell: (row) => row.billingType, show: !hidden.type },
    { header: 'Service', cell: (row) => row.serviceLabel, show: true },
    { header: 'Qty', cell: (row) => row.quantity, show: true },
    { header: 'Charge', cell: (row) => row.charge, show: true },
    { header: 'Discount', cell: (row) => row.discount, show: !discountLast },
    { header: 'Revenue', cell: (row) => row.revenue, show: !hidden.revenue },
    { header: "Doctor's share", cell: (row) => row.doctorShare ?? '—', show: showCostSplit },
    { header: 'Running cost', cell: (row) => row.runningCost ?? '—', show: showCostSplit && !hidden.runningCost },
    { header: labels.cost, cell: (row) => displayedCost(row, labels) ?? '—', show: !hidden.cost },
    { header: labels.profit, cell: (row) => displayedProfit(row, labels) ?? '—', show: true },
    { header: 'Discount', cell: (row) => row.discount, show: discountLast },
    { header: 'Margin %', cell: (row) => (row.marginPercent === null ? '—' : row.marginPercent), show: !hideMargin },
  ];
  const shown = columns.filter((column) => column.show);
  return [
    {
      heading: 'Billed Services',
      headers: shown.map((column) => column.header),
      rows: rows.map((row) => shown.map((column) => column.cell(row))),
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
  discountLast = false,
}: ProfitExportButtonsProps) {
  const filenameBase = `${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}_${range.from}_to_${range.to}`;

  async function handleExport(format: ExportFormatOption) {
    const sections = buildSections(rows, labels, hideMargin, hidden, showCostSplit, discountLast);
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else exportReportToPdf(`${filenameBase}.pdf`, `${title} (${formatDateRangeLabel(range.from, range.to)})`, sections);
  }

  return <ExportMenu onExport={handleExport} />;
}
