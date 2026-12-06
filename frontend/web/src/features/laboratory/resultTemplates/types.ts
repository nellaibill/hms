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

export interface ResultRowSpec {
  /** Unique across the template; calculations refer to rows by it. */
  key: string;
  /** Saved as the result line's parameter name. */
  label: string;
  /** Built-in unit; a unit saved on Reference Ranges replaces it. */
  unit: string | null;
  decimals: number;
  /** Built-in range, used until the lab saves its own on Laboratory Workflow → Reference Ranges
   * (ADR-208). */
  defaultRange: RangeSet;
  /** Worked out from other rows when every input row is on the bill; typed in otherwise. */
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

export interface ResultTemplate {
  code: string;
  title: string;
  sampleType: LabSampleType;
  members: TemplateMember[];
}

export type { LabResultFlag };
