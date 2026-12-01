import { formatDateRangeLabel, formatReportDate } from '@/lib/reportDateRange';
import { consultantLabel } from '../consultantLabel';
import { profitPercent, type DayWiseProfit, type ProfitFigures } from '../dayWiseProfit';
import { exportReportToCsv, exportReportToExcel, exportReportToPdf, type ReportSection } from '../exportUtils';
import type { ReportDateRange } from '../types';
import { ExportMenu, type ExportFormatOption } from './ExportMenu';

interface DayWiseProfitExportButtonsProps {
  range: ReportDateRange;
  report: DayWiseProfit;
  title: string;
  /** As on screen (DayWiseProfitTable): the share column's heading, or null to leave it out. */
  shareLabel?: string | null;
  /** "Charge head", or "Service" on a sub-report (ADR-160). */
  groupLabel?: string;
  /** False when the report has no consultant level (Injection). */
  showConsultants?: boolean;
}

interface ExportLayout {
  showShare: boolean;
  shareLabel: string;
  groupLabel: string;
  showConsultants: boolean;
}

// No Revenue or Running cost, as on screen (ADR-158).
function figureHeaders({ showShare, shareLabel }: ExportLayout): string[] {
  return ['Lines', 'Amount', 'Discount', 'Not costed', ...(showShare ? [shareLabel] : []), 'Hospital profit', 'Profit %'];
}

function figureCells(figures: ProfitFigures, { showShare }: ExportLayout): (string | number)[] {
  const percent = profitPercent(figures);
  return [
    figures.lines,
    figures.charge,
    figures.discount,
    figures.notCostedRevenue,
    ...(showShare ? [figures.consultantShare] : []),
    figures.hospitalProfit,
    percent === null ? '—' : percent,
  ];
}

/** The tree flattened into rows: each day's total, then each consultant's total and their
 * charge heads (or services) — so a spreadsheet can be filtered by the Level column. Without a
 * consultant level, each day's total is followed straight by its services. */
function buildSections(report: DayWiseProfit, layout: ExportLayout): ReportSection[] {
  const { groupLabel, showConsultants } = layout;
  const detail: (string | number)[][] = [];
  for (const day of report.days) {
    const date = formatReportDate(day.date);
    if (showConsultants) {
      detail.push([date, 'Day total', '', '', ...figureCells(day.figures, layout)]);
      for (const consultant of day.consultants) {
        const name = consultantLabel(consultant.consultantId);
        detail.push([date, 'Consultant total', name, '', ...figureCells(consultant.figures, layout)]);
        for (const head of consultant.heads) detail.push([date, groupLabel, name, head.label, ...figureCells(head.figures, layout)]);
      }
    } else {
      detail.push([date, 'Day total', '', ...figureCells(day.figures, layout)]);
      for (const head of day.consultants.flatMap((consultant) => consultant.heads)) detail.push([date, groupLabel, head.label, ...figureCells(head.figures, layout)]);
    }
  }
  const blanks = showConsultants ? ['', ''] : [''];
  detail.push(['', 'Grand total', ...blanks, ...figureCells(report.total, layout)]);

  const levels = showConsultants ? ['Date', 'Level', 'Consultant', groupLabel] : ['Date', 'Level', groupLabel];
  return [
    {
      heading: showConsultants ? `By day, consultant and ${groupLabel.toLowerCase()}` : `By day and ${groupLabel.toLowerCase()}`,
      headers: [...levels, ...figureHeaders(layout)],
      rows: detail,
    },
    {
      heading: `By ${groupLabel.toLowerCase()}`,
      headers: [groupLabel, ...figureHeaders(layout)],
      rows: [...report.byHead.map((head) => [head.label, ...figureCells(head.figures, layout)]), ['Total', ...figureCells(report.total, layout)]],
    },
  ];
}

export function DayWiseProfitExportButtons({
  range,
  report,
  title,
  shareLabel = 'Consultant share',
  groupLabel = 'Charge head',
  showConsultants = true,
}: DayWiseProfitExportButtonsProps) {
  const filenameBase = `${title.toLowerCase().replace(/[^a-z0-9]+/g, '-')}_${range.from}_to_${range.to}`;

  async function handleExport(format: ExportFormatOption) {
    const sections = buildSections(report, { showShare: shareLabel !== null, shareLabel: shareLabel ?? '', groupLabel, showConsultants });
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else exportReportToPdf(`${filenameBase}.pdf`, `${title} (${formatDateRangeLabel(range.from, range.to)})`, sections);
  }

  return <ExportMenu onExport={handleExport} />;
}
