import { type BackLink, useBackLinkFrom } from '@/hooks/useBackLinkFrom';
import { priceListPath } from './priceListRows';

/** Passed as router state by the Consultations tab's links to a doctor's Edit page. */
export const CONSULTATIONS_TAB_BACK: BackLink = { backTo: priceListPath('consultations'), backLabel: 'Back to Price List' };

const INJECTIONS_TAB_BACK: BackLink = { backTo: priceListPath('injections'), backLabel: 'Back to Price List' };
const ORIGINS: readonly BackLink[] = [CONSULTATIONS_TAB_BACK];

/**
 * ADR-265: the Price List tab a Masters form returns to on Back, Cancel and Save, or undefined
 * when it belongs to its own Masters list. Injections and files (Diagnostic Tests) always return
 * to it: only the Price List opens them, and their Masters list is hidden. A doctor is opened
 * from Masters too, so only the Price List's own links, which say so, return there.
 */
export function usePriceListBackLink(entityKey: string | undefined): BackLink | undefined {
  const origin = useBackLinkFrom(ORIGINS);
  return entityKey === 'diagnosticTest' ? INJECTIONS_TAB_BACK : origin;
}
