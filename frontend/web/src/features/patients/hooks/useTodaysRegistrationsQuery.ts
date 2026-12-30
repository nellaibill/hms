import { useQuery } from '@tanstack/react-query';
import { getTodaysRegistrations } from '../patientReportData';

/** Today's newly registered patients. Under the 'patients' key, so saving a patient reloads it;
 * it also reloads every minute, for patients registered at another counter, and whenever the page
 * is opened, as recording the first visit (the Consultant column) doesn't touch that key. */
export function useTodaysRegistrationsQuery() {
  return useQuery({
    queryKey: ['patients', 'registered-today'],
    queryFn: getTodaysRegistrations,
    refetchInterval: 60_000,
    refetchOnMount: 'always',
  });
}
