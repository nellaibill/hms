import { BILLING_TYPES, describeReportService, invoiceSequenceNumber, resolveItemCostPrice, resolveItemCostSplit, type Billing, type BillingItem, type BillingType } from '@/features/billing';
import { OP_ENCOUNTER_TYPES, type OpReportKey } from './accountsCategories';
import type { BreakdownRow } from './incomeExpenseReport';
import type { ReportDateRange } from './types';
import type { OpdTokenQueue } from '@hms/shared';
import { resolveDiagnosticServiceCategoryId } from '@/features/diagnostics';
import { hospitalDateOf } from '@/lib/hospitalTime';

/** A bill's day is its calendar day in India (ADR-147): one made at 12:30 AM IST belongs to that
 * day, not to the UTC day before, which is what `iso.slice(0, 10)` gave until 5:30 AM. */
function dateOnly(iso: string): string {
  return hospitalDateOf(iso);
}

function inRange(date: string, range: ReportDateRange): boolean {
  return date >= range.from && date <= range.to;
}

export function roundToPaise(amount: number): number {
  return Math.round(amount * 100) / 100;
}

/** One row per billed line item (not per invoice) — cost and margin are inherently a
 * per-service concept, so a single invoice mixing e.g. a costed Lab test and an uncosted
 * Pharmacy dispense needs to show that split rather than one blended invoice-level figure. */
export interface ProfitReportRow {
  id: string;
  invoiceId: string;
  invoiceNumber?: string;
  date: string;
  /** When the bill was made — the reports list the latest bill first (ADR-165). */
  createdAt: string;
  patientId: string;
  patientName: string;
  billingType: BillingType;
  serviceLabel: string;
  departmentId?: string;
  /** Set whenever the underlying line item had a consultant at billing time — every billing
   * type except File, and Injection before ADR-191. Sourced from `billedConsultantId`,
   * not `consultantId` (see InvoiceLineItemResponse.billedConsultantId's own doc comment), so
   * this stays populated even after the line item is paid. */
  billedConsultantId?: string;
  /** ADR-200: a Consultation line's OPD token ("R-3" / "P-1", ADR-199); unset on other lines
   * and until the consultation fee is paid. */
  tokenLabel?: string;
  tokenQueue?: OpdTokenQueue;
  /** A Radiology line's scan category (Digital X-ray, Cardiology, Ultrasound…), for the
   * Radiology OP Report's Category filter (ADR-200); unset on other lines and on an "Others"
   * scan, which has no master service. */
  serviceCategoryId?: string;
  quantity: number;
  /** quantity × unitPrice — what the line was charged before any discount. */
  charge: number;
  /** The line's approved discount (ADR-109/111); 0 when none. A discount still waiting for
   * approval isn't on the line yet, so it isn't counted here either. */
  discount: number;
  /** charge − discount — already net of discount, the same figure the invoice itself bills. */
  revenue: number;
  /** Per-unit cost resolved from the matching master's CostPrice, or null if unknown/not
   * yet costed (see resolveItemCostPrice) — kept alongside `cost` for a per-unit column. */
  costPerUnit: number | null;
  /** quantity × costPerUnit, or null when costPerUnit is null — null must never collapse
   * to 0 here, or a report reader would mistake "unknown cost" for "confirmed free." For a
   * Consultation line this is the consultant's share, cut by the same percentage as the fee
   * (ADR-113) — see `costDiscount`. */
  cost: number | null;
  /** How much of the line's discount came off `cost` rather than off the hospital's profit:
   * for a Consultation line, the consultant's share of it — the share times discount ÷ charge,
   * so a 40% discount takes 40% off both the share and the hospital's part (ADR-113); 0 for
   * every other line, whose cost isn't anyone's share of the fee. */
  costDiscount: number;
  /** Radiology only (ADR-140): the doctor's share and the hospital's running cost that make up
   * `cost` (× quantity) — null for other lines, or when the rate isn't costed. */
  doctorShare?: number | null;
  runningCost?: number | null;
  /** revenue − cost, or null when cost is null. */
  profit: number | null;
  /** profit / revenue as a whole-number percent, or null when profit is null. Revenue of 0
   * with a null cost also yields null (nothing to divide). */
  marginPercent: number | null;
}

/** Columns a profit table, printout or summary can leave out (ADR-126). OP Report leaves out
 * Revenue and Running cost too, and Cost where a sub-report's only cost is the running cost
 * (ADR-158). Charge and the profit column (OP Report's Hospital Cost) go only from OP Report's
 * consultant cost printout (ADR-226, consultantCostPrintColumns). */
export type OptionalProfitColumn = 'date' | 'type' | 'department' | 'consultant' | 'margin' | 'revenue' | 'cost' | 'runningCost' | 'charge' | 'profit';
export type HiddenProfitColumns = Partial<Record<OptionalProfitColumn, boolean>>;

