import { describeReportService, resolveItemCostSplit, type BillingType, type CollectionPayment } from '@/features/billing';
import { toLocalDateInputValue } from '@/lib/reportDateRange';
import { resolveLineConsultantShare, roundToPaise } from './profitReport';

/** One payment, split into the consultant's and the hospital's share (ADR-125). */
export interface CollectionReportRow {
  id: string;
  /** The local calendar day the money was taken (YYYY-MM-DD). */
  date: string;
  paidAt: string;
  amount: number;
  method: string;
  invoiceId: string;
  invoiceNumber?: string;
  /** An IP advance on the day it was taken (ADR-257): money with no bill yet. */
  ipAdvance: boolean;
  patientId: string;
  patientName: string;
  billingType: BillingType;
  serviceLabel: string;
  departmentId?: string;
  billedConsultantId?: string;
  /** The consultant's part of this payment — the line's cost (what OP Report calls Consultant
   * Cost) in proportion to how much of the line this payment covered. Null when the line's cost
   * isn't known (an uncosted service, a package, Pharmacy). */
  consultantAmount: number | null;
  /** amount − consultantAmount; null whenever consultantAmount is. */
  hospitalAmount: number | null;
  /** The doctor's part of a scan (ADR-167) or injection (ADR-172) payment: all of `amount` is the
   * doctor's, shown on the "Scan doctor" or "Injection doctor" row rather than under the billed
   * consultant (for a scan usually the referring one; for an injection, ADR-191, the one picked
   * at billing, or none on an older line). */
  performingDoctor?: PerformingDoctor;
}

/** Whose doctor's share a Collection Summary row holds when the bill line doesn't name that
 * doctor: whoever does or reports a scan (ADR-167), or gives an injection (ADR-172). */
export type PerformingDoctor = 'scan' | 'injection';

/** The Collection Summary's name for each such doctor. */
export const PERFORMING_DOCTOR_LABELS: Record<PerformingDoctor, string> = { scan: 'Scan doctor', injection: 'Injection doctor' };

/** The Collection Summary's day-wise columns, in OP Report's sub-menu order with Lab last
 * (ADR-159/164); every other billing type falls under "Other". */
export const COLLECTION_HEADS = ['Consultation', 'Radiology', 'Procedure', 'Injection', 'Laboratory'] as const;
export type CollectionHead = (typeof COLLECTION_HEADS)[number] | 'Other';

export function collectionHeadOf(billingType: BillingType): CollectionHead {
  return (COLLECTION_HEADS as readonly string[]).includes(billingType) ? (billingType as CollectionHead) : 'Other';
}

/** Keeps the payments whose bill's encounter type is one of `encounterTypes` — each Accounts
 * category's Collection Summary (ADR-134): OP and Emergency visits under OP Accounts, like OP
 * Report (ADR-146), and IP, Day Care and Observation under IP Accounts. A payment whose
 * encounter type is unknown is left out. */
export function paymentsForEncounterTypes(payments: CollectionPayment[], encounterTypes: readonly string[]): CollectionPayment[] {
  return payments.filter((payment) => payment.encounterType !== undefined && encounterTypes.includes(payment.encounterType));
}

/** Splits every payment by the same rule OP Report splits a line (resolveLineConsultantShare):
 * the line's cost is the consultant's — on a procedure billed with a doctor's charge, just that
 * charge (ADR-161) — and the rest the hospital's. A part-payment takes the same share of
 * each, so the consultant's and hospital's amounts always add up to what was collected. A
 * Laboratory, Radiology, Injection or File line pays the billed consultant nothing
 * (ADR-141/166): all of it is the hospital's, except a scan's or an injection's doctor's share,
 * which is its own row (ADR-167/172).
 *
 * An IP advance counts on the day it was taken (ADR-257); a final-bill line it later paid is
 * left out, so that money isn't counted twice. */
