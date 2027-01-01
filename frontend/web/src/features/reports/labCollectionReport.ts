import type { DiagnosticPackage } from '@hms/shared';
import { resolveItemCostPrice, type Billing, type BillingItem } from '@/features/billing';
import { commonLabOfTests, getCachedDiagnosticPackage, getCachedDiagnosticService, hospitalShareOfCharge, labOfTest, OWN_LAB } from '@/features/diagnostics';
import { hospitalDateOf } from '@/lib/hospitalTime';
import type { ReportSection } from './exportUtils';
import { roundToPaise } from './profitReport';
import type { ReportDateRange } from './types';

/**
 * The Lab Collection report (ADR-286): what each lab test billed in a period brought in, split
 * between the hospital and the lab that did it — our own lab, or one column per outside lab.
 *
 * A line's split comes from the first of these it has:
 *   1. the percentage and lab kept on the bill line when it was billed;
 *   2. the percentage entered for the test or package in Masters since;
 *   3. its price and running cost (the lab gets its charge, the hospital the rest);
 *   4. none of them: its whole charge goes to "Not set", so no money is left out of the report.
 * The charge is split before its discount: the lab is owed its full share, and the hospital bears
 * the discount.
 */

/** The column for a line whose split or lab can't be told. */
export const LAB_NOT_SET = 'not-set';

/** Where a line's split came from: a fixed percentage (1 and 2 above), price and running cost (3),
 * or nowhere (4). */
export type LabShareBasis = 'fixed' | 'cost' | 'none';

export interface LabCollectionLine {
  id: string;
  invoiceId: string;
  invoiceNumber: string;
  /** The bill's day in India. */
  date: string;
  createdAt: string;
  patientId: string;
  patientName: string;
  consultantId?: string;
  serviceId?: string;
  packageId?: string;
  test: string;
  /** The test's section (Biochemistry, Microbiology…), or "Package". */
  category: string;
  quantity: number;
  unitPrice: number;
  /** quantity × unitPrice, before any discount. Always hospitalShare + labShare. */
  charge: number;
  discount: number;
  /** The hospital's part in percent, to two decimals; null for "Not set". */
  hospitalPercent: number | null;
  basis: LabShareBasis;
  hospitalShare: number;
  /** Who gets the rest: an outside lab's id, OWN_LAB, or LAB_NOT_SET. */
  labKey: string;
  labShare: number;
}

interface LineSplit {
  basis: LabShareBasis;
  hospitalPercent: number | null;
  hospitalShare: number;
  labKey: string;
}

function fixedSplit(charge: number, hospitalPercent: number, labKey: string): LineSplit {
  return { basis: 'fixed', hospitalPercent, hospitalShare: hospitalShareOfCharge(charge, hospitalPercent), labKey };
}

/** The lab a package goes to: its own once it has a percentage, else the one its tests go to. */
function labOfPackage(pkg: DiagnosticPackage): string | null {
  if (pkg.hospitalSharePercent != null) return pkg.providerId ?? OWN_LAB;
  return commonLabOfTests(pkg.items.map((item) => getCachedDiagnosticService(item.serviceId)));
}

function splitLine(item: BillingItem, charge: number): LineSplit {
  if (typeof item.hospitalSharePercent === 'number') return fixedSplit(charge, item.hospitalSharePercent, item.outsideLabId ?? OWN_LAB);

  const pkg = getCachedDiagnosticPackage(item.packageId);
  const test = item.packageId ? undefined : getCachedDiagnosticService(item.serviceId);
  const labKey = pkg ? labOfPackage(pkg) : labOfTest(test);
  if (labKey) {
    const percent = (pkg ?? test)?.hospitalSharePercent;
    if (typeof percent === 'number') return fixedSplit(charge, percent, labKey);

    const cost = resolveItemCostPrice(item);
    if (cost !== null && charge > 0) {
      const hospitalShare = roundToPaise(charge - cost * item.quantity);
      return { basis: 'cost', hospitalPercent: roundToPaise((hospitalShare / charge) * 100), hospitalShare, labKey };
    }
  }
  return { basis: 'none', hospitalPercent: null, hospitalShare: 0, labKey: LAB_NOT_SET };
}