/** OP Report leaves out a column whose value the filters already fix — the Date for a single
 * day, Type when exactly one billing type is picked (ADR-194), Department for one department or one consultant, Consultant
 * for one consultant — and never shows Margin (ADR-126). The fixed values are named in the
 * heading instead. A sub-report also leaves out Department and Consultant when its lines never
 * carry them (ADR-155); pass it the filters from opSubReportFilters. Revenue and Running cost
 * are never shown, nor Cost where it is only the running cost (ADR-158). */
export function opReportHiddenColumns(range: ReportDateRange, filters: ProfitReportFilterState, subReport: OpSubReport = OP_SUB_REPORTS.all): HiddenProfitColumns {
  return {
    date: range.from === range.to,
    type: filters.billingTypes?.length === 1,
    department: !subReport.showDepartment || Boolean(filters.departmentId || filters.consultantId),
    consultant: !subReport.showConsultant || Boolean(filters.consultantId),
    margin: true,
    revenue: true,
    cost: Boolean(subReport.hideCost),
    runningCost: true,
  };
}

/** What a profit report calls its cost and profit figures, on screen, in exports and in print. */
export interface ProfitLabels {
  cost: string;
  profit: string;
  /** OP Report (ADR-141, ADR-183): the cost column is the doctor's part only — the consultant's
   * share, or a scan's or an injection's doctor's share (consultantCostOf) — so a Laboratory or
   * File line, which has none, shows "—" there and isn't counted in its total. */
  consultantShareOnly?: boolean;
  /** OP Report (ADR-166): the profit column is the hospital's share — what was billed less the
   * doctor's part (hospitalShareOf) — with no running cost taken off. Profit is Profit Report's. */
  hospitalShare?: boolean;
}

export const DEFAULT_PROFIT_LABELS: ProfitLabels = { cost: 'Cost', profit: 'Profit' };

/** OP Report names the two figures by whose share they are (ADR-124): the cost on a
 * consultation line is the consultant's share of the fee, and what's left is the hospital's.
 * A scan's or an injection's doctor's share shows as its Consultant Cost too (ADR-183); Laboratory
 * and File lines, and a scan or injection with no doctor's share, show "—". Hospital Cost is what
 * was billed less the doctor's part, with no running cost taken off (ADR-166). */
export const OP_REPORT_PROFIT_LABELS: ProfitLabels = { cost: 'Consultant Cost', profit: 'Hospital Cost', consultantShareOnly: true, hospitalShare: true };

/** One of OP Report's sub-reports (ADR-155) — see OP_SUB_REPORTS. */
export interface OpSubReport {
  /** Print and export title. The page banner says "OP Accounts" on every sub-report (ADR-159). */
  title: string;
  subtitle: string;
  /** The one kind of service it lists; unset for All Services. */
  billingType?: BillingType;
  labels: ProfitLabels;
  /** Doctor's share column (radiology, injection); its running cost column stays out (ADR-158). */
  showCostSplit?: boolean;
  /** Leaves the cost column out: Lab, whose cost is only the running cost, and Radiology and
   * Injection, which show the doctor's share on their own (ADR-158/166/172). */
  hideCost?: boolean;
  /** Only consultation lines carry a department. */
  showDepartment: boolean;
  /** The Consultant column and filter. Every sub-report has them now that an injection is billed
   * under a consultant (ADR-191); an older injection line reads "No consultant". */
  showConsultant: boolean;
  /** Collection Summary leaves its Consultant Amount out: Lab pays no consultant anything
   * (ADR-168), so the column would only ever read ₹0. */
  hideConsultantAmount?: boolean;
  /** The Token column (ADR-200): each consultation's OPD token. Consultation only, since no
   * other line has one. */
  showToken?: boolean;
  /** The Category filter (ADR-200): Digital X-ray, Cardiology, Ultrasound… Radiology only. */
  showScanCategory?: boolean;
  /** The Service filter: Regular, Priority… on Consultation (ADR-242); General Blue File, ANC
   * File… on File (ADR-259). */
  showServiceFilter?: boolean;
}

/** OP Report's sub-reports (ADR-155). All Services is the report as it was (ADR-124/141). Each
 * other one lists one kind of service and names its cost by whose it is:
 * - Consultation and Procedure: the consultant's share (ADR-124);
 * - Lab: none; its only cost is the running cost, which OP Report doesn't show (ADR-158/166);
 * - Radiology: the reporting doctor's share (ADR-140), and Injection: the share of the doctor who
 *   gives it (ADR-172; most have none), each without the running cost (ADR-158);
 * - File: none, as Lab; a file line is billed without a consultant, so it has no Consultant
 *   column or filter either (ADR-258).
 * What's left after the doctor's part is the hospital's ("Hospital Cost", ADR-166) in every one.
 * No sub-report shows Revenue. */
