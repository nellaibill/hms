import { useMutation, useQueryClient } from '@tanstack/react-query';
import { saveReferenceRanges } from '../apiLaboratoryRepository';
import type { LabReferenceRangesRequest } from '../types';
import { labReferenceRangesQueryKey } from './useLabReferenceRangesQuery';

/** Saves the Reference Ranges page (ADR-208); the result forms pick the new ranges up at once. */
export function useSaveLabReferenceRangesMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: LabReferenceRangesRequest) => saveReferenceRanges(request),
    onSuccess: (saved) => queryClient.setQueryData(labReferenceRangesQueryKey, saved),
  });
}
