import type { Address, Gender } from '@hms/shared';
import { HOSPITAL_TIME_ZONE } from '@/lib/hospitalTime';

/**
 * The hospital's label stock: 100 × 50 mm stickers on the barcode label printer (TVS LP 46 Lite,
 * 4-inch, ADR-211). Every label uses it, so one printer setup does them all. The printer's own
 * driver must be set to this size too.
 */
export const LABEL_SIZE = { widthMm: 100, heightMm: 50 } as const;

/** "25/12/2026@10:15 AM", in India time (ADR-147); blank for no time. */
export function formatLabelDateTime(iso: string | null | undefined): string {
  if (!iso) return '';
  const parts = Object.fromEntries(
    new Intl.DateTimeFormat('en-GB', {
      timeZone: HOSPITAL_TIME_ZONE,
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h12',
    })
      .formatToParts(new Date(iso))
      .map((part) => [part.type, part.value]),
  );
  return `${parts.day}/${parts.month}/${parts.year}@${parts.hour}:${parts.minute} ${parts.dayPeriod.toUpperCase()}`;
}

/** A stored OP No / IP No: its prefix, the year it was issued, then its number ("OP-2026-12"). */
const STORED_VISIT_NUMBER = /^[A-Z]+-\d{4}-(\d+)$/;

/** The OP No / IP No as the labels print it: the number alone in 8 digits, "OP-2026-12" →
 * "00000012". The number never restarts (ADR-173), so it is unique without the year. Anything
 * not shaped like a stored number is returned unchanged. Display only, like formatUhid. */
export function formatLabelVisitNumber(visitNumber: string | null | undefined): string {
  if (!visitNumber) return '';
  const match = STORED_VISIT_NUMBER.exec(visitNumber.trim());
  return match ? match[1].padStart(8, '0') : visitNumber;
}

const GENDER_LETTERS: Record<Gender, string> = { Male: 'M', Female: 'F', Transgender: 'T', NA: '' };

/** "56 / F"; either part is left out when it isn't known. */
export function formatLabelAgeSex(
  age: number | null | undefined,
  gender: string | null | undefined,
): string {
  const letter = gender ? (GENDER_LETTERS[gender as Gender] ?? gender) : '';
  return [age != null ? String(age) : '', letter].filter(Boolean).join(' / ');
}

/** "12, South Street, Palayamkottai, Tirunelveli 627002": the address lines, the district and
 * the pincode, leaving out whatever wasn't recorded. */
export function formatLabelAddress(
  address: Address | null | undefined,
  districtName: string | null | undefined,
): string {
  if (!address) return '';
  const place = [address.addressLine1, address.addressLine2, address.addressLine3, districtName]
    .map((part) => part?.trim().replace(/[\s,]+$/, ''))
    .filter(Boolean)
    .join(', ');
  // A no-break space, so the pincode never wraps to a line of its own, away from the district.
  return [place, address.pincode?.trim()].filter(Boolean).join('\u00a0');
}

/** "Dr. S. Meena, M.D (OBG), DLS (Ger)" → "Dr. S. Meena": the name ends at the first comma. */
export function shortDoctorName(name: string | null | undefined): string {
  if (!name) return '';
  return name.split(',')[0].trim();
}
