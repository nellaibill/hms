import type { RadiologyListQuery } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { billingApi } from '@/services/apiClient';

export const radiologyLinesQueryKey = (query: RadiologyListQuery) => ['radiology', 'lines', query] as const;

/** The Radiology page's list (ADR-210) — one row per billed scan, latest first. The previous
 * page stays on screen while the next one (or a new filter's) loads, so the table doesn't
 * flash empty between keystrokes. */
export function useRadiologyLinesQuery(query: RadiologyListQuery, options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: radiologyLinesQueryKey(query),
    queryFn: () => billingApi.getRadiologyLineItems(query),
    placeholderData: (previous) => previous,
    enabled: options.enabled ?? true,
  });
}
