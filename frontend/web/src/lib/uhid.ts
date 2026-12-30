/** A stored UHID: "P", the IST year it was issued, then its number ("P-2026-30982"). */
const STORED_UHID = /^P-\d{4}-(\d+)$/;

/** The printed UHID shows at least this many digits; shorter numbers get leading zeros. */
const PRINTED_UHID_DIGITS = 6;

/**
 * The UHID as printed on the bill and the lab report (ADR-222): the number alone, padded with
 * leading zeros to 6 digits and split into pairs, so "P-2026-30982" prints as "03-09-82" and
 * "P-2026-41001" as "04-10-01". The "P-" and the year are left off: the number never restarts
 * (ADR-173), so it alone tells patients apart. A number too long for 6 digits is padded to the
 * next even length instead ("P-2026-1234567" → "01-23-45-67"). Anything not shaped like a stored
 * UHID is returned unchanged, and an empty UHID gives "".
 *
 * Display only: never send the result back to the server, which stores and searches the full
 * "P-2026-30982".
 */
export function formatUhid(uhid: string | null | undefined): string {
  if (!uhid) return '';
  const match = STORED_UHID.exec(uhid.trim());
  if (!match) return uhid;
  const number = match[1].replace(/^0+(?=\d)/, '');
  const width = Math.max(PRINTED_UHID_DIGITS, number.length + (number.length % 2));
  return number.padStart(width, '0').match(/\d{2}/g)!.join('-');
}
