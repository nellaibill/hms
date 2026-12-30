import type { RadiologyListItem } from '@hms/shared';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';

/** ADR-211: the scan room's "Complete scan" — marks the scan done, then the Radiology list
 * reloads so its Scan Status column shows it, and so do the bill queries ('billings', which
 * hold Edit Bill's and Cancel's status): the bill is now locked for all but a Super Admin
 * (ADR-212). */
export function useCompleteScanMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (scan: Pick<RadiologyListItem, 'invoiceId' | 'invoiceLineItemId'>) => billingApi.completeScan(scan.invoiceId, scan.invoiceLineItemId),
    onSuccess: () =>
      Promise.all([queryClient.invalidateQueries({ queryKey: ['radiology', 'lines'] }), queryClient.invalidateQueries({ queryKey: ['billings'] })]),
  });
}
