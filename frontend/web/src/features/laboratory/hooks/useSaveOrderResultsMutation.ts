import { useMutation, useQueryClient } from '@tanstack/react-query';
import { saveOrderResults } from '../apiLaboratoryRepository';
import type { SaveOrderResultsRequest } from '../types';

/** Result-entry-only save (ADR-206): every line of one template form in one call. */
export function useSaveOrderResultsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ orderId, request }: { orderId: string; request: SaveOrderResultsRequest }) => saveOrderResults(orderId, request),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['labOrders'] }),
  });
}
