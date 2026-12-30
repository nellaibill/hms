import type { RadiologyListItem } from '@hms/shared';

/** The patient's name as the Radiology page shows it: title and name from the patient record,
 * or the name on the bill when the record couldn't be read. */
export function scanPatientName(scan: RadiologyListItem): string {
  if (!scan.patientFirstName) return scan.patientName;
  return [scan.patientTitle, scan.patientFirstName, scan.patientLastName].filter(Boolean).join(' ');
}

export function scanPatientInitials(scan: RadiologyListItem): string {
  const first = scan.patientFirstName ?? scan.patientName;
  const last = scan.patientLastName ?? '';
  return `${first[0] ?? ''}${last[0] ?? ''}`.toUpperCase();
}

/** When the scan was billed or completed, the way the Radiology page shows times. */
export function formatScanTime(iso: string): string {
  return new Date(iso).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: 'numeric', minute: '2-digit', hour12: true });
}
