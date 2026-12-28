import type { StaffDirectoryEntry } from '@hms/shared';

// Text helpers shared by the discharge summary's forms, details page and printouts.

export function formatReportDateTime(value?: string | null): string {
  if (!value) return '';
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? ''
    : date.toLocaleString('en-IN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: true });
}

/** Consultant master names are stored with or without the "Dr." prefix — print it exactly once. */
export function doctorName(name: string): string {
  return /^dr\b/i.test(name.trim()) ? name.trim() : `Dr. ${name.trim()}`;
}

export function staffFullName(id: string | null | undefined, staff: StaffDirectoryEntry[]): string | null {
  if (!id) return null;
  const entry = staff.find((s) => s.id === id);
  return entry ? `${entry.firstName} ${entry.lastName}` : null;
}