export function getCollectionRows(payments: CollectionPayment[]): CollectionReportRow[] {
  return payments.filter((payment) => payment.source !== 'FromIpAdvance').flatMap((payment): CollectionReportRow[] => {
    const { item } = payment;
    const row: CollectionReportRow = {
      id: payment.paymentId,
      date: toLocalDateInputValue(new Date(payment.paidAt)),
      paidAt: payment.paidAt,
      amount: payment.amount,
      method: payment.method,
      invoiceId: payment.invoiceId,
      invoiceNumber: payment.invoiceNumber,
      ipAdvance: payment.source === 'IpAdvance',
      patientId: payment.patientId,
      patientName: payment.patientName,
      billingType: item.billingType as BillingType,
      serviceLabel: describeReportService(item),
      departmentId: item.departmentId,
      billedConsultantId: item.billedConsultantId,
      consultantAmount: null,
      hospitalAmount: null,
    };
    // A ₹0 line can still carry a cost (e.g. a fully discounted consultation); with nothing
    // collected there is nothing to split, so the doctor's part is 0, not a division by 0.
    const partOfPayment = (lineShare: number) => (item.total > 0 ? roundToPaise((payment.amount * lineShare) / item.total) : 0);

    const performingDoctor: PerformingDoctor | undefined =
      item.billingType === 'Radiology' ? 'scan' : item.billingType === 'Injection' ? 'injection' : undefined;
    // ADR-167/172: a scan's or an injection's doctor's share is the doctor's, as on OP Report
    // (ADR-166), but not the billed consultant's (ADR-141/191) — so it becomes
    // its own row, on the "Scan doctor" or "Injection doctor" line, and the rest stays the
    // hospital's under the billed consultant. A scan's split is unknown until it is costed; an
    // injection with no cost set is all the hospital's (ADR-166), as below.
    const split = performingDoctor ? resolveItemCostSplit(item) : null;
    if (performingDoctor === 'scan' && !split) return [row];
    if (performingDoctor && split) {
      const doctorPart = partOfPayment(split.doctorShare * item.quantity);
      const hospitalPart = roundToPaise(payment.amount - doctorPart);
      const hospitalRow = { ...row, amount: hospitalPart, consultantAmount: 0, hospitalAmount: hospitalPart };
      if (doctorPart === 0) return [hospitalRow];
      return [
        hospitalRow,
        { ...row, id: `${row.id}-${performingDoctor}-doctor`, amount: doctorPart, consultantAmount: doctorPart, hospitalAmount: 0, performingDoctor },
      ];
    }

    // The consultant's share: the line's cost, or a procedure's doctor's charge (ADR-161).
    const share = resolveLineConsultantShare(item);
    const consultantAmount = share === null ? null : partOfPayment(share);
    return [{ ...row, consultantAmount, hospitalAmount: consultantAmount === null ? null : roundToPaise(payment.amount - consultantAmount) }];
  });
}

/** Totals for a set of collection rows. Consultant and hospital amounts only cover rows whose
 * cost is known; `collectedWithUnknownCost` is the rest, so the gap is shown, not hidden. */
export interface CollectionTotals {
  collected: number;
  consultantAmount: number;
  hospitalAmount: number;
  collectedWithUnknownCost: number;
  /** Payment records: one per bill line paid, so a three-line bill paid at once is three. */
  payments: number;
  /** Distinct bills the money came from - what the counter thinks of as payments. */
  bills: number;
  /** IP advances taken (ADR-257) - money with no bill yet, so not among `bills`. */
  ipAdvances: number;
}

export function sumCollections(rows: CollectionReportRow[]): CollectionTotals {
  // A scan's or injection's doctor's part is a second row (ADR-167/172), not a second payment.
  const payments = rows.filter((row) => !row.performingDoctor).length;
  const bills = new Set(rows.filter((row) => !row.ipAdvance).map((row) => row.invoiceId)).size;
  const ipAdvances = rows.filter((row) => row.ipAdvance && !row.performingDoctor).length;
  const totals: CollectionTotals = { collected: 0, consultantAmount: 0, hospitalAmount: 0, collectedWithUnknownCost: 0, payments, bills, ipAdvances };
  for (const row of rows) {
    totals.collected += row.amount;
    if (row.consultantAmount === null || row.hospitalAmount === null) totals.collectedWithUnknownCost += row.amount;
    else {
      totals.consultantAmount += row.consultantAmount;
      totals.hospitalAmount += row.hospitalAmount;
    }
  }
  totals.collected = roundToPaise(totals.collected);
  totals.consultantAmount = roundToPaise(totals.consultantAmount);
  totals.hospitalAmount = roundToPaise(totals.hospitalAmount);
  totals.collectedWithUnknownCost = roundToPaise(totals.collectedWithUnknownCost);
  return totals;
}

/** Money taken per payment method (Cash, Upi, Card, BankTransfer), largest first. */
export function getCollectionsByMethod(rows: CollectionReportRow[]): { method: string; amount: number }[] {
  const byMethod = new Map<string, number>();
  for (const row of rows) byMethod.set(row.method, (byMethod.get(row.method) ?? 0) + row.amount);
  return [...byMethod].map(([method, amount]) => ({ method, amount: roundToPaise(amount) })).sort((a, b) => b.amount - a.amount);
}

/** Section 1 — one row per day with money taken, oldest first: the amount per head, the
 * consultant's and hospital's parts of it, and the total. Like CollectionTotals, the two parts
 * cover only payments whose cost is known, so they fall short of total when one isn't. */
export interface DailyCollectionRow {
  date: string;
  byHead: Record<CollectionHead, number>;
  consultantAmount: number;
  hospitalAmount: number;
  total: number;
}

function emptyHeads(): Record<CollectionHead, number> {
  return { Consultation: 0, Radiology: 0, Procedure: 0, Injection: 0, Laboratory: 0, Other: 0 };
}

