import { useQuery } from '@tanstack/react-query';
import { getInvoicesByPatientId } from '../apiBillingRepository';

/** `enabled` is false for a viewer without finance-billing.view (ADR-235), so the patient page
 * doesn't ask for bills the server would refuse. */
export function usePatientInvoicesQuery(patientId: string | undefined, enabled = true) {
  return useQuery({
    queryKey: ['billings', 'by-patient', patientId],
    queryFn: () => getInvoicesByPatientId(patientId as string),
    enabled: Boolean(patientId) && enabled,
  });
}
