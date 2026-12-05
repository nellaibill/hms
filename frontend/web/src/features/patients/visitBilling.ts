import type { PatientVisit } from '@hms/shared';
import { RECEPTION_BILLING_PATH } from '@/config/navigation';

/**
 * Where reception goes once a visit is saved (ADR-189): straight to OPD Billing Entry for that
 * patient, with the new visit chosen as the one being billed — the visit is added so the patient
 * can be billed for it, and the OP No only comes with the consultation fee (ADR-103). Opened at
 * Reception's own billing address, so the sidebar keeps Reception highlighted (ADR-180).
 *
 * Only OP and Emergency visits are billed at the OPD counter (OP Accounts, ADR-146). An IP, Day
 * Care or Observation visit is billed through its admission, so it gets no billing path (null).
 */
export function billingPathAfterVisit(patientId: string, visit: Pick<PatientVisit, 'visitId' | 'visitType'>): string | null {
  if (visit.visitType !== 'OP' && visit.visitType !== 'Emergency') return null;
  const params = new URLSearchParams({ patientId, visitId: visit.visitId });
  return `${RECEPTION_BILLING_PATH}?${params.toString()}`;
}

/** The permission the billing page needs to save a bill — without it reception stays on the
 * patient, as before (there's nothing they could do on the billing page). */
export const VISIT_BILLING_PERMISSION = 'finance-billing.create';

/** How long the "Visit recorded" toast stays when saving the visit opens billing: shorter than
 * the usual 8s (docs/DesignSystem.md §16 exception), since it sits over the billing summary's
 * Collect Payment button and the billing page already shows the visit. */
export const VISIT_TO_BILLING_TOAST_MS = 2000;
