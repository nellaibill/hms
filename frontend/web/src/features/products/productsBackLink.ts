import { type BackLink, PHARMACY_SETUP_BACK, useBackLinkFrom } from '@/hooks/useBackLinkFrom';

const ORIGINS: readonly BackLink[] = [PHARMACY_SETUP_BACK];

/** ADR-261: Products is a sidebar page with no Back, but opened from Pharmacy Setup's Products
 * card its pages go back there. The list, view, add and edit pages pass it on to each other. */
export function useProductsOrigin(): BackLink | undefined {
  return useBackLinkFrom(ORIGINS);
}