export const OP_SUB_REPORTS: Record<OpReportKey, OpSubReport> = {
  all: {
    title: 'OP Report',
    subtitle: "Every billed service on OP and Emergency visits — the consultant's and the hospital's share for the selected period.",
    labels: OP_REPORT_PROFIT_LABELS,
    showDepartment: true,
    showConsultant: true,
  },
  consultation: {
    title: 'Consultation OP Report',
    subtitle: "Consultation fees on OP and Emergency visits — the consultant's and the hospital's share for the selected period.",
    billingType: 'Consultation',
    labels: OP_REPORT_PROFIT_LABELS,
    showDepartment: true,
    showConsultant: true,
    showToken: true,
    showServiceFilter: true,
  },
  laboratory: {
    title: 'Lab OP Report',
    subtitle: "Lab tests and packages billed on OP and Emergency visits — the hospital's share for the selected period.",
    billingType: 'Laboratory',
    labels: { cost: 'Running Cost', profit: 'Hospital Cost', hospitalShare: true },
    hideCost: true,
    showDepartment: false,
    showConsultant: true,
    hideConsultantAmount: true,
  },
  radiology: {
    title: 'Radiology OP Report',
    subtitle: "Scans billed on OP and Emergency visits — the reporting doctor's share and the hospital's share for the selected period.",
    billingType: 'Radiology',
    labels: { cost: 'Cost', profit: 'Hospital Cost', hospitalShare: true },
    showCostSplit: true,
    hideCost: true,
    showDepartment: false,
    showConsultant: true,
    showScanCategory: true,
  },
  procedure: {
    title: 'Procedure OP Report',
    subtitle: "Procedures billed on OP and Emergency visits — the consultant's and the hospital's share for the selected period.",
    billingType: 'Procedure',
    labels: OP_REPORT_PROFIT_LABELS,
    showDepartment: false,
    showConsultant: true,
  },
  injection: {
    title: 'Injection OP Report',
    subtitle: "Injections billed on OP and Emergency visits — the doctor's share and the hospital's share for the selected period.",
    billingType: 'Injection',
    labels: { cost: 'Cost', profit: 'Hospital Cost', hospitalShare: true },
    showCostSplit: true,
    hideCost: true,
    showDepartment: false,
    showConsultant: true,
  },
  file: {
    title: 'File OP Report',
    subtitle: "File charges billed on OP and Emergency visits — the hospital's share for the selected period.",
    billingType: 'File',
    labels: { cost: 'Running Cost', profit: 'Hospital Cost', hospitalShare: true },
    hideCost: true,
    showDepartment: false,
    showConsultant: false,
    hideConsultantAmount: true,
    showServiceFilter: true,
  },
};

/** The filters a sub-report applies (ADR-155). OP Report's sub-reports share one set of stored
 * filters, so the dates and search carry over when switching between them; a sub-report fixes
 * the billing type itself and ignores a department or consultant its lines never carry. */
export function opSubReportFilters(subReport: OpSubReport, filters: ProfitReportFilterState): ProfitReportFilterState {
  return {
    ...filters,
    billingTypes: subReport.billingType ? [subReport.billingType] : filters.billingTypes,
    departmentId: subReport.showDepartment ? filters.departmentId : undefined,
    consultantId: subReport.showConsultant ? filters.consultantId : undefined,
    scanCategoryId: subReport.showScanCategory ? filters.scanCategoryId : undefined,
    serviceLabel: subReport.showServiceFilter ? filters.serviceLabel : undefined,
  };
}

/** A sub-report's Service filter choices: the Service names the report shows for its kind of
 * service, each once — the Masters names first (on Consultation the consultation types in Masters
 * order, "Regular", "Priority"…, ADR-242; on File the active File services by name, ADR-259), then
 * any other name on the report's own lines of that kind (one no longer listed in Masters). */
export function serviceFilterOptions(
  billingType: BillingType,
  masterLabels: readonly string[],
  rows: readonly Pick<ProfitReportRow, 'billingType' | 'serviceLabel'>[],
): string[] {
  const rowLabels = rows.filter((row) => row.billingType === billingType).map((row) => row.serviceLabel);
  return [...new Set([...masterLabels, ...rowLabels])].filter(Boolean);
}

/** OP Report's sub-reports keep one Service choice among their shared filters, so one picked on
 * Consultation is still stored when File opens, and the other way round. A sub-report applies it
 * only when it is one of its own choices (ADR-259); otherwise it lists every service, as its
 * dropdown then reads "All services". */
export function withOwnServiceChoice(filters: ProfitReportFilterState, serviceOptions: readonly string[] | undefined): ProfitReportFilterState {
  return filters.serviceLabel && !serviceOptions?.includes(filters.serviceLabel) ? { ...filters, serviceLabel: undefined } : filters;
}

/** Lines that pay no share to the billed consultant: Laboratory and Radiology (ADR-141), whose
 * cost is the hospital's running cost (and, for a scan, the reporting doctor's share), and
 * Injection and File (ADR-166), whose cost is the hospital's running cost (and, for an
 * injection, the doctor's share that gives it, ADR-172). An injection's billed consultant
 * (ADR-191) gets no share of it, as a scan's doesn't.
 * Every other billing type keeps its cost as the consultant's share. */
const NO_CONSULTANT_SHARE: readonly string[] = ['Laboratory', 'Radiology', 'Injection', 'File'];

export function hasConsultantShare(billingType: string): boolean {
  return !NO_CONSULTANT_SHARE.includes(billingType);
}

/** A scan (ADR-140) or an injection (ADR-172): its doctor's share goes to a doctor the bill line
 * doesn't name, not to the billed consultant. OP Report shows it as the line's Consultant Cost
 * all the same (ADR-183). */
