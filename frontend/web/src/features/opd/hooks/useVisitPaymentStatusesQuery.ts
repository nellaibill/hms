import { useQueries } from '@tanstack/react-query';
// Straight from the files, not the billing feature's index: that index exports PatientPicker,
// which uses this hook (ADR-181), and going through it would make an import cycle.
import { getInvoicesByPatientId } from '@/features/billing/apiBillingRepository';
import { getOverallPaymentStatus } from '@/features/billing/billingCalculations';
import { visitBillingStatus } from '@/features/billing/billingVisit';

export const OPD_PAYMENT_STATUSES = ['NotBilled', 'Pending', 'Paid'] as const;
export type OpdVisitPaymentStatus = (typeof OPD_PAYMENT_STATUSES)[number];
/** What the badge can show: a real status, 'OnHold' for a Pending visit whose unpaid bill has a
 * discount waiting for approval (no payment can be taken until it's decided, ADR-109), or a
 * placeholder while the invoice lookup is in flight ('Loading') or has failed ('Unavailable'). */
export type OpdVisitPaymentStatusDisplay = OpdVisitPaymentStatus | 'OnHold' | 'Cancelled' | 'Loading' | 'Unavailable';

/**
 * Payment status has no direct link to a specific OPD consultation — Billing only tracks
 * PatientId/VisitId (one invoice can cover several consultations from the same visit, e.g.
 * "Add another Consultant"), so this is computed per VISIT: Paid only once every non-voided
 * invoice for that visit is itself fully Paid, Pending once at least one non-voided invoice
 * exists but isn't, and NotBilled when no invoice has been raised for the visit at all.
 *
 * Composed client-side from the existing GET .../invoices/by-patient/{patientId} endpoint
 * (usePatientInvoicesQuery's own query key/repository function, so the cache is shared) rather
 * than a new batched backend endpoint: Billing's module already depends on Patients' (it
 * validates PatientId/VisitId at invoice-creation time), so the reverse — Patients' own
 * OpdQueryService calling into Billing — would be a circular project reference. One request
 * per unique patientId on the current page is the same accepted N+1-at-OPD-page-volumes
 * tradeoff OpdQueryService's own Department/Consultant lookups already make.
 *
 * `enabled` is false for a viewer without finance-billing.view (ADR-235): nothing is asked for
 * and every visit reads 'Unavailable', exactly what the refused lookups used to give.
 */
export function useVisitPaymentStatusesQuery(patientIds: string[], enabled = true) {
  const uniquePatientIds = enabled ? Array.from(new Set(patientIds)) : [];

  const results = useQueries({
    queries: uniquePatientIds.map((patientId) => ({
      queryKey: ['billings', 'by-patient', patientId],
      queryFn: () => getInvoicesByPatientId(patientId),
    })),
  });

  const isLoading = results.some((result) => result.isLoading);

  function getResult(patientId: string) {
    const index = uniquePatientIds.indexOf(patientId);
    return index >= 0 ? results[index] : undefined;
  }

  function getVisitInvoices(patientId: string, visitId: string) {
    return (getResult(patientId)?.data ?? []).filter((invoice) => invoice.visitId === visitId && !invoice.isVoided);
  }

  function getStatus(patientId: string, visitId: string): OpdVisitPaymentStatusDisplay {
    if (!enabled) return 'Unavailable';
    const result = getResult(patientId);
    // Until this patient's invoices have actually arrived (or if the lookup failed), the real
    // status is unknown — reporting 'NotBilled' here made already-paid visits briefly (or, on a
    // failed request, permanently) read as unbilled.
    if (!result || result.isPending) return 'Loading';
    if (result.isError) return 'Unavailable';
    // Same rule OPD Billing Entry's visit picker shows (ADR-117), except that a visit whose only
    // bills were cancelled says so ('Cancelled') rather than "Not Billed": the 25 Nov staging
    // test left a patient who had gone home reading as an ordinary unbilled visit (ADR-148).
    const status = visitBillingStatus(result.data ?? [], visitId);
    if (status === 'NotBilled' && (result.data ?? []).some((invoice) => invoice.visitId === visitId && invoice.isVoided && invoice.isReverted)) {
      return 'Cancelled';
    }
    return status;
  }

  /** The visit's unpaid invoices, oldest first — where a 'Pending' or 'OnHold' visit's payment
   * gets collected (Collect Payment on Invoice Detail). Empty for any other status. */
  function getUnpaidInvoiceIds(patientId: string, visitId: string): string[] {
    return getVisitInvoices(patientId, visitId)
      .filter((invoice) => getOverallPaymentStatus(invoice.items) !== 'Paid')
      .sort((a, b) => a.createdAt.localeCompare(b.createdAt))
      .map((invoice) => invoice.id);
  }

  return { getStatus, getUnpaidInvoiceIds, isLoading };
}
