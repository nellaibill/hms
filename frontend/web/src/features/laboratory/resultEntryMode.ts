import type { LabOrderItem } from './types';

/**
 * Result-entry-only lab flow (ADR-207). While true, a lab order's page shows only Results,
 * Report and Overview: the lab types the results of whatever was billed, saves (the test is
 * complete), prints, and can edit and reprint at any time. The full workflow's Tests, Samples,
 * Verification and Audit History tabs, and Generate / Release Report, are hidden, not removed:
 * set this to false to bring them back.
 */
export const LAB_RESULT_ENTRY_ONLY = true;

/** Radiology lines billed with lab tests ride on the same lab order; they have no lab result. */
export function isLabResultItem(item: LabOrderItem): boolean {
  return item.serviceType !== 'Radiology';
}

export function hasResults(item: LabOrderItem): boolean {
  return item.parameters.length > 0;
}