export function hasPerformingDoctorShare(billingType: string): boolean {
  return billingType === 'Radiology' || billingType === 'Injection';
}

/** The consultant's share of a row's cost: the whole cost of a consultation line, and of a
 * procedure line billed before ADR-169 — except a procedure billed with a doctor's charge
 * (ADR-161) or with a doctor's share (ADR-169), whose share is that amount alone, the rest of its
 * cost being the hospital's running cost. 0 for a lab, radiology, injection or file line
 * (ADR-141/166); null when the cost isn't known. */
export function consultantShareOf(row: Pick<ProfitReportRow, 'billingType' | 'cost' | 'doctorShare'>): number | null {
  if (row.cost === null) return null;
  if (!hasConsultantShare(row.billingType)) return 0;
  return row.billingType === 'Procedure' && row.doctorShare != null ? row.doctorShare : row.cost;
}

/** The consultant's share of a bill line, as consultantShareOf works it out for a report row:
 * the doctor's charge or doctor's share on a procedure (ADR-161, ADR-169; resolveItemCostSplit),
 * else the line's cost after its discount (resolveLineCost). 0 for a lab, radiology, injection or
 * file line (an "Others" injection's too, ADR-162/166); null when the cost isn't known. */
export function resolveLineConsultantShare(item: BillingItem): number | null {
  if (!hasConsultantShare(item.billingType)) return 0;
  if (item.billingType === 'Procedure' && typeof item.doctorCharge === 'number') return item.doctorCharge * item.quantity;
  if (item.billingType === 'Procedure') {
    const split = resolveItemCostSplit(item);
    if (split) return split.doctorShare * item.quantity;
  }
  return resolveLineCost(item).cost;
}

/** The doctor's part of a line (ADR-166): the consultant's share (consultantShareOf), for a scan
 * its reporting doctor's share (ADR-140), or for an injection the share of the doctor who gives it
 * (ADR-172; most have none, and one with no cost set has none). 0 for a lab or file line, whose
 * cost doesn't matter here; null when the doctor's part isn't known (a consultation, procedure or
 * scan not costed yet). */
export function doctorShareOfLine(row: Pick<ProfitReportRow, 'billingType' | 'cost' | 'doctorShare'>): number | null {
  if (row.billingType === 'Radiology') return row.doctorShare ?? (row.cost === null ? null : 0);
  if (row.billingType === 'Injection') return row.doctorShare ?? 0;
  if (!hasConsultantShare(row.billingType)) return 0;
  return consultantShareOf(row);
}

/** What the hospital keeps of a line before its running cost (ADR-166): what was billed less the
 * doctor's part. OP Report's Hospital Cost; null when the doctor's part isn't known. */
export function hospitalShareOf(row: Pick<ProfitReportRow, 'billingType' | 'cost' | 'doctorShare' | 'revenue'>): number | null {
  const doctorShare = doctorShareOfLine(row);
  return doctorShare === null ? null : roundToPaise(row.revenue - doctorShare);
}

/** OP Report's Consultant Cost for a row (ADR-183): the consultant's share of a consultation or
 * procedure (consultantShareOf), and for a scan or an injection its doctor's share
 * (doctorShareOfLine), so that on every line Charge = Consultant Cost + Hospital Cost + Discount.
 * Null ("—") for a lab or file line, for a scan or injection with no doctor's share, and while
 * the share isn't known. Display only: nothing stored changes, and the share still belongs to the
 * scan's reporting doctor (or the doctor who gave the injection), not the billed consultant. */
export function consultantCostOf(row: Pick<ProfitReportRow, 'billingType' | 'cost' | 'doctorShare'>): number | null {
  if (hasPerformingDoctorShare(row.billingType)) {
    const share = doctorShareOfLine(row);
    return share ? share : null;
  }
  return hasConsultantShare(row.billingType) ? consultantShareOf(row) : null;
}

/** The profit column a table shows for a row: the hospital's share in OP Report (ADR-166), the
 * profit everywhere else. */
export function displayedProfit(row: ProfitReportRow, labels: ProfitLabels): number | null {
  return labels.hospitalShare ? hospitalShareOf(row) : row.profit;
}

/** The cost a profit table shows for a row: the doctor's part in OP Report (consultantCostOf;
 * "—" for a lab or file line), the full cost in every other report. */
export function displayedCost(row: Pick<ProfitReportRow, 'billingType' | 'cost' | 'doctorShare'>, labels: ProfitLabels): number | null {
  if (!labels.consultantShareOnly) return row.cost;
  return consultantCostOf(row);
}

/** OP Report, Profit Report and Today's Profit count only bills for OP and Emergency visits
 * (ADR-121, ADR-146) — IP, Day Care and Observation visits are billed through the same counter
 * but aren't outpatients. A bill whose visit type is unknown (its visit can't be found) is left
 * out too. */
export function onlyOpAccountBillings(billings: Billing[]): Billing[] {
  return billings.filter((billing) => billing.encounterType !== undefined && (OP_ENCOUNTER_TYPES as readonly string[]).includes(billing.encounterType));
}

