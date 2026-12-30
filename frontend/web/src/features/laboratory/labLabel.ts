import type { LabOrderBillResponse } from '@hms/shared';
import { hasResults } from './resultEntryMode';
import type { LabOrderItem } from './types';

/**
 * The Test Name on a lab order's label (ADR-273): only what is done. With every test entered it
 * is what was billed, so a package prints its own name; while some are still pending it is each
 * test that has results.
 */
export function labLabelTestNames(
  items: LabOrderItem[],
  bill: LabOrderBillResponse | undefined,
): string {
  const done = items.filter(hasResults);
  const names =
    bill?.lines.length && done.length === items.length
      ? bill.lines.map((line) => line.name)
      : done.map((item) => item.testName);
  return [...new Set(names)].join(', ');
}
