import type { LabOrderItem } from './types';

/**
 * Result-entry-only lab flow (ADR-207). While true, a lab order's page shows only Results,
 * Report and Overview: the lab types the results of whatever was billed, saves (the test is
 * complete), prints, and can edit and reprint at any time. The full workflow's Tests, Samples,
 * Verification and Audit History tabs, and Generate / Release Report, are hidden, not removed:
 * set this to false to bring them back.
 */
export const LAB_RESULT_ENTRY_ONLY = true;

/**
 * Bills no longer put scans on lab orders (ADR-216); a scan already on one that the lab had
 * started stays there, with no lab result, so the lab screens still leave Radiology items out.
 */
export function isLabResultItem(item: LabOrderItem): boolean {
  return item.serviceType !== 'Radiology';
}

export function hasResults(item: LabOrderItem): boolean {
  return item.parameters.length > 0;
}