export function getDailyCollections(rows: CollectionReportRow[]): DailyCollectionRow[] {
  const byDate = new Map<string, DailyCollectionRow>();
  for (const row of rows) {
    const day = byDate.get(row.date) ?? { date: row.date, byHead: emptyHeads(), consultantAmount: 0, hospitalAmount: 0, total: 0 };
    day.byHead[collectionHeadOf(row.billingType)] += row.amount;
    if (row.consultantAmount !== null && row.hospitalAmount !== null) {
      day.consultantAmount += row.consultantAmount;
      day.hospitalAmount += row.hospitalAmount;
    }
    day.total += row.amount;
    byDate.set(row.date, day);
  }
  return [...byDate.values()]
    .map((day) => ({
      date: day.date,
      consultantAmount: roundToPaise(day.consultantAmount),
      hospitalAmount: roundToPaise(day.hospitalAmount),
      total: roundToPaise(day.total),
      byHead: Object.fromEntries(Object.entries(day.byHead).map(([head, amount]) => [head, roundToPaise(amount)])) as Record<CollectionHead, number>,
    }))
    .sort((a, b) => a.date.localeCompare(b.date));
}

/** The day-wise table's totals row. */
export function sumDailyCollections(days: DailyCollectionRow[]): Omit<DailyCollectionRow, 'date'> {
  const byHead = emptyHeads();
  let consultantAmount = 0;
  let hospitalAmount = 0;
  let total = 0;
  for (const day of days) {
    for (const head of Object.keys(byHead) as CollectionHead[]) byHead[head] += day.byHead[head];
    consultantAmount += day.consultantAmount;
    hospitalAmount += day.hospitalAmount;
    total += day.total;
  }
  for (const head of Object.keys(byHead) as CollectionHead[]) byHead[head] = roundToPaise(byHead[head]);
  return { byHead, consultantAmount: roundToPaise(consultantAmount), hospitalAmount: roundToPaise(hospitalAmount), total: roundToPaise(total) };
}

/** Section 2 (and each head in section 3) — one row per consultant. `consultantId` is undefined
 * for lines billed without one (Injection, File). */
export interface ConsultantCollectionRow extends CollectionTotals {
  consultantId?: string;
  /** The "Scan doctor" or "Injection doctor" row: those doctors' shares (ADR-167/172). */
  performingDoctor?: PerformingDoctor;
}

const performingDoctorKey = (doctor: PerformingDoctor) => `#${doctor}-doctor`;
const PERFORMING_DOCTOR_BY_KEY = new Map<string, PerformingDoctor>(
  (Object.keys(PERFORMING_DOCTOR_LABELS) as PerformingDoctor[]).map((doctor) => [performingDoctorKey(doctor), doctor]),
);

/** Rows grouped by billed consultant, largest collection first; a scan's doctor's part on its own
 * "Scan doctor" row (ADR-167) and an injection's on an "Injection doctor" row (ADR-172); the
 * no-consultant row last. */
export function getConsultantCollections(rows: CollectionReportRow[]): ConsultantCollectionRow[] {
  const byConsultant = new Map<string, CollectionReportRow[]>();
  for (const row of rows) {
    const key = row.performingDoctor ? performingDoctorKey(row.performingDoctor) : (row.billedConsultantId ?? '');
    byConsultant.set(key, [...(byConsultant.get(key) ?? []), row]);
  }
  // Consultants first, then the Scan doctor and Injection doctor rows (ADR-167/172), then lines
  // with no consultant.
  const rank = (row: ConsultantCollectionRow) => (row.performingDoctor ? 1 : row.consultantId ? 0 : 2);
  return [...byConsultant]
    .map(([key, group]): ConsultantCollectionRow => {
      const performingDoctor = PERFORMING_DOCTOR_BY_KEY.get(key);
      return performingDoctor ? { performingDoctor, ...sumCollections(group) } : { consultantId: key || undefined, ...sumCollections(group) };
    })
    .sort((a, b) => rank(a) - rank(b) || b.collected - a.collected);
}

/** Section 3 — one block per billing type (Consultation, Radiology, Procedure, Injection, Lab,
 * File, …) in that order (ADR-164), each with its consultants and a subtotal. */
export interface HeadCollectionSection {
  billingType: BillingType;
  consultants: ConsultantCollectionRow[];
  subtotal: CollectionTotals;
}

// Server-generated lines (Pharmacy, InpatientCharge) aren't in the web BillingType union, but a
// payment can still be for one, so the order is by name.
const HEAD_ORDER: string[] = ['Consultation', 'Radiology', 'Procedure', 'Injection', 'Laboratory', 'File', 'Pharmacy', 'InpatientCharge'];

export function getHeadCollections(rows: CollectionReportRow[]): HeadCollectionSection[] {
  const others = rows.filter((row) => !HEAD_ORDER.includes(row.billingType));
  return [...HEAD_ORDER.map((billingType) => rows.filter((row) => row.billingType === billingType)), others]
    .filter((group) => group.length > 0)
    .map((group) => ({ billingType: group[0].billingType, consultants: getConsultantCollections(group), subtotal: sumCollections(group) }));
}
