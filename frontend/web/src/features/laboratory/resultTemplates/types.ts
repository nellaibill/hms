import type { LabReferenceRangeEntry } from '@hms/shared';
import type { LabResultFlag, LabSampleType } from '../types';

/** What a range can depend on. Both are optional: a lab user without patient access still gets
 * the form, with ranges that need them shown as text only and no H/L flag. */
export interface PatientRangeContext {
  ageYears: number | null;
  gender: string | null;
}

/** The ranges of one result line, as Reference Ranges stores them (ADR-208): one for everyone,
 * by sex, for children (1–15 yrs), or a text such as "Negative". */
export type RangeSet = Omit<LabReferenceRangeEntry, 'key' | 'unit'>;

export interface ResolvedRange {
  low: number | null;
  high: number | null;
  /** Saved and printed as the line's reference range, e.g. "5 - 40". */
  text: string;
}

/** number: typed figure, flagged H / L against the range; choice: picked from a list
 * ("Nil", "Negative"…); text: typed words ("2 min 10 sec", a sent-out result). */
export type ResultRowKind = 'number' | 'choice' | 'text';

export interface ResultRowSpec {
  /** Unique across every template (ADR-209): the same line in a section and in a profile billed as
   * one test shares its key, so one saved range serves both. Calculations refer to rows by it. */
  key: string;
  /** Saved as the result line's parameter name. */
  label: string;
  /** Built-in unit; a unit saved on Reference Ranges replaces it. */
  unit: string | null;
  decimals: number;
  /** Default 'number'. */
  kind?: ResultRowKind;
  /** The pick list of a choice line. */
  choices?: string[];
  /** The usual result, filled in for a test with nothing saved yet ("Nil", "Result awaited"). */
  defaultValue?: string;
  placeholder?: string;
  /** Built-in range, used until the lab saves its own on Laboratory Workflow → Reference Ranges
   * (ADR-208). */
  defaultRange: RangeSet;
  /** Worked out from other rows when every input row is on the bill and filled in; typed in
   * otherwise. */
  calc?: {
    inputs: string[];
    compute: (values: Record<string, number>) => number | null;
    formula: string;
  };
}

/** One billed test (matched by its Masters name) and the result lines entered under it. */
export interface TemplateMember {
  testName: string;
  rows: ResultRowSpec[];
}

/** Lines that must add up to a total, such as the differential count's 100 %. */
export interface SumCheck {
  keys: string[];
  total: number;
  label: string;
}

export interface ResultTemplate {
  code: string;
  /** The report section heading, as the lab's Word reports print it. */
  title: string;
  description: string;
  sampleType: LabSampleType;
  /** A "Package" billed as one item (ANC, Fever…): every line is saved on that one item. */
  billedAsOneTest?: boolean;
  sumChecks?: SumCheck[];
  members: TemplateMember[];
}

export type { LabResultFlag };
