import type { UpdateInvoiceRequest } from '@hms/shared';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';
import { updateInvoice } from '../apiBillingRepository';
import type { Billing } from '../types';

/** Bill editing (ADR-193). The key sits under 'billings', so it refreshes with every invoice
 * query once a bill is edited, paid, discounted or cancelled. */
export const invoiceEditStatusQueryKey = (invoiceId: string) => ['billings', 'edit-status', invoiceId] as const;

/** Whether the bill can be edited now, and how far — see InvoiceEditStatusResponse. */
export function useInvoiceEditStatusQuery(invoiceId: string | undefined, enabled = true) {
  return useQuery({
    queryKey: invoiceEditStatusQueryKey(invoiceId ?? ''),
    queryFn: () => billingApi.getInvoiceEditStatus(invoiceId as string),
    enabled: enabled && Boolean(invoiceId),
  });
}

/** Saves an edit and returns the bill as it now reads (carrying the visit's OP No when the edit
 * put it on a visit whose consultation is paid). */
export function useUpdateInvoiceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ invoiceId, request }: { invoiceId: string; request: UpdateInvoiceRequest }): Promise<Billing> => updateInvoice(invoiceId, request),
    // A moved bill changes both patients' visits' payment status, and the lab order follows it.
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['billings'] }),
        queryClient.invalidateQueries({ queryKey: ['patient-visits'] }),
        queryClient.invalidateQueries({ queryKey: ['labOrders'] }),
      ]),
  });
}
