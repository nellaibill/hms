import { resolveRecordLabel, resolveRecordShortLabel } from '@/features/masters';

/** A consultant as the reports show them: "Dr." and their short name ("Dr. SM", ADR-278), or
 * `none` for a line billed without one. Two consultants can share a short name, so group and
 * compare by id, never by this label. */
export function consultantLabel(consultantId: string | undefined, none = '—'): string {
  if (!consultantId) return none;
  const shortName = resolveRecordShortLabel('consultant', consultantId);
  // No short name to hand (the consultant isn't loaded), or one typed with its own "Dr.".
  const isComplete = shortName === resolveRecordLabel('consultant', consultantId) || /^dr[.\s]/i.test(shortName);
  return isComplete ? shortName : `Dr. ${shortName}`;
}
