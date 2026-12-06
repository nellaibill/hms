import type { LabResultFlag, ResolvedRange } from './types';

/** "5 - 40" style range text from two numbers, keeping the decimals the lab writes. */
export function rangeText(low: number, high: number, decimals: number): string {
  return `${low.toFixed(decimals)} - ${high.toFixed(decimals)}`;
}

export function fixedRange(low: number, high: number, decimals: number): ResolvedRange {
  return { low, high, text: rangeText(low, high, decimals) };
}

/** A typed "low - high" range ("12.0 - 15.0", "5–40") as numbers, or null for anything else
 * ("Up to 5", "Nil", "M 40 - 129; F 35 - 104"). */
export function parseRangeText(text: string | null | undefined): ResolvedRange | null {
  const match = /^\s*(\d*\.?\d+)\s*[-–]\s*(\d*\.?\d+)\s*$/.exec(text ?? '');
  if (!match) return null;
  const low = Number(match[1]);
  const high = Number(match[2]);
  return low <= high ? { low, high, text: (text ?? '').trim() } : null;
}

/** A typed result as a number, or null when it isn't one ("Nil", "", "12a"). */
export function parseResult(value: string): number | null {
  const trimmed = value.trim();
  if (!/^-?\d+(\.\d+)?$|^-?\.\d+$/.test(trimmed)) return null;
  const parsed = Number(trimmed);
  return Number.isFinite(parsed) ? parsed : null;
}

/** H / L against the range; Normal inside it; null when there's no number or no range. */
export function flagFor(value: string, range: ResolvedRange): LabResultFlag | null {
  const numeric = parseResult(value);
  if (numeric === null || (range.low === null && range.high === null)) return null;
  if (range.low !== null && numeric < range.low) return 'Low';
  if (range.high !== null && numeric > range.high) return 'High';
  return 'Normal';
}

/** Rounds half away from zero to the row's decimals, as the lab writes it by hand. Shifts by
 * the exponent in text so 1.005 rounds to 1.01 (multiplying gives 100.49999…). */
export function formatResult(value: number, decimals: number): string {
  const magnitude = Math.abs(value);
  // A number JS already writes in exponent form (1e-7, 1e21) is shifted by multiplying instead.
  const shifted = String(magnitude).includes('e')
    ? Math.round(magnitude * 10 ** decimals)
    : Math.round(Number(`${magnitude}e${decimals}`));
  const rounded = Math.sign(value) * Number(`${shifted}e-${decimals}`);
  return (Object.is(rounded, -0) ? 0 : rounded).toFixed(decimals);
}
