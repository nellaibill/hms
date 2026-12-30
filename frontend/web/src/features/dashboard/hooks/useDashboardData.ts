import type { MonthlyTotal } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';

export const DASHBOARD_MONTHS = 6;

/** "Apr", or "Apr 26" when the series spans two calendar years. */
export function monthLabel(entry: MonthlyTotal, spansYears: boolean) {
  const label = new Date(Date.UTC(entry.year, entry.month - 1, 1)).toLocaleDateString('en-IN', { month: 'short', timeZone: 'UTC' });
  return spansYears ? `${label} ${String(entry.year).slice(-2)}` : label;
}

export function spansYears(series: MonthlyTotal[]) {
  return new Set(series.map((m) => m.year)).size > 1;
}

/** Billed revenue per month + this month's revenue by billing type — finance-billing.view. */
export function useBillingDashboardQuery(enabled: boolean) {
  return useQuery({
    queryKey: ['dashboard', 'billing-summary', DASHBOARD_MONTHS],
    queryFn: () => billingApi.getDashboardSummary(DASHBOARD_MONTHS),
    enabled,
    staleTime: 5 * 60_000,
  });
}
