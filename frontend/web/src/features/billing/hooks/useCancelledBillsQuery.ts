import { useQuery } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';
import { localDateRangeToInstants } from './useCollectionsQuery';

/** Bills whose cancellation was approved between two hospital (IST) dates, inclusive — the
 * Cancelled Bills report (ADR-188). Under 'billings', so it refreshes with the invoice queries
 * once a cancellation is approved. */
export function useCancelledBillsQuery(range: { from: string; to: string }) {
  return useQuery({
    queryKey: ['billings', 'cancelled-bills', range.from, range.to],
    queryFn: () => {
      const instants = localDateRangeToInstants(range.from, range.to);
      return billingApi.getCancelledBills(instants.from, instants.to);
    },
    enabled: Boolean(range.from && range.to && range.from <= range.to),
  });
}
