import { formatDateRangeLabel } from '@/lib/reportDateRange';
import { resolveRecordLabel } from '@/features/masters';
import {
  exportReportToCsv,
  exportReportToExcel,
  exportReportToPdf,
  type ReportSection,
} from '../exportUtils';
import type { ProfitReportRow } from '../profitReport';
import {
  lineProfitSplit,
  profitPercent,
  type ProfitFigures,
  type ProfitGroup,
} from '../profitView';
import type { ReportDateRange } from '../types';
import { ExportMenu, type ExportFormatOption } from './ExportMenu';
import type { ProfitViewHidden } from './ProfitViewTables';

interface ProfitViewExportButtonsProps {
  range: ReportDateRange;
  /** Print and export title, e.g. "Profit Report" or "Lab Profit Report". */
  title: string;
  groupLabel: string;
  groups: ProfitGroup[];
  total: ProfitFigures;
  /** Every line matching the filters, not just the page on screen. */
  rows: ProfitReportRow[];
  hidden: ProfitViewHidden;
}

/** The figures a group or total exports, in the screen's order (ADR-163). "—" (not a blank cell)
 * where nothing is costed, so a file can't be misread as a confirmed zero. */
function figureCells(figures: ProfitFigures): (string | number)[] {
  const costed = !(figures.notCostedRevenue > 0 && figures.notCostedRevenue >= figures.revenue);
  const percent = profitPercent(figures);
  return [
    figures.lines,
    figures.charge,
    figures.discount,
    costed ? figures.hospitalShare : '—',
    costed ? figures.runningCost : '—',
    costed ? figures.profit : '—',
    percent === null ? '—' : percent,
  ];
}

const MONEY_HEADERS = [
  'Lines',
  'Charge',
  'Discount',
  'Hospital share',
  'Running cost',
  'Profit',
  'Profit %',
];

function buildSections({
  groupLabel,
  groups,
  total,
  rows,
  hidden,
}: Omit<ProfitViewExportButtonsProps, 'range' | 'title'>): ReportSection[] {
  // The Date stays even for a single day — a file is read away from the screen's heading. Type and
  // Consultant go when the screen drops them.
  const lineColumns: {
    header: string;
    cell: (row: ProfitReportRow) => string | number;
    show: boolean;
  }[] = [
    { header: 'Date', cell: (row) => row.date, show: true },
    { header: 'Invoice', cell: (row) => row.invoiceNumber ?? row.invoiceId, show: true },
    { header: 'Patient', cell: (row) => row.patientName, show: true },
    { header: 'Type', cell: (row) => row.billingType, show: !hidden.type },
    { header: 'Service', cell: (row) => row.serviceLabel, show: true },
    {
      header: 'Consultant',
      cell: (row) => resolveRecordLabel('consultant', row.billedConsultantId),
      show: !hidden.consultant,
    },
    { header: 'Qty', cell: (row) => row.quantity, show: true },
    { header: 'Charge', cell: (row) => row.charge, show: true },
    { header: 'Discount', cell: (row) => row.discount, show: true },
    {
      header: 'Hospital share',
      cell: (row) => lineProfitSplit(row)?.hospitalShare ?? '—',
      show: true,
    },
    { header: 'Running cost', cell: (row) => lineProfitSplit(row)?.runningCost ?? '—', show: true },
    { header: 'Profit', cell: (row) => lineProfitSplit(row)?.profit ?? '—', show: true },
    {
      header: 'Profit %',
      cell: (row) => (row.marginPercent === null ? '—' : row.marginPercent),
      show: true,
    },
  ];
  const shown = lineColumns.filter((column) => column.show);
  return [
    {
      heading: `By ${groupLabel.toLowerCase()}`,
      headers: [groupLabel, ...MONEY_HEADERS],
      rows: [
        ...groups.map((group) => [group.label, ...figureCells(group.figures)]),
        ['Total', ...figureCells(total)],
      ],
    },
    {
      heading: 'Billed Services',
      headers: shown.map((column) => column.header),
      rows: rows.map((row) => shown.map((column) => column.cell(row))),
    },
  ];
}

export function ProfitViewExportButtons({ range, title, ...data }: ProfitViewExportButtonsProps) {
  const filenameBase = `${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}_${range.from}_to_${range.to}`;

  async function handleExport(format: ExportFormatOption) {
    const sections = buildSections(data);
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else
      exportReportToPdf(
        `${filenameBase}.pdf`,
        `${title} (${formatDateRangeLabel(range.from, range.to)})`,
        sections,
      );
  }

  return <ExportMenu onExport={handleExport} />;
}
