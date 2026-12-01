import type { OpReportKey } from './accountsCategories';
import { consultantShareOf, roundToPaise, type ProfitReportRow } from './profitReport';

/**
 * Profit Report (was Day-wise Profit, ADR-142/160): OP bill lines grouped by day, then by the
 * billed consultant, then by charge head (Consultation, Laboratory, Radiology, Procedure,
 * Injection, File…) — or, on a sub-report, by service — with the money at every level split
 * the way OP Report splits a line (ADR-124/141):
 *   - Consultant share: the cost of a consultation, procedure, injection or file line.
 *   - Running cost: the cost of a lab or radiology line (a scan's includes its reporting
 *     doctor's share) — the hospital's expense, not the billed consultant's.
 *   - Hospital profit: revenue − consultant share − running cost.
 * A line with no cost yet adds its revenue to "not costed" and nothing to the shares or profit,
 * so an unknown cost is never shown as a confirmed zero.
 */

export interface ProfitFigures {
  lines: number;
  quantity: number;
  /** Before discount. */
  charge: number;
  discount: number;
  /** charge − discount: what the bills came to. */
  revenue: number;
  consultantShare: number;
  runningCost: number;
  hospitalProfit: number;
  /** Revenue of lines whose cost isn't known yet — left out of the three figures above. */
  notCostedRevenue: number;
}

/** One charge head, or on a sub-report one service (see ProfitGrouping). */
export interface HeadGroup {
  /** The charge head (billing type), or the service's name. */
  head: string;
  label: string;
  figures: ProfitFigures;
}

export interface ConsultantGroup {
  /** Undefined for lines billed without a consultant (e.g. injections, files). */
  consultantId?: string;
  heads: HeadGroup[];
  figures: ProfitFigures;
}

export interface DayGroup {
  date: string;
  consultants: ConsultantGroup[];
  figures: ProfitFigures;
}

export interface DayWiseProfit {
  days: DayGroup[];
  /** The same lines totalled per charge head (or service) over the whole range. */
  byHead: HeadGroup[];
  total: ProfitFigures;
}

/** What the tree's last level and the summary table group by: the charge head on All Services;
 * the service itself on a sub-report, whose lines are all one charge head (ADR-160). */
export type ProfitGrouping = 'head' | 'service';

export interface DayWiseProfitOptions {
  grouping?: ProfitGrouping;
  /** False puts each day's lines straight under the day, with no consultant level: Injection,
   * whose lines have no consultant (ADR-160). */
  byConsultant?: boolean;
}

/** One of Profit Report's sub-reports (ADR-160). Each picks its lines the way the OP Report
 * sub-report of the same key does (OP_SUB_REPORTS and opSubReportFilters), and shows profit. */
export interface ProfitSubReport {
  /** Banner and export title. */
  title: string;
  subtitle: string;
  grouping: ProfitGrouping;
  /** The share column's heading and the tile's hint, or null where the lines pay no share: a lab
   * or radiology line's cost is the running cost (and a scan's doctor's share), which isn't shown
   * (ADR-141/158). */
  share: { label: string; hint: string } | null;
}

const CONSULTANT_SHARE = { label: 'Consultant share', hint: "The consultant's part of the fee" };

export const PROFIT_SUB_REPORTS: Record<OpReportKey, ProfitSubReport> = {
  all: {
    title: 'Profit Report',
    subtitle: "Every OP and Emergency bill by day, then consultant, then charge head — what was billed, the consultant's share and the hospital's profit.",
    grouping: 'head',
    share: { label: 'Consultant share', hint: 'Consultations, procedures, injections, files' },
  },
  consultation: {
    title: 'Consultation Profit Report',
    subtitle: "Consultation fees on OP and Emergency visits by day, then consultant, then consultation type — the consultant's share and the hospital's profit.",
    grouping: 'service',
    share: CONSULTANT_SHARE,
  },
  laboratory: {
    title: 'Lab Profit Report',
    subtitle: "Lab tests and packages billed on OP and Emergency visits by day, then consultant, then test — the hospital's profit after the running cost.",
    grouping: 'service',
    share: null,
  },
  radiology: {
    title: 'Radiology Profit Report',
    subtitle: "Scans billed on OP and Emergency visits by day, then consultant, then scan — the hospital's profit after the reporting doctor's share and the running cost.",
    grouping: 'service',
    share: null,
  },
  procedure: {
    title: 'Procedure Profit Report',
    subtitle: "Procedures billed on OP and Emergency visits by day, then consultant, then procedure — the consultant's share and the hospital's profit.",
    grouping: 'service',
    share: CONSULTANT_SHARE,
  },
  injection: {
    title: 'Injection Profit Report',
    subtitle: "Injections billed on OP and Emergency visits by day, then injection — the injection's cost and the hospital's profit.",
    grouping: 'service',
    share: { label: 'Cost', hint: "The injections' cost price" },
  },
};