/** A bill line's cost — the consultant's share for a consultation, a service's cost price
 * otherwise — after its discount, or null when unknown (see resolveItemCostPrice). The one rule
 * both OP Report and the Collection Summary split money by. */
export function resolveLineCost(item: BillingItem): { costPerUnit: number | null; cost: number | null; costDiscount: number } {
  const costPerUnit = resolveItemCostPrice(item);
  const charge = item.quantity * item.unitPrice;
  const fullCost = costPerUnit === null ? null : costPerUnit * item.quantity;
  // ADR-113: a consultation discount is shared by the consultant and the hospital in
  // proportion to their parts of the fee — the same percentage comes off both.
  const costDiscount =
    fullCost !== null && item.billingType === 'Consultation' && charge > 0 ? roundToPaise((fullCost * Math.min(item.discount, charge)) / charge) : 0;
  return { costPerUnit, cost: fullCost === null ? null : fullCost - costDiscount, costDiscount };
}

/** Voided invoices are excluded — discarded transactions, same treatment as the Income
 * report's getIncomeRows. */
export function getProfitRows(billings: Billing[], range: ReportDateRange): ProfitReportRow[] {
  const rows: ProfitReportRow[] = [];
  for (const billing of billings) {
    if (billing.isVoided) continue;
    const date = dateOnly(billing.createdAt);
    if (!inRange(date, range)) continue;

    for (const item of billing.items) {
      const serviceLabel = describeReportService(item);
      const { costPerUnit, cost, costDiscount } = resolveLineCost(item);
      const costSplit = resolveItemCostSplit(item);
      const charge = item.quantity * item.unitPrice;
      const profit = cost === null ? null : item.total - cost;
      const marginPercent = profit === null || item.total <= 0 ? null : Math.round((profit / item.total) * 100);

      rows.push({
        id: `${billing.id}-${item.id}`,
        invoiceId: billing.id,
        invoiceNumber: billing.invoiceNumber,
        date,
        createdAt: billing.createdAt,
        patientId: billing.patientId,
        patientName: billing.patientName,
        billingType: item.billingType as BillingType,
        serviceLabel,
        departmentId: item.departmentId,
        billedConsultantId: item.billedConsultantId,
        tokenLabel: item.tokenLabel,
        tokenQueue: item.tokenQueue,
        serviceCategoryId: item.billingType === 'Radiology' ? resolveDiagnosticServiceCategoryId(item.serviceId) : undefined,
        quantity: item.quantity,
        charge,
        discount: item.discount,
        revenue: item.total,
        costPerUnit,
        cost,
        costDiscount,
        doctorShare: costSplit ? costSplit.doctorShare * item.quantity : null,
        runningCost: costSplit ? costSplit.runningCost * item.quantity : null,
        profit,
        marginPercent,
      });
    }
  }
  // Latest bill first, to the minute (ADR-165); a bill's own lines keep their order (stable sort).
  return rows.sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt));
}

export interface ProfitTotals {
  /** Sum of `charge` — what was billed before discounts. */
  totalCharge: number;
  totalDiscount: number;
  totalRevenue: number;
  /** Sum of `revenue` only over rows with a known cost — the denominator overallMarginPercent
   * is computed against, since revenue with unknown cost has no profit figure to include. */
  revenueWithKnownCost: number;
  /** Revenue from rows where cost couldn't be resolved (Pharmacy, packages, or anything not
   * yet costed) — surfaced so a reader knows how much of Total Revenue this report's profit
   * figures don't yet cover, rather than that gap silently vanishing into a rounding error. */
  revenueWithUnknownCost: number;
  totalCost: number;
  /** OP Report's "Total Consultant Cost": the consultants' shares (ADR-141, ADR-161) plus the
   * scans' and injections' doctor's shares (consultantCostOf, ADR-183). */
  totalConsultantCost: number;
  /** Radiology's cost split (ADR-140), over rows that have one — a printout's totals row. */
  totalDoctorShare: number;
  totalRunningCost: number;
  totalProfit: number;
  /** OP Report's Hospital Cost total (hospitalShareOf, ADR-166), over rows whose doctor's part is known. */
  totalHospitalShare: number;
  /** Revenue of rows whose doctor's part isn't known — left out of totalHospitalShare. */
  revenueWithUnknownShare: number;
  overallMarginPercent: number | null;
}

/** The profit total a report shows — see displayedProfit. */
export function displayedTotalProfit(totals: Pick<ProfitTotals, 'totalProfit' | 'totalHospitalShare'>, labels: ProfitLabels): number {
  return labels.hospitalShare ? totals.totalHospitalShare : totals.totalProfit;
}

/** Revenue the shown figures don't cover: unknown share in OP Report, unknown cost elsewhere. */
export function displayedUnknownRevenue(totals: Pick<ProfitTotals, 'revenueWithUnknownCost' | 'revenueWithUnknownShare'>, labels: ProfitLabels): number {
  return labels.hospitalShare ? totals.revenueWithUnknownShare : totals.revenueWithUnknownCost;
}

