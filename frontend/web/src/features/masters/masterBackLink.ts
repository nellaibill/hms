import { type BackLink, HR_BACK, PHARMACY_SETUP_BACK, useBackLinkFrom } from '@/hooks/useBackLinkFrom';

/**
 * ADR-260: where a Masters page's Back button goes. The Masters list and form are shared pages:
 * HR opens Departments and Designations, Pharmacy Setup opens Suppliers and Manufacturers. A
 * card there passes its page as router state, the list and form pass it on to each other, and
 * the list's Back returns to that page. Opened any other way (the Masters page, a bookmark, a
 * new tab), Back goes to Masters as before.
 */
export const MASTERS_BACK: BackLink = { backTo: '/admin/masters', backLabel: 'Back to Masters' };

const ORIGINS: readonly BackLink[] = [HR_BACK, PHARMACY_SETUP_BACK];

/** The page this Masters page was opened from, or undefined for the Masters page itself. */
export function useMasterOrigin(): BackLink | undefined {
  return useBackLinkFrom(ORIGINS);
}
