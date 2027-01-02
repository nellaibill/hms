import { useMutation, useQueryClient } from '@tanstack/react-query';
import { admissionsApi } from '../../../../services/apiClient';

export function useGenerateFinalBillMutation(admissionId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => admissionsApi.postFinalBill(admissionId),
    // Refetch the admission so admission.finalInvoiceId flips the Billing tab from
    // "Generate" to "View" without a manual reload — mirrors useAdmissionQuery's own key. The
    // advances can't be edited any more (ADR-290), so they are refetched too.
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: ['ipd', 'admissions', 'detail', admissionId] }),
        queryClient.invalidateQueries({ queryKey: ['ipd', 'admissions', 'advances', admissionId] }),
      ]),
  });
}