/** The cost total a report shows — see displayedCost. */
export function displayedTotalCost(totals: Pick<ProfitTotals, 'totalCost' | 'totalConsultantCost'>, labels: ProfitLabels): number {
  return labels.consultantShareOnly ? totals.totalConsultantCost : totals.totalCost;
}

export function getProfitTotals(rows: ProfitReportRow[]): ProfitTotals {
  const totalCharge = rows.reduce((sum, row) => sum + row.charge, 0);
  const totalDiscount = rows.reduce((sum, row) => sum + row.discount, 0);
  const totalRevenue = rows.reduce((sum, row) => sum + row.revenue, 0);
  const knownCostRows = rows.filter((row) => row.cost !== null);
  const revenueWithKnownCost = knownCostRows.reduce((sum, row) => sum + row.revenue, 0);
  const totalCost = knownCostRows.reduce((sum, row) => sum + (row.cost ?? 0), 0);
  const totalConsultantCost = roundToPaise(rows.reduce((sum, row) => sum + (consultantCostOf(row) ?? 0), 0));
  const totalDoctorShare = rows.reduce((sum, row) => sum + (row.doctorShare ?? 0), 0);
  const totalRunningCost = rows.reduce((sum, row) => sum + (row.runningCost ?? 0), 0);
  const totalProfit = knownCostRows.reduce((sum, row) => sum + (row.profit ?? 0), 0);
  let totalHospitalShare = 0;
  let revenueWithUnknownShare = 0;
  for (const row of rows) {
    const share = hospitalShareOf(row);
    if (share === null) revenueWithUnknownShare += row.revenue;
    else totalHospitalShare += share;
  }
  const revenueWithUnknownCost = totalRevenue - revenueWithKnownCost;
  const overallMarginPercent = revenueWithKnownCost > 0 ? Math.round((totalProfit / revenueWithKnownCost) * 100) : null;

  return {
    totalCharge,
    totalDiscount,
    totalRevenue,
    revenueWithKnownCost,
    revenueWithUnknownCost,
    totalCost,
    totalConsultantCost,
    totalDoctorShare,
    totalRunningCost,
    totalProfit,
    totalHospitalShare: roundToPaise(totalHospitalShare),
    revenueWithUnknownShare: roundToPaise(revenueWithUnknownShare),
    overallMarginPercent,
  };
}

/** OP Report lists its heads in this order (ADR-171), the order the doctors read a visit in:
 * Consultation, Radiology, Procedure, Injection, Lab. A head not listed here (File) comes after
 * them. */
export const OP_REPORT_HEAD_ORDER: readonly BillingType[] = ['Consultation', 'Radiology', 'Procedure', 'Injection', 'Laboratory'];

/** A head's name as OP Report's sub-tabs say it: "Lab", not "Laboratory". */
const HEAD_LABELS: Partial<Record<BillingType, string>> = { Laboratory: 'Lab' };

export function headLabel(billingType: BillingType): string {
  return HEAD_LABELS[billingType] ?? billingType;
}

/** One head of OP Report's All Services list (ADR-171): its lines, latest first, and their subtotal. */
export interface ProfitHeadGroup {
  billingType: BillingType;
  label: string;
  rows: ProfitReportRow[];
  totals: ProfitTotals;
}

/** Splits rows into heads in OP_REPORT_HEAD_ORDER. Each head keeps the rows' own order (latest
 * first, ADR-165), and an unlisted head keeps the place it was first seen in. */
export function groupProfitRowsByHead(rows: ProfitReportRow[]): ProfitHeadGroup[] {
  const byHead = new Map<BillingType, ProfitReportRow[]>();
  for (const row of rows) {
    const headRows = byHead.get(row.billingType);
    if (headRows) headRows.push(row);
    else byHead.set(row.billingType, [row]);
  }
  const rank = (billingType: BillingType) => {
    const index = OP_REPORT_HEAD_ORDER.indexOf(billingType);
    return index === -1 ? OP_REPORT_HEAD_ORDER.length : index;
  };
  return [...byHead.entries()]
    .sort(([a], [b]) => rank(a) - rank(b))
    .map(([billingType, headRows]) => ({ billingType, label: headLabel(billingType), rows: headRows, totals: getProfitTotals(headRows) }));
}

/** Rows in invoice order, the oldest bill first, as OP Report prints them: by the bill's number
 * in the invoice sequence (invoiceSequenceNumber), not as text, so bill 8 comes before bill 57.
 * A bill's own lines keep their order. A row whose bill has no number in that format goes after
 * the numbered ones, oldest first. */
export function sortRowsByInvoiceAscending<T extends Pick<ProfitReportRow, 'invoiceNumber' | 'createdAt'>>(rows: readonly T[]): T[] {
  return rows
    .map((row, index) => ({ row, index, sequence: invoiceSequenceNumber(row.invoiceNumber) }))
    .sort((a, b) => {
      if (a.sequence !== null && b.sequence !== null) return a.sequence - b.sequence || a.index - b.index;
      if (a.sequence !== null) return -1;
      if (b.sequence !== null) return 1;
      return a.row.createdAt.localeCompare(b.row.createdAt) || a.index - b.index;
    })
    .map(({ row }) => row);
}

