import type { OpReportKey } from './accountsCategories';
import { doctorShareOfLine, roundToPaise, type ProfitReportRow } from './profitReport';

/**
 * Profit Report (ADR-163; was Day-wise Profit, ADR-142/160): the same billed lines as OP Report,
 * laid out the same way, but read for the hospital's profit rather than for who gets paid. It
 * shows no doctor's share (the hospital asked for none here: "the rest went to the doctor" is
 * understood); each line is split into:
 *   - Hospital share: what the hospital keeps of the bill after the doctor's part — the
 *     consultant's share of a consultation or procedure (ADR-113/124/161), or a scan's reporting
 *     doctor's share (ADR-140).
 *   - Running cost: what the service costs the hospital to provide — a lab test's or scan's
 *     running cost, an injection's cost price, an outside lab's charge, a procedure's running cost
 *     when it is billed with a doctor's charge (ADR-161).
 *   - Profit: hospital share − running cost (the line's `profit`), and Profit % of what was billed.
 * A line with no cost yet is "not costed": its money is counted in Amount but left out of the
 * hospital share, running cost and profit, so an unknown cost never reads as a confirmed zero.
 */

/** A line's profit split (see the module comment), or null when its cost isn't known. */
export interface LineProfitSplit {
  doctorShare: number;
  hospitalShare: number;
  runningCost: number;
  profit: number;
}

export function lineProfitSplit(row: ProfitReportRow): LineProfitSplit | null {
  if (row.cost === null || row.profit === null) return null;
  // The billed consultant's share of a consultation or procedure, a scan's reporting doctor's
  // share; nothing on a lab test, injection or file (ADR-166).
  const doctorShare = doctorShareOfLine(row) ?? 0;
  return {
    doctorShare,
    hospitalShare: row.revenue - doctorShare,
    runningCost: row.cost - doctorShare,
    profit: row.profit,
  };
}

export interface ProfitFigures {
  lines: number;
  /** Before discount. */
  charge: number;
  discount: number;
  /** charge − discount: what the bills came to. */
  revenue: number;
  /** Not shown on Profit Report (ADR-163); the dashboard's Today's Profit card shows it. */
  doctorShare: number;
  hospitalShare: number;
  runningCost: number;
  profit: number;
  /** Revenue of lines whose cost isn't known yet — left out of the four figures above. */
  notCostedRevenue: number;
}

function emptyFigures(): ProfitFigures {
  return {
    lines: 0,
    charge: 0,
    discount: 0,
    revenue: 0,
    doctorShare: 0,
    hospitalShare: 0,
    runningCost: 0,
    profit: 0,
    notCostedRevenue: 0,
  };
}

function addRow(figures: ProfitFigures, row: ProfitReportRow): void {
  figures.lines += 1;
  figures.charge += row.charge;
  figures.discount += row.discount;
  figures.revenue += row.revenue;
  const split = lineProfitSplit(row);
  if (!split) {
    figures.notCostedRevenue += row.revenue;
    return;
  }
  figures.doctorShare += split.doctorShare;
  figures.hospitalShare += split.hospitalShare;
  figures.runningCost += split.runningCost;
  figures.profit += split.profit;
}

function rounded(figures: ProfitFigures): ProfitFigures {
  return {
    ...figures,
    charge: roundToPaise(figures.charge),
    discount: roundToPaise(figures.discount),
    revenue: roundToPaise(figures.revenue),
    doctorShare: roundToPaise(figures.doctorShare),
    hospitalShare: roundToPaise(figures.hospitalShare),
    runningCost: roundToPaise(figures.runningCost),
    profit: roundToPaise(figures.profit),
    notCostedRevenue: roundToPaise(figures.notCostedRevenue),
  };
}

export function sumProfit(rows: ProfitReportRow[]): ProfitFigures {
  const figures = emptyFigures();
  for (const row of rows) addRow(figures, row);
  return rounded(figures);
}

