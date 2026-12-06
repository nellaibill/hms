import type { LabResultFlag, LabSampleType } from '../types';

/** What a range can depend on. Both are optional: a lab user without patient access still gets
 * the form, with ranges that need them shown as text only and no H/L flag. */
export interface PatientRangeContext {
  ageYears: number | null;
  gender: string | null;
}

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
  unit: string | null;
  decimals: number;
  range: (patient: PatientRangeContext) => ResolvedRange;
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
