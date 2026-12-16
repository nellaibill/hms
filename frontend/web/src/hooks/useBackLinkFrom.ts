import { useLocation } from 'react-router-dom';

/**
 * ADR-260/261: a Back link to the page that opened this one. A page opened from more than one
 * place (a Masters list, Products, Patient Enquiry) can't know where Back should go, so the page
 * that opens it passes itself as router state. Router state belongs to a browser history entry
 * and could hold anything, so a page only accepts the origins it lists; opened any other way
 * (the sidebar, a bookmark, a new tab), it falls back to its usual Back, or none.
 */
export interface BackLink {
  backTo: string;
  backLabel: string;
}

export const HR_BACK: BackLink = { backTo: '/admin/hr', backLabel: 'Back to HR' };
export const PHARMACY_SETUP_BACK: BackLink = { backTo: '/pharmacy/setup', backLabel: 'Back to Pharmacy setup' };
export const RECEPTION_BACK: BackLink = { backTo: '/patients/registration', backLabel: 'Back to Reception & Registration' };

/** The page this one was opened from, when it is one of `origins`. */
export function useBackLinkFrom(origins: readonly BackLink[]): BackLink | undefined {
  const state = useLocation().state as Partial<BackLink> | null;
  return origins.find((origin) => origin.backTo === state?.backTo);
}
