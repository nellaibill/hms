import { useQuery } from '@tanstack/react-query';
import { getLabReportTimes } from '../apiBillingRepository';

/** ADR-270: the Lab OP Report's Report Generation Time column — when results were last saved on
 * each listed bill's lab order, by bill id (a bill with none isn't in the map). Asked for one
 * page of bills at a time, or for every bill in the report while it is sorted by this column
 * (ADR-274). Under 'billings', so the Accounts Refresh button reloads it too. */
export function useLabReportTimesQuery(invoiceIds: string[]) {
  return useQuery({
    queryKey: ['billings', 'lab-report-times', ...invoiceIds],
    queryFn: () => getLabReportTimes(invoiceIds),
    enabled: invoiceIds.length > 0,
  });
}
