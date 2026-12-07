import type { RadiologyListItem } from '@hms/shared';
import { HOSPITAL_TIME_ZONE } from '@/lib/hospitalTime';

/**
 * The scan label (ADR-211): printed on the radiology room's barcode label printer (TVS LP 46
 * Lite, 4-inch) when a scan is completed — the same fields, in the same order, as the label the
 * hospital printed before HMS. The label stock is 100 × 50 mm; the printer's own driver must be
 * set to that size too, as for any label printer.
 */
export const SCAN_LABEL_SIZE = { widthMm: 100, heightMm: 50 } as const;

export interface ScanLabelFields {
  /** SBDate — when the scan was billed. */
  billedAt: string;
  /** SCDate — when the scan was completed; blank until then. */
  completedAt: string;
  /** RefNo — the bill number. */
  refNo: string;
  /** Pname — the patient's name in capitals, without title. */
  patientName: string;
  age: string;
  sex: string;
  /** Ref.by — the referring (billed) doctor's name, without qualifications. */
  referredBy: string;
  scanName: string;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "02/Dec/2026 10:15" — the old label's date format, in India time (ADR-147). */
export function formatLabelDateTime(iso: string | null | undefined): string {
  if (!iso) return '';
  const parts = Object.fromEntries(
    new Intl.DateTimeFormat('en-GB', {
      timeZone: HOSPITAL_TIME_ZONE,
      day: '2-digit',
      month: 'numeric',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h23',
    })
      .formatToParts(new Date(iso))
      .map((part) => [part.type, part.value]),
  );
  return `${parts.day}/${MONTHS[Number(parts.month) - 1]}/${parts.year} ${parts.hour}:${parts.minute}`;
}

/** "Dr. S. Meena, M.D (OBG), DLS (Ger)" → "Dr. S. Meena": the name ends at the first comma. */
export function shortDoctorName(name: string | null | undefined): string {
  if (!name) return '';
  return name.split(',')[0].trim();
}

/** What the label prints for a scan. `completedAt` overrides the scan's own completion time —
 * the preview shows "now" before the scan is completed. */
export function scanLabelFields(scan: RadiologyListItem, completedAt?: string | null): ScanLabelFields {
  const name = scan.patientFirstName ? [scan.patientFirstName, scan.patientLastName].filter(Boolean).join(' ') : scan.patientName;
  return {
    billedAt: formatLabelDateTime(scan.createdAt),
    completedAt: formatLabelDateTime(completedAt ?? scan.scanCompletedAt),
    refNo: scan.invoiceNumber,
    patientName: name.toUpperCase(),
    age: scan.patientAge != null ? String(scan.patientAge) : '',
    sex: scan.patientGender ?? '',
    referredBy: shortDoctorName(scan.consultantName),
    scanName: scan.serviceName ?? '',
  };
}