/** Charge heads in the order the billing screen lists them; anything else follows by name. */
const HEAD_ORDER = ['Consultation', 'Laboratory', 'Radiology', 'Procedure', 'Injection', 'File', 'Pharmacy', 'InpatientCharge'];

export function chargeHeadLabel(head: string): string {
  return head === 'InpatientCharge' ? 'Inpatient Charge' : head;
}

function emptyFigures(): ProfitFigures {
  return { lines: 0, quantity: 0, charge: 0, discount: 0, revenue: 0, consultantShare: 0, runningCost: 0, hospitalProfit: 0, notCostedRevenue: 0 };
}

function addRow(figures: ProfitFigures, row: ProfitReportRow): void {
  figures.lines += 1;
  figures.quantity += row.quantity;
  figures.charge += row.charge;
  figures.discount += row.discount;
  figures.revenue += row.revenue;
  if (row.cost === null || row.profit === null) {
    figures.notCostedRevenue += row.revenue;
    return;
  }
  // The consultant's share; the rest of the cost is the hospital's running cost (a lab test's or
  // scan's, or a procedure's billed with a doctor's charge, ADR-161).
  const consultantShare = consultantShareOf(row) ?? 0;
  figures.consultantShare += consultantShare;
  figures.runningCost += row.cost - consultantShare;
  figures.hospitalProfit += row.profit;
}

function rounded(figures: ProfitFigures): ProfitFigures {
  return {
    ...figures,
    charge: roundToPaise(figures.charge),
    discount: roundToPaise(figures.discount),
    revenue: roundToPaise(figures.revenue),
    consultantShare: roundToPaise(figures.consultantShare),
    runningCost: roundToPaise(figures.runningCost),
    hospitalProfit: roundToPaise(figures.hospitalProfit),
    notCostedRevenue: roundToPaise(figures.notCostedRevenue),
  };
}

/** Hospital profit as a share of the revenue whose cost is known; null when none is. */
export function profitPercent(figures: ProfitFigures): number | null {
  const costedRevenue = figures.revenue - figures.notCostedRevenue;
  return costedRevenue > 0 ? Math.round((figures.hospitalProfit / costedRevenue) * 100) : null;
}

function headRank(head: string): number {
  const index = HEAD_ORDER.indexOf(head);
  return index === -1 ? HEAD_ORDER.length : index;
}

/** Charge heads in the billing screen's order; services by name. */
function groupHeads(rows: ProfitReportRow[], grouping: ProfitGrouping): HeadGroup[] {
  const byHead = new Map<string, ProfitFigures>();
  for (const row of rows) {
    const key = grouping === 'head' ? row.billingType : row.serviceLabel;
    const figures = byHead.get(key) ?? emptyFigures();
    addRow(figures, row);
    byHead.set(key, figures);
  }
  const groups = [...byHead].map(([head, figures]) => ({ head, label: grouping === 'head' ? chargeHeadLabel(head) : head, figures: rounded(figures) }));
  return grouping === 'head'
    ? groups.sort((a, b) => headRank(a.head) - headRank(b.head) || a.head.localeCompare(b.head))
    : groups.sort((a, b) => a.label.localeCompare(b.label));
}

function totalOf(rows: ProfitReportRow[]): ProfitFigures {
  const figures = emptyFigures();
  for (const row of rows) addRow(figures, row);
  return rounded(figures);
}

/**
 * Groups profit rows by day (oldest first), then consultant (by name, "no consultant" last),
 * then charge head or service (see DayWiseProfitOptions). `consultantName` resolves a
 * consultant id for sorting.
 */
export function groupDayWiseProfit(
  rows: ProfitReportRow[],
  consultantName: (id: string) => string,
  { grouping = 'head', byConsultant = true }: DayWiseProfitOptions = {},
): DayWiseProfit {
  const byDay = new Map<string, ProfitReportRow[]>();
  for (const row of rows) {
    const dayRows = byDay.get(row.date) ?? [];
    dayRows.push(row);
    byDay.set(row.date, dayRows);
  }

  const days = [...byDay.keys()].sort().map((date) => {
    const dayRows = byDay.get(date) ?? [];
    const rowsByConsultant = new Map<string, ProfitReportRow[]>();
    for (const row of dayRows) {
      const key = (byConsultant && row.billedConsultantId) || '';
      const consultantRows = rowsByConsultant.get(key) ?? [];
      consultantRows.push(row);
      rowsByConsultant.set(key, consultantRows);
    }
    const consultants = [...rowsByConsultant]
      .map(([key, consultantRows]) => ({ consultantId: key || undefined, heads: groupHeads(consultantRows, grouping), figures: totalOf(consultantRows) }))
      .sort((a, b) => {
        if (!a.consultantId) return 1;
        if (!b.consultantId) return -1;
        return consultantName(a.consultantId).localeCompare(consultantName(b.consultantId));
      });
    return { date, consultants, figures: totalOf(dayRows) };
  });

  return { days, byHead: groupHeads(rows, grouping), total: totalOf(rows) };
}
