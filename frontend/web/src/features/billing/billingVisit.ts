import type { PatientVisit, VisitConsultation } from '@hms/shared';
import { toLocalDateInputValue } from '@/lib/reportDateRange';
import { getOverallPaymentStatus } from './billingCalculations';
import type { Billing } from './types';

/** Where a visit's billing stands: no live bill yet, every live bill paid, or something still
 * owed — 'OnHold' when that bill's discount is waiting for approval (ADR-109). */
export type VisitBillingStatus = 'NotBilled' | 'Pending' | 'OnHold' | 'Paid';

export function visitBillingStatus(invoices: Billing[], visitId: string): VisitBillingStatus {
  const visitInvoices = invoices.filter((invoice) => invoice.visitId === visitId && !invoice.isVoided);
  if (visitInvoices.length === 0) return 'NotBilled';
  const unpaid = visitInvoices.filter((invoice) => getOverallPaymentStatus(invoice.items) !== 'Paid');
  if (unpaid.length === 0) return 'Paid';
  return unpaid.some((invoice) => invoice.discountStatus === 'Pending') ? 'OnHold' : 'Pending';
}

/** A consultant whose consultation is already on a live bill for the visit (ADR-229). */
export interface BilledConsultation {
  consultantId: string;
  invoiceNumber: string;
}

/**
 * ADR-229: which of `consultantIds` already have their consultation on a live bill (not
 * cancelled or voided — paid or not) for `visitId`, each once, with the first bill that has it.
 * A consultant's consultation is billed once per visit, so these can't be billed again. A paid
 * line's consultantId is cleared, so billedConsultantId is read first.
 */
export function consultationsAlreadyBilled(invoices: Billing[], visitId: string, consultantIds: readonly string[]): BilledConsultation[] {
  const found = new Map<string, string>();
  const visitInvoices = invoices.filter((invoice) => !invoice.isVoided && invoice.visitId === visitId).sort((a, b) => a.createdAt.localeCompare(b.createdAt));
  for (const invoice of visitInvoices) {
    for (const item of invoice.items) {
      const consultantId = item.billedConsultantId ?? item.consultantId;
      if (item.billingType === 'Consultation' && consultantId && consultantIds.includes(consultantId) && !found.has(consultantId)) {
        found.set(consultantId, invoice.invoiceNumber ?? invoice.id);
      }
    }
  }
  return [...found].map(([consultantId, invoiceNumber]) => ({ consultantId, invoiceNumber }));
}

/** The local calendar day a visit was recorded on (YYYY-MM-DD), to compare with today's. */
export function visitDay(visit: Pick<PatientVisit, 'createdAt'>): string {
  return toLocalDateInputValue(new Date(visit.createdAt));
}

/** The local calendar day a doctor sees the patient on the visit (YYYY-MM-DD); the visit's own
 * day when the appointment time isn't known. */
function appointmentDay(visit: PatientVisit, consultation: VisitConsultation): string {
  return consultation.appointmentTime ? toLocalDateInputValue(new Date(consultation.appointmentTime)) : visitDay(visit);
}

/**
 * ADR-252: whether a new consultation billed on `visit` stays on it — the server's
 * PatientVisitService.IsCurrentVisit. Yes when a doctor on it is seen today or later, or, with no
 * doctor on it, when it was recorded today. An earlier day's visit doesn't take it, even with
 * the same doctor: a returning patient's consultation is today's.
 */
export function isCurrentVisit(visit: PatientVisit, today: string): boolean {
  const live = visit.consultations.filter((consultation) => consultation.status !== 'Cancelled');
  return live.length > 0 ? live.some((consultation) => appointmentDay(visit, consultation) >= today) : visitDay(visit) === today;
}

/**
 * ADR-252: the visit the server saves this bill's consultations on, so the ADR-229 check looks
 * at the same visit — the server's PatientVisitService.ResolveCounterVisitAsync. The billing
 * visit when it isn't OP or is current. Otherwise (a patient back on a later day) today's OP
 * visit that already has one of these doctors seen today; undefined when there's none, since the
 * server then records today's visit, with nothing billed on it yet.
 */
export function consultationVisitId(visits: PatientVisit[], billingVisit: PatientVisit, consultantIds: readonly string[], today: string): string | undefined {
  if (billingVisit.visitType !== 'OP' || isCurrentVisit(billingVisit, today)) return billingVisit.visitId;
  return visits.find(
    (visit) =>
      visit.visitType === 'OP' &&
      visit.consultations.some(
        (consultation) => consultation.status !== 'Cancelled' && consultantIds.includes(consultation.consultantId) && appointmentDay(visit, consultation) === today,
      ),
  )?.visitId;
}

export interface BillingVisitChoice {
  /** The visit the bill will be saved against; undefined until one is chosen or when the
   * patient has no visit. */
  visit: PatientVisit | undefined;
  /** More than one of today's visits isn't paid yet, so the counter must say which one it's
   * billing — guessing put one doctor's fee on another's visit (ADR-117). */
  needsChoice: boolean;
}

/**
 * Which visit OPD Billing Entry bills (ADR-117): the one asked for (picked on the page, or
 * ?visitId= from the OPD "Payment required" pop-up); otherwise today's only unpaid visit; when
 * today has more than one unpaid visit, none until the counter picks one; otherwise the newest
 * visit. `visits` is newest first, as the API returns them.
 */
export function chooseBillingVisit(
  visits: PatientVisit[],
  invoices: Billing[],
  requestedVisitId: string | null,
  today: string,
): BillingVisitChoice {
  const requested = requestedVisitId ? visits.find((visit) => visit.visitId === requestedVisitId) : undefined;
  if (requested) return { visit: requested, needsChoice: false };

  const unpaidToday = visits.filter((visit) => visitDay(visit) === today && visitBillingStatus(invoices, visit.visitId) !== 'Paid');
  if (unpaidToday.length === 1) return { visit: unpaidToday[0], needsChoice: false };
  if (unpaidToday.length > 1) return { visit: undefined, needsChoice: true };
  return { visit: visits[0], needsChoice: false };
}
