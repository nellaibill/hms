import type { LabResultFlag, ResolvedRange } from './types';

const NUMBER = String.raw`-?\d*\.?\d+`;
const BETWEEN = new RegExp(String.raw`^(${NUMBER})\s*[-–]\s*(${NUMBER})$`);
const UP_TO = new RegExp(String.raw`^(?:up\s*to|<=?|≤)\s*(${NUMBER})$`, 'i');
const AND_ABOVE = new RegExp(String.raw`^(?:(${NUMBER})\s*(?:and\s*above|\+)|(?:>=?|≥)\s*(${NUMBER}))$`, 'i');

/** A typed range as numbers: "12.0 - 15.0", "5–40", "Up to 5" / "< 5", "10 and above" / "> 10".
 * Null for anything else ("Nil", "M 40 - 129; F 35 - 104"). */
export function parseRangeText(text: string | null | undefined): ResolvedRange | null {
  const trimmed = (text ?? '').trim();
  const between = BETWEEN.exec(trimmed);
  if (between) {
    const low = Number(between[1]);
    const high = Number(between[2]);
    return low <= high ? { low, high, text: trimmed } : null;
  }
  const upTo = UP_TO.exec(trimmed);
  if (upTo) return { low: null, high: Number(upTo[1]), text: trimmed };
  const andAbove = AND_ABOVE.exec(trimmed);
  if (andAbove) return { low: Number(andAbove[1] ?? andAbove[2]), high: null, text: trimmed };
  return null;
}

/** A typed result, trimmed, with any spaces around a number's decimal point taken out, also inside
 * text ("5 . 7 (POSITIVE)" → "5.7 (POSITIVE)"): the lab types "113 . 0" and "1. 39", which then
 * read as text, not a number, so they got no H / L and printed spread out. Anything else ("Nil",
 * "2 – 4", "2 min 40 sec") is only trimmed. */
export function tidyResult(value: string): string {
  return value
    .trim()
    .replace(/(\d)\s*\.\s*(\d)/g, '$1.$2')
    .replace(/^-\s+(?=\d)/, '-');
}

/** A typed result as a number, or null when it isn't one ("Nil", "", "12a"). "113 . 0" is 113.0
 * (see tidyResult). */
export function parseResult(value: string): number | null {
  const trimmed = tidyResult(value);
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