/** Every lab test and package billed in the period, latest bill first. Voided bills are left out;
 * the day is the bill's, paid or not. `sectionName` names a test's section. */
export function getLabCollectionLines(billings: Billing[], range: ReportDateRange, sectionName: (categoryId: string) => string | undefined): LabCollectionLine[] {
  const lines: LabCollectionLine[] = [];
  for (const billing of billings) {
    if (billing.isVoided) continue;
    const date = hospitalDateOf(billing.createdAt);
    if (date < range.from || date > range.to) continue;

    for (const item of billing.items) {
      if (item.billingType !== 'Laboratory') continue;
      const test = item.packageId ? undefined : getCachedDiagnosticService(item.serviceId);
      const charge = roundToPaise(item.quantity * item.unitPrice);
      const split = splitLine(item, charge);
      lines.push({
        id: `${billing.id}-${item.id}`,
        invoiceId: billing.id,
        invoiceNumber: billing.invoiceNumber ?? '',
        date,
        createdAt: billing.createdAt,
        patientId: billing.patientId,
        patientName: billing.patientName,
        consultantId: item.billedConsultantId,
        serviceId: item.packageId ? undefined : item.serviceId,
        packageId: item.packageId,
        test: item.packageId ? (getCachedDiagnosticPackage(item.packageId)?.name ?? 'Removed package') : (test?.name ?? 'Removed test'),
        category: item.packageId ? 'Package' : ((test && sectionName(test.categoryId)) ?? '—'),
        quantity: item.quantity,
        unitPrice: item.unitPrice,
        charge,
        discount: item.discount,
        ...split,
        labShare: roundToPaise(charge - split.hospitalShare),
      });
    }
  }
  return lines.sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt));
}

export interface LabCollectionFilters {
  consultantId?: string;
  labKey?: string;
  search?: string;
}

export function filterLabCollectionLines(lines: LabCollectionLine[], filters: LabCollectionFilters): LabCollectionLine[] {
  const search = filters.search?.trim().toLowerCase();
  return lines.filter(
    (line) =>
      (!filters.consultantId || line.consultantId === filters.consultantId) &&
      (!filters.labKey || line.labKey === filters.labKey) &&
      (!search || [line.test, line.category, line.patientName, line.invoiceNumber].some((text) => text.toLowerCase().includes(search))),
  );
}

/** One line of the report: a test billed at one price and split one way. A test whose price,
 * percentage or lab changed during the period gets a row for each, so that count × charge is the
 * total on every row. */
export interface LabCollectionRow extends Pick<LabCollectionLine, 'test' | 'category' | 'serviceId' | 'packageId' | 'unitPrice' | 'hospitalPercent' | 'basis' | 'labKey'> {
  key: string;
  quantity: number;
  total: number;
  hospitalShare: number;
  labShare: number;
}

/** The report's rows, by test name. */
export function groupLabCollection(lines: LabCollectionLine[]): LabCollectionRow[] {
  const rows = new Map<string, LabCollectionRow>();
  for (const line of lines) {
    const key = [line.packageId ?? line.serviceId ?? line.test, line.unitPrice, line.basis, line.hospitalPercent, line.labKey].join('|');
    const row = rows.get(key);
    if (row) {
      row.quantity += line.quantity;
      row.total = roundToPaise(row.total + line.charge);
      row.hospitalShare = roundToPaise(row.hospitalShare + line.hospitalShare);
      row.labShare = roundToPaise(row.labShare + line.labShare);
    } else {
      const { test, category, serviceId, packageId, unitPrice, hospitalPercent, basis, labKey, quantity, charge, hospitalShare, labShare } = line;
      rows.set(key, { key, test, category, serviceId, packageId, unitPrice, hospitalPercent, basis, labKey, quantity, total: charge, hospitalShare, labShare });
    }
  }
  return [...rows.values()].sort((a, b) => a.test.localeCompare(b.test) || b.unitPrice - a.unitPrice);
}

