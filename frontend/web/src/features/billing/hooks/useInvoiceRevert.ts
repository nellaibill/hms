import type { InvoiceRevertRequestListQuery, InvoiceRevertStatusResponse } from '@hms/shared';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';

/** OP bill revert requests (ADR-106). Every key sits under 'billings', so the invoice queries
 * and these refresh together once a revert is requested or decided. */
export const invoiceRevertStatusQueryKey = (invoiceId: string) => ['billings', 'revert-status', invoiceId] as const;
export const revertRequestsQueryKey = (query: InvoiceRevertRequestListQuery) => ['billings', 'revert-requests', query] as const;
export const pendingRevertCountQueryKey = ['billings', 'revert-requests', 'pending-count'] as const;
export const revertReasonSuggestionsQueryKey = ['billings', 'revert-reasons'] as const;

/** Same check-back as the header's Tasks menu (ADR-267), so a request raised at another counter
 * turns up on the Accounts pages without a reload. */
const REQUESTS_POLL_MS = 30_000;

function hasPendingRequest(status: InvoiceRevertStatusResponse | undefined): boolean {
  return status?.requests.some((request) => request.status === 'Pending') ?? false;
}

export function useInvoiceRevertStatusQuery(invoiceId: string | undefined) {
  const queryClient = useQueryClient();
  return useQuery({
    queryKey: invoiceRevertStatusQueryKey(invoiceId ?? ''),
    queryFn: async () => {
      const wasPending = hasPendingRequest(queryClient.getQueryData<InvoiceRevertStatusResponse>(invoiceRevertStatusQueryKey(invoiceId as string)));
      const status = await billingApi.getInvoiceRevertStatus(invoiceId as string);
      // Decided on another screen: the bill itself changed too (cancelled or kept), so reload it.
      if (wasPending && !hasPendingRequest(status)) void queryClient.invalidateQueries({ queryKey: ['billings', 'detail', invoiceId] });
      return status;
    },
    enabled: Boolean(invoiceId),
    // ADR-267: same 15 s check-back as a pending discount (useInvoiceDiscountStatusQuery), so the
    // counter sees the Super Admin's decision without reloading.
    refetchInterval: (query) => (hasPendingRequest(query.state.data) ? 15_000 : false),
  });
}

/** True while this bill has a revert request waiting for a decision — no payment is taken until
 * then (ADR-118): money collected meanwhile dropped out of every report once the revert was
 * approved, with no refund shown for it. */
export function useIsRevertPending(invoiceId: string | undefined): boolean {
  const { data: status } = useInvoiceRevertStatusQuery(invoiceId);
  return hasPendingRequest(status);
}

export function useRevertRequestsQuery(query: InvoiceRevertRequestListQuery) {
  return useQuery({
    queryKey: revertRequestsQueryKey(query),
    queryFn: () => billingApi.getRevertRequests(query),
    placeholderData: (previous) => previous,
    refetchInterval: REQUESTS_POLL_MS,
  });
}

export function usePendingRevertCountQuery(enabled = true) {
  return useQuery({
    queryKey: pendingRevertCountQueryKey,
    queryFn: () => billingApi.getPendingRevertRequestCount(),
    enabled,
    refetchInterval: REQUESTS_POLL_MS,
  });
}

function useInvalidateBillings() {
  const queryClient = useQueryClient();
  return () => queryClient.invalidateQueries({ queryKey: ['billings'] });
}

/** Reasons this hospital has given for reverts before, most-used first — the Request Revert
 * dialog's suggestions. Same rules as useDiscountReasonSuggestionsQuery. */
export function useRevertReasonSuggestionsQuery() {
  return useQuery({
    queryKey: revertReasonSuggestionsQueryKey,
    queryFn: () => billingApi.getRevertReasonSuggestions(20),
    staleTime: 5 * 60_000,
    retry: false,
  });
}

export function useRequestInvoiceRevertMutation() {
  const invalidate = useInvalidateBillings();
  return useMutation({
    mutationFn: ({ invoiceId, reason }: { invoiceId: string; reason: string }) => billingApi.requestInvoiceRevert(invoiceId, { reason }),
    onSuccess: invalidate,
  });
}

export function useApproveRevertRequestMutation() {
  const invalidate = useInvalidateBillings();
  return useMutation({
    mutationFn: ({ id, notes }: { id: string; notes?: string }) => billingApi.approveRevertRequest(id, { notes: notes || null }),
    onSuccess: invalidate,
  });
}

export function useRejectRevertRequestMutation() {
  const invalidate = useInvalidateBillings();
  return useMutation({
    mutationFn: ({ id, notes }: { id: string; notes: string }) => billingApi.rejectRevertRequest(id, { notes }),
    onSuccess: invalidate,
  });
}
