import type { LabRangeBounds, LabReferenceRangeEntry } from '@hms/shared';
import { parseResult } from './templateMath';
import type { PatientRangeContext, RangeSet, ResolvedRange, ResultRowSpec } from './types';

/**
 * Reference ranges the lab saves on Laboratory Workflow → Reference Ranges (ADR-208), and how a
 * result form picks the one for its patient. A template line falls back to its built-in range
 * until the lab saves one; a test with no template (mostly sent out) has no built-in range.
 */

/**
 * Ranges by sex and child age are switched off (ADR-209): the lab found them confusing, so the
 * Reference Ranges page offers one range plus printed text, and the built-in ranges that differ
 * by sex print both as text ("M 13.0 - 17.0; F 12.0 - 15.0"). The storage and {@link resolveRange}
 * still handle them, so switching this on brings them back.
 */
export const RANGES_BY_SEX_AND_AGE = false;

/** Saved ranges by entry key. */
export type ReferenceRangeLookup = ReadonlyMap<string, LabReferenceRangeEntry>;

export const NO_SAVED_RANGES: ReferenceRangeLookup = new Map();

/** The patient ages (in whole years) a child range covers. */
export const CHILD_AGE_YEARS = { min: 1, max: 15 } as const;

/** A template line's entry key: one per line, whichever templates use it (ADR-209). */
export function lineRangeKey(row: Pick<ResultRowSpec, 'key'>): string {
  return `line:${row.key}`;
}

export function serviceRangeKey(serviceId: string): string {
  return `service:${serviceId}`;
}

export function toRangeLookup(entries: LabReferenceRangeEntry[] | null | undefined): ReferenceRangeLookup {
  return new Map((entries ?? []).map((entry) => [entry.key, entry]));
}

const clean = (value: string | null | undefined) => (value ?? '').trim();

export function hasBounds(bounds: LabRangeBounds | null | undefined): bounds is LabRangeBounds {
  return clean(bounds?.low) !== '' || clean(bounds?.high) !== '';
}

/** "0.2 - 1.2", "Up to 5" or "10 and above", keeping the decimals as typed. */
export function boundsText(bounds: LabRangeBounds | null | undefined): string {
  const low = clean(bounds?.low);
  const high = clean(bounds?.high);
  if (low && high) return `${low} - ${high}`;
  if (high) return `Up to ${high}`;
  if (low) return `${low} and above`;
  return '';
}

function resolved(bounds: LabRangeBounds): ResolvedRange {
  return { low: parseResult(clean(bounds.low)), high: parseResult(clean(bounds.high)), text: boundsText(bounds) };
}

const textOnly = (text: string): ResolvedRange => ({ low: null, high: null, text });

/**
 * The range for this patient. Printed text, when set, is what prints; the numbers still decide
 * H / L ("Desirable < 200…" with an upper bound of 200). Otherwise:
 * - with a child range set, age decides: 1–15 → the child range; 16 and over → the adult ranges
 *   below; under 1 or age unknown → the ranges as text, with no H / L (ADR-206's ALP rule);
 * - adults: the range for the patient's sex, else the one for everyone;
 * - sex unknown and only by-sex ranges: "M 40 - 129; F 35 - 104", with no H / L;
 * - no number range at all: the saved text ("Negative"), with no H / L.
 */
export function resolveRange(set: RangeSet | null | undefined, patient: PatientRangeContext): ResolvedRange {
  if (!set) return textOnly('');
  const range = resolveBounds(set, patient);
  const printed = clean(set.text);
  return printed ? { ...range, text: printed } : range;
}

function resolveBounds(set: RangeSet, { ageYears, gender }: PatientRangeContext): ResolvedRange {
  const { all, male, female, child } = set;

  const byAge = hasBounds(child);
  if (byAge && ageYears !== null && ageYears >= CHILD_AGE_YEARS.min && ageYears <= CHILD_AGE_YEARS.max) return resolved(child);

  const adultRangesApply = !byAge || (ageYears !== null && ageYears > CHILD_AGE_YEARS.max);
  if (adultRangesApply) {
    if (gender === 'Male' && hasBounds(male)) return resolved(male);
    if (gender === 'Female' && hasBounds(female)) return resolved(female);
    if (hasBounds(all)) return resolved(all);
  }

  const bySex = [hasBounds(male) ? `M ${boundsText(male)}` : '', hasBounds(female) ? `F ${boundsText(female)}` : ''].filter(Boolean);
  if (bySex.length > 0) return textOnly(bySex.join('; '));
  if (hasBounds(all)) return textOnly(boundsText(all));
  return textOnly('');
}

/** A line's unit and ranges: the saved entry when there is one, else the built-in ones. */
export function effectiveRange(
  saved: LabReferenceRangeEntry | undefined,
  builtIn: { unit: string | null; range: RangeSet | null },
): { unit: string | null; range: RangeSet | null } {
  if (!saved) return builtIn;
  return { unit: clean(saved.unit) || builtIn.unit, range: saved };
}

export function lineRange(row: ResultRowSpec, lookup: ReferenceRangeLookup) {
  return effectiveRange(lookup.get(lineRangeKey(row)), { unit: row.unit, range: row.defaultRange });
}

type RangeWithUnit = RangeSet & { unit?: string | null };

const boundsKey = (bounds: LabRangeBounds | null | undefined) => (hasBounds(bounds) ? `${clean(bounds.low)}|${clean(bounds.high)}` : '');

/** Whether two lines say the same thing (blank and missing count as equal). */
export function sameRange(a: RangeWithUnit | null | undefined, b: RangeWithUnit | null | undefined): boolean {
  return (
    clean(a?.unit) === clean(b?.unit) &&
    boundsKey(a?.all) === boundsKey(b?.all) &&
    boundsKey(a?.male) === boundsKey(b?.male) &&
    boundsKey(a?.female) === boundsKey(b?.female) &&
    boundsKey(a?.child) === boundsKey(b?.child) &&
    clean(a?.text) === clean(b?.text)
  );
}
