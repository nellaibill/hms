import { resolveRecordLabel } from '@/features/masters';

/** A billed consultant's name for the report tables and exports — "No consultant" for a line
 * billed without one (a file, or an injection billed before ADR-191). */
export function consultantLabel(consultantId: string | undefined): string {
  return consultantId ? resolveRecordLabel('consultant', consultantId) : 'No consultant';
}