export interface LabCollectionTotals {
  quantity: number;
  total: number;
  hospitalShare: number;
  discount: number;
  /** What each lab's column adds up to. With `hospitalShare` they make `total`. */
  byLab: Map<string, number>;
}

export function totalLabCollection(lines: LabCollectionLine[]): LabCollectionTotals {
  const totals: LabCollectionTotals = { quantity: 0, total: 0, hospitalShare: 0, discount: 0, byLab: new Map() };
  for (const line of lines) {
    totals.quantity += line.quantity;
    totals.total = roundToPaise(totals.total + line.charge);
    totals.hospitalShare = roundToPaise(totals.hospitalShare + line.hospitalShare);
    totals.discount = roundToPaise(totals.discount + line.discount);
    totals.byLab.set(line.labKey, roundToPaise((totals.byLab.get(line.labKey) ?? 0) + line.labShare));
  }
  return totals;
}

export interface LabColumn {
  key: string;
  label: string;
}

/**
 * The lab columns: our own lab, every outside lab in use (External Labs) by name, any other lab
 * with money in the period, and "Not set" when a line has no split. Filtered to one lab, only its
 * own column.
 */
export function labCollectionColumns(labs: { id: string; name: string; isActive: boolean }[], lines: LabCollectionLine[], labKey?: string): LabColumn[] {
  const used = new Set(lines.map((line) => line.labKey));
  const known = new Set(labs.map((lab) => lab.id));
  const columns: LabColumn[] = [
    { key: OWN_LAB, label: 'Own lab' },
    ...labs
      .filter((lab) => lab.isActive || used.has(lab.id))
      .map((lab) => ({ key: lab.id, label: lab.name }))
      .sort((a, b) => a.label.localeCompare(b.label)),
    ...[...used].filter((key) => key !== OWN_LAB && key !== LAB_NOT_SET && !known.has(key)).map((key) => ({ key, label: 'Removed lab' })),
    ...(used.has(LAB_NOT_SET) ? [{ key: LAB_NOT_SET, label: 'Not set' }] : []),
  ];
  return labKey ? columns.filter((column) => column.key === labKey) : columns;
}

/** "40%" — and "40% *" when it comes from price and running cost, not an entered percentage. */
export function hospitalPercentLabel(row: Pick<LabCollectionRow, 'hospitalPercent' | 'basis'>): string {
  if (row.hospitalPercent === null) return '—';
  return `${row.hospitalPercent}%${row.basis === 'cost' ? ' *' : ''}`;
}

export function labPercentLabel(row: Pick<LabCollectionRow, 'hospitalPercent'>): string {
  return row.hospitalPercent === null ? '—' : `${roundToPaise(100 - row.hospitalPercent)}%`;
}

export const COST_BASIS_NOTE = '* No fixed percentage entered yet: worked out from the price and running cost.';

export function buildLabCollectionExportSection(rows: LabCollectionRow[], columns: LabColumn[], totals: LabCollectionTotals): ReportSection {
  return {
    heading: 'Lab Collection',
    headers: ['Sl', 'Test', 'Category', 'No. of tests', 'Charge', 'Total', 'Hosp %', 'Lab %', 'Hospital share', ...columns.map((column) => column.label)],
    rows: [
      ...rows.map((row, index) => [
        index + 1,
        row.test,
        row.category,
        row.quantity,
        row.unitPrice,
        row.total,
        hospitalPercentLabel(row),
        labPercentLabel(row),
        row.hospitalShare,
        ...columns.map((column) => (column.key === row.labKey ? row.labShare : '')),
      ]),
      ['', 'Total', '', totals.quantity, '', totals.total, '', '', totals.hospitalShare, ...columns.map((column) => totals.byLab.get(column.key) ?? 0)],
      ...(rows.some((row) => row.basis === 'cost') ? [['', COST_BASIS_NOTE]] : []),
    ],
  };
}
