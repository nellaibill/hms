import type { Admission, Patient } from '@hms/shared';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useMemo } from 'react';
import { resolvePatientAddress } from '../patientAddress';
import { headerFromRecords, type ReportHeaderText } from '../reportHeader';

/** The Orthopaedic form's patient and admission details as the records have them — null until the
 * address's district and state names are in. Pass enabled=false on a form that doesn't show them. */
export function useRecordsReportHeader(patient: Patient | undefined, admission: Admission | undefined, enabled: boolean): ReportHeaderText | null {
  const queryClient = useQueryClient();
  const { data: address } = useQuery({
    queryKey: ['discharge-summary-address', patient?.id, patient?.rowVersion],
    queryFn: () => resolvePatientAddress(queryClient, patient!),
    enabled: enabled && patient !== undefined,
  });

  return useMemo(
    () => (patient && admission && address !== undefined ? headerFromRecords(patient, admission, address) : null),
    [patient, admission, address],
  );
}
