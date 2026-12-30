import { useQuery } from '@tanstack/react-query';
import { getLabOrderBill } from '../apiLaboratoryRepository';

export const labOrderBillQueryKey = (id: string | undefined) => ['labOrders', 'bill', id] as const;

/** ADR-219: the lab order's bill — its lab tests, what each costs and whether it is paid. Off for
 * an order with no bill (an IPD ward order). */
export function useLabOrderBillQuery(id: string | undefined, hasBill: boolean) {
  return useQuery({
    queryKey: labOrderBillQueryKey(id),
    queryFn: () => getLabOrderBill(id as string),
    enabled: Boolean(id) && hasBill,
  });
}
