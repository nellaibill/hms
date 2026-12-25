import type { VisitLabelQuery } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { opdConsultationApi } from '@/services/apiClient';

/** What an "OP test done" label prints about the visit (ADR-273). Read only on `refetch()`, as a
 * label is about to print, so it has the case the doctor entered a moment ago. */
export function useVisitLabelQuery(query: VisitLabelQuery) {
  return useQuery({
    queryKey: ['labels', 'visit', query.patientId, query.visitId, query.consultantId ?? null],
    queryFn: () => opdConsultationApi.getVisitLabel(query),
    enabled: false,
  });
}