/** The money columns a profit table shows after Qty, as in ProfitTable and ProfitReportPrint:
 * Charge, Discount, Revenue, Doctor's share, Running cost, cost, profit, Margin — less the
 * hidden ones. `leading` is the columns before Charge (Date … Token, Qty) that a totals row's
 * label spans; Token only where the report shows it (ADR-200). */
/** OP Report's Grand Amount (ADR-202): the Total Amount (every line's charge) less the discount
 * given, i.e. what the patients were billed after discounts. */
export function grandAmount(totals: Pick<ProfitTotals, 'totalCharge' | 'totalDiscount'>): number {
  return roundToPaise(totals.totalCharge - totals.totalDiscount);
}

export function profitTableColumnCounts(hidden: HiddenProfitColumns, showCostSplit: boolean, showToken = false): { leading: number; total: number } {
  const leading = 8 + (showToken ? 1 : 0) - (['date', 'type', 'department', 'consultant'] as const).filter((column) => hidden[column]).length;
  const money = [!hidden.charge, true, !hidden.revenue, showCostSplit, showCostSplit && !hidden.runningCost, !hidden.cost, !hidden.profit, !hidden.margin].filter(Boolean).length;
  return { leading, total: leading + money };
}

/** OP Report's "Print Consultant Cost" (ADR-226): the printout as on screen, less Charge and
 * Hospital Cost, so only the Consultant Cost and the Discount are left of the money. The cost
 * column is the consultant's (consultantCostOf, with OP_REPORT_PROFIT_LABELS) on every
 * sub-report, so a scan's or an injection's doctor's share shows there as it does on All
 * Services (ADR-183), and the doctor's share and running cost columns stay out. */
export function consultantCostPrintColumns(hidden: HiddenProfitColumns): HiddenProfitColumns {
  return { ...hidden, charge: true, profit: true, revenue: true, runningCost: true, margin: true, cost: false };
}

/** A head's cost subtotal is "—" where its lines pay no consultant's share and the report's cost
 * is only that share (OP Report's Consultant Cost on Lab, Radiology and Injection), as its lines are. */
export function displayedGroupCost(group: Pick<ProfitHeadGroup, 'billingType' | 'totals'>, labels: ProfitLabels): number | null {
  // Lab and File heads have no doctor's part; Radiology and Injection add up their doctor's shares (ADR-183).
  if (labels.consultantShareOnly && !hasConsultantShare(group.billingType) && !hasPerformingDoctorShare(group.billingType)) return null;
  return displayedTotalCost(group.totals, labels);
}

/** Profit by service — only rows with a known cost contribute (see ProfitTotals'
 * revenueWithKnownCost for the same reasoning); a service that's never been costed simply
 * doesn't appear here rather than showing a misleading ₹0 profit bar. */
export function getProfitByTest(rows: ProfitReportRow[]): BreakdownRow[] {
  const totals = new Map<string, number>();
  for (const row of rows) {
    if (row.profit === null) continue;
    totals.set(row.serviceLabel, (totals.get(row.serviceLabel) ?? 0) + row.profit);
  }
  return Array.from(totals, ([label, amount]) => ({ label, amount })).sort((a, b) => b.amount - a.amount);
}

export interface ConsultantProfitRow {
  consultantId: string;
  /** Approved discounts on this consultant's consultation fees — `revenue` is already net of it. */
  discount: number;
  revenue: number;
  itemCount: number;
  /** null when none of this consultant's rows have a known cost yet (see ProfitReportRow.cost) —
   * kept alongside revenue rather than collapsed into it, same "unknown isn't zero" reasoning as
   * ProfitTotals. */
  cost: number | null;
  profit: number | null;
  marginPercent: number | null;
}

/** Revenue/cost/profit per consultant — Consultation-type rows only, the only BillingType
 * carrying consultant attribution at all. Grouped by `billedConsultantId`, not `consultantId`,
 * so a paid consultation still counts (see ProfitReportRow.billedConsultantId's own doc
 * comment). A Consultation row billed before this field existed has no billedConsultantId and
 * is simply excluded rather than grouped under a misleading "Unknown" bucket. */
export function getProfitByConsultant(rows: ProfitReportRow[]): ConsultantProfitRow[] {
  const totals = new Map<string, { discount: number; revenue: number; cost: number; hasCost: boolean; profit: number; itemCount: number }>();
  for (const row of rows) {
    if (row.billingType !== 'Consultation' || !row.billedConsultantId) continue;
    const entry = totals.get(row.billedConsultantId) ?? { discount: 0, revenue: 0, cost: 0, hasCost: false, profit: 0, itemCount: 0 };
    entry.discount += row.discount;
    entry.revenue += row.revenue;
    entry.itemCount += 1;
    if (row.cost !== null) {
      entry.cost += row.cost;
      entry.profit += row.profit ?? 0;
      entry.hasCost = true;
    }
    totals.set(row.billedConsultantId, entry);
  }
  return Array.from(totals, ([consultantId, t]) => ({
    consultantId,
    discount: t.discount,
    revenue: t.revenue,
    itemCount: t.itemCount,
    cost: t.hasCost ? t.cost : null,
    profit: t.hasCost ? t.profit : null,
    marginPercent: t.hasCost && t.revenue > 0 ? Math.round((t.profit / t.revenue) * 100) : null,
  })).sort((a, b) => b.revenue - a.revenue);
}

