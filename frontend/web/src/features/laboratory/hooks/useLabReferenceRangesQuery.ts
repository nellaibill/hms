import { useQuery } from '@tanstack/react-query';
import { getReferenceRanges } from '../apiLaboratoryRepository';

export const labReferenceRangesQueryKey = ['labReferenceRanges'] as const;

/** Laboratory Workflow → Reference Ranges (ADR-208): the ranges the lab has saved. Read by the
 * Reference Ranges page and by the result forms. */
export function useLabReferenceRangesQuery() {
  return useQuery({
    queryKey: labReferenceRangesQueryKey,
    queryFn: getReferenceRanges,
    // The result forms wait for this; if it can't be read (e.g. before the hospital's Migrate),
    // they should open with the built-in ranges soon, not after three retries.
    retry: 1,
  });
}
