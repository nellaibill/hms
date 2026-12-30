import { addDaysToDate, hospitalToday } from '@/lib/hospitalTime';

/** The quick review spans on the OPD note's Follow-up / Review card: the doctor taps one instead
 * of picking a date in the calendar. */
export const REVIEW_SPANS = [
  { key: '1w', label: '1 Week', days: 7 },
  { key: '2w', label: '2 Weeks', days: 14 },
  { key: '1m', label: '1 Month', months: 1 },
  { key: '3m', label: '3 Months', months: 3 },
  { key: '6m', label: '6 Months', months: 6 },
] as const;

export type ReviewSpan = (typeof REVIEW_SPANS)[number];

const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;
const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'] as const;

function parts(date: string): [number, number, number] {
  const [year, month, day] = date.split('-').map(Number);
  return [year, month, day];
}

/** The weekday (0 = Sunday … 6 = Saturday) of a YYYY-MM-DD date, with no clock or zone involved. */
export function weekdayOf(date: string): number {
  const [year, month, day] = parts(date);
  return new Date(Date.UTC(year, month - 1, day)).getUTCDay();
}

/** The weekday's name ("Monday"), or '' for anything that isn't a YYYY-MM-DD date. */
export function weekdayName(date: string): string {
  return DATE_ONLY.test(date) ? WEEKDAYS[weekdayOf(date)] : '';
}

/** A YYYY-MM-DD date moved by whole months. A day the month doesn't have becomes its last day:
 * 31 Jan + 1 month is 28 Feb (29 in a leap year), not 3 Mar. */
export function addMonthsToDate(date: string, months: number): string {
  if (!DATE_ONLY.test(date)) return '';
  const [year, month, day] = parts(date);
  const lastDay = new Date(Date.UTC(year, month - 1 + months + 1, 0)).getUTCDate();
  return new Date(Date.UTC(year, month - 1 + months, Math.min(day, lastDay))).toISOString().slice(0, 10);
}

/** The OPD doesn't see patients on Sunday, so a review date on a Sunday moves to the Monday
 * after it. Any other date (or a blank one) is left as it is. */
export function skipSunday(date: string): string {
  return DATE_ONLY.test(date) && weekdayOf(date) === 0 ? addDaysToDate(date, 1) : date;
}

/** The span added to `from` with no Sunday fix: the date the doctor asked for. */
export function rawReviewDate(span: ReviewSpan, from: string): string {
  return 'months' in span ? addMonthsToDate(from, span.months) : addDaysToDate(from, span.days);
}

/** The review date for a quick span, counted from the hospital's today (ADR-147: the server's
 * clock in India, never the PC's), moved off a Sunday to the Monday. */
export function reviewDateFor(span: ReviewSpan, from: string = hospitalToday()): string {
  return skipSunday(rawReviewDate(span, from));
}
