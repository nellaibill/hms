import { useQueryClient, type Query, type QueryClient } from '@tanstack/react-query';
import { useCallback, useState, useSyncExternalStore } from 'react';

/**
 * The Refresh button on every Accounts and Finance page (ADR-267). Without it the page's data
 * reloaded only after a browser event (the tab hidden and shown again, the network coming back)
 * or after leaving the page and coming back, so bills made at another counter didn't show.
 */

/** What Accounts pages show: hospital bills (under 'billings') and pharmacy bills and reports
 * (under 'pharmacy'). Masters, patients and the rest are left alone. */
function isAccountsData(query: Query): boolean {
  const root = query.queryKey[0];
  return root === 'billings' || root === 'pharmacy';
}

const refreshListeners = new Set<() => void>();

/** Runs `listener` on each Refresh click: report pages use it to bring dates still at the default
 * up to today's (useReportFilters). Returns the unsubscribe. */
export function onAccountsRefresh(listener: () => void): () => void {
  refreshListeners.add(listener);
  return () => {
    refreshListeners.delete(listener);
  };
}

/** When the figures on screen were loaded: the oldest of the page's queries, so "Updated" never
 * claims fresher figures than the oldest shown. 0 until one has loaded. */
function oldestDataUpdatedAt(queryClient: QueryClient): number {
  let oldest = 0;
  for (const query of queryClient.getQueryCache().findAll({ type: 'active', predicate: isAccountsData })) {
    const updatedAt = query.state.dataUpdatedAt;
    if (updatedAt > 0 && (oldest === 0 || updatedAt < oldest)) oldest = updatedAt;
  }
  return oldest;
}

export function useAccountsRefresh() {
  const queryClient = useQueryClient();
  const [isRefreshing, setIsRefreshing] = useState(false);
  const subscribe = useCallback((onChange: () => void) => queryClient.getQueryCache().subscribe(onChange), [queryClient]);
  const updatedAt = useSyncExternalStore(subscribe, () => oldestDataUpdatedAt(queryClient));

  async function refresh() {
    if (isRefreshing) return;
    setIsRefreshing(true);
    refreshListeners.forEach((listener) => listener());
    try {
      // Only the queries on screen reload now; the rest are marked out of date, so they load
      // fresh the next time their page opens.
      await queryClient.invalidateQueries({ predicate: isAccountsData });
    } finally {
      setIsRefreshing(false);
    }
  }

  return { refresh, isRefreshing, updatedAt };
}