/** Profit as a share of the revenue whose cost is known; null when none is. */
export function profitPercent(
  figures: Pick<ProfitFigures, 'revenue' | 'notCostedRevenue' | 'profit'>,
): number | null {
  const costedRevenue = figures.revenue - figures.notCostedRevenue;
  return costedRevenue > 0 ? Math.round((figures.profit / costedRevenue) * 100) : null;
}

/** What the summary table groups by: the charge head on All Services; the service itself on a
 * sub-report, whose lines are all one charge head (ADR-160). */
export type ProfitGrouping = 'head' | 'service';

/** One charge head, or on a sub-report one service. */
export interface ProfitGroup {
  key: string;
  label: string;
  figures: ProfitFigures;
}

/** Charge heads in OP Report's sub-menu order, Lab last (ADR-159); anything else follows by name. */
const HEAD_ORDER = [
  'Consultation',
  'Radiology',
  'Procedure',
  'Injection',
  'Laboratory',
  'File',
  'Pharmacy',
  'InpatientCharge',
];

export function chargeHeadLabel(head: string): string {
  if (head === 'InpatientCharge') return 'Inpatient Charge';
  if (head === 'Laboratory') return 'Lab';
  return head;
}

function headRank(head: string): number {
  const index = HEAD_ORDER.indexOf(head);
  return index === -1 ? HEAD_ORDER.length : index;
}

/** Charge heads in sub-menu order; services by name. */
export function groupProfit(rows: ProfitReportRow[], grouping: ProfitGrouping): ProfitGroup[] {
  const byKey = new Map<string, ProfitReportRow[]>();
  for (const row of rows) {
    const key = grouping === 'head' ? row.billingType : row.serviceLabel;
    byKey.set(key, [...(byKey.get(key) ?? []), row]);
  }
  const groups = [...byKey].map(([key, groupRows]) => ({
    key,
    label: grouping === 'head' ? chargeHeadLabel(key) : key,
    figures: sumProfit(groupRows),
  }));
  return grouping === 'head'
    ? groups.sort((a, b) => headRank(a.key) - headRank(b.key) || a.key.localeCompare(b.key))
    : groups.sort((a, b) => a.label.localeCompare(b.label));
}

/** One of Profit Report's sub-reports (ADR-160). Each picks its lines the way the OP Report
 * sub-report of the same key does (OP_SUB_REPORTS and opSubReportFilters). */
export interface ProfitSubReport {
  /** Print and export title; the banner names the account, "OP Accounts" (ADR-163). */
  title: string;
  subtitle: string;
  grouping: ProfitGrouping;
}

export const PROFIT_SUB_REPORTS: Record<OpReportKey, ProfitSubReport> = {
  all: {
    title: 'Profit Report',
    subtitle:
      "Every OP and Emergency bill line — the hospital's share, the running cost and the profit, with the profit % per charge head.",
    grouping: 'head',
  },
  consultation: {
    title: 'Consultation Profit Report',
    subtitle:
      "Consultation fees on OP and Emergency visits — the hospital's share and profit, per consultation type.",
    grouping: 'service',
  },
  radiology: {
    title: 'Radiology Profit Report',
    subtitle:
      "Scans billed on OP and Emergency visits — the hospital's share after the reporting doctor, the running cost and the profit, per scan.",
    grouping: 'service',
  },
  procedure: {
    title: 'Procedure Profit Report',
    subtitle:
      "Procedures billed on OP and Emergency visits — the hospital's share, the running cost and the profit, per procedure.",
    grouping: 'service',
  },
  injection: {
    title: 'Injection Profit Report',
    subtitle:
      'Injections billed on OP and Emergency visits — the cost and the profit, per injection.',
    grouping: 'service',
  },
  laboratory: {
    title: 'Lab Profit Report',
    subtitle:
      "Lab tests and packages billed on OP and Emergency visits — the running cost (an outside lab's charge included) and the profit, per test.",
    grouping: 'service',
  },
  file: {
    title: 'File Profit Report',
    subtitle:
      'File charges billed on OP and Emergency visits — the running cost and the profit, per file.',
    grouping: 'service',
  },
};
