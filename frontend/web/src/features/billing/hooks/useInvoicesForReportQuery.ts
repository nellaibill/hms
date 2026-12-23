import { useQuery } from '@tanstack/react-query';
import { getInvoicesForReport } from '../apiBillingRepository';
import { localDateRangeToInstants } from './useCollectionsQuery';

/** The bills the profit reports (OP Report, Day-wise Profit, Income & Expense, Consultant,
 * Laboratory, Radiology) need: those made between two hospital (IST) dates, inclusive (ADR-268).
 * The dates are part of the key, so a new range fetches its own bills, and a bill made since
 * turns up once the dates change. Under 'billings', so it refreshes with the invoice queries. A
 * missing or reversed range fetches nothing. */
export function useInvoicesForReportQuery(range: { from: string; to: string }) {
  return useQuery({
    queryKey: ['billings', 'report', range.from, range.to],
    queryFn: () => {
      if (!range.from || !range.to || range.from > range.to) return [];
      const instants = localDateRangeToInstants(range.from, range.to);
      return getInvoicesForReport(instants.from, instants.to);
    },
  });
}