/** OP Report's own filter bar state (see ProfitReportFilters) — every field is
 * optional/unset meaning "don't narrow by this," so `{}` is the natural "no filters" value. */
export interface ProfitReportFilterState {
  /** The billing types picked in the filter bar (ADR-194) — a line of any one of them is listed.
   * Unset (or empty) means every type. */
  billingTypes?: ReportBillingType[];
  departmentId?: string;
  consultantId?: string;
  /** The Radiology OP Report's Category (ADR-200): only scans of this Diagnostic Category
   * (Digital X-ray, Cardiology, Ultrasound…). */
  scanCategoryId?: string;
  /** The Consultation OP Report's Service (ADR-242): only lines whose Service reads this
   * ("Regular", "Priority"…). */
  serviceLabel?: string;
  /** Lab Collection's Lab (ADR-286): only lines whose lab share goes to this one — an outside lab's
   * id, our own lab, or "not set". */
  labKey?: string;
  /** Case-insensitive substring match against service/package name, patient name, or invoice
   * number — one box standing in for a formal per-catalog service/package picker, since
   * diagnostic tests/services/consultation types live in separate Masters catalogs with no
   * single combined list to build a dropdown from. */
  search?: string;
}

/** The two BillingItem.billingType values with no dedicated billing-wizard card (see
 * BillingItem's own doc comment) — generated server-side only, still real line items a report
 * should be able to isolate. */
const SERVER_ONLY_BILLING_TYPES = ['Pharmacy', 'InpatientCharge'] as const;

/** Any line item's billing type — the six with a billing-wizard card and the two above. */
export type ReportBillingType = BillingItem['billingType'];

/** The Billing Type filter's choices, in the order it lists them (ADR-194). */
export const REPORT_BILLING_TYPES: readonly ReportBillingType[] = [...BILLING_TYPES, ...SERVER_ONLY_BILLING_TYPES];

const BILLING_TYPE_FILTER_LABELS: Record<ReportBillingType, string> = {
  Consultation: 'Consultation',
  Radiology: 'Radiology',
  Laboratory: 'Laboratory',
  Procedure: 'Procedure',
  Injection: 'Injection',
  File: 'File',
  Pharmacy: 'Pharmacy',
  InpatientCharge: 'Inpatient Charge',
};

export function billingTypeFilterLabel(billingType: ReportBillingType): string {
  return BILLING_TYPE_FILTER_LABELS[billingType] ?? billingType;
}

/** The picked billing types in the filter's own order, or undefined for none or every one —
 * ticking all of them is the same as "All types" (ADR-194). */
export function normalizeBillingTypes(picked: readonly ReportBillingType[]): ReportBillingType[] | undefined {
  const ordered = REPORT_BILLING_TYPES.filter((type) => picked.includes(type));
  return ordered.length === 0 || ordered.length === REPORT_BILLING_TYPES.length ? undefined : ordered;
}

/** "Type: Consultation, Radiology" for a report's heading and printout (ADR-194), or undefined
 * when no billing type is picked. */
export function billingTypesSummary(filters: Pick<ProfitReportFilterState, 'billingTypes'>): string | undefined {
  const picked = filters.billingTypes;
  return picked?.length ? `Type: ${picked.map(billingTypeFilterLabel).join(', ')}` : undefined;
}

/** What filterProfitRows reads from a row — shared by OP Report rows and Collection Summary rows. */
export type FilterableReportRow = Pick<ProfitReportRow, 'billingType' | 'departmentId' | 'billedConsultantId' | 'serviceLabel' | 'patientName' | 'invoiceNumber' | 'serviceCategoryId'>;

/** Applies the OP Report's filter bar on top of the date-ranged rows — plain
 * `.filter()`, no different in kind from the date-range filter `getProfitRows` already applies,
 * just a second pass so the date range and these filters stay independently reasoned about. */
export function filterProfitRows<T extends FilterableReportRow>(rows: T[], filters: ProfitReportFilterState): T[] {
  const search = filters.search?.trim().toLowerCase();
  return rows.filter((row) => {
    if (filters.billingTypes?.length && !filters.billingTypes.includes(row.billingType)) return false;
    if (filters.departmentId && row.departmentId !== filters.departmentId) return false;
    if (filters.consultantId && row.billedConsultantId !== filters.consultantId) return false;
    if (filters.scanCategoryId && row.serviceCategoryId !== filters.scanCategoryId) return false;
    if (filters.serviceLabel && row.serviceLabel !== filters.serviceLabel) return false;
    if (search) {
      const haystack = `${row.serviceLabel} ${row.patientName} ${row.invoiceNumber ?? ''}`.toLowerCase();
      if (!haystack.includes(search)) return false;
    }
    return true;
  });
}
