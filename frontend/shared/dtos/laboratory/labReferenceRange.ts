/** Mirrors HMS.Modules.Laboratory.Contracts.LabRangeBounds — one range as the lab types it,
 * kept as text so the printout keeps the lab's decimals ("0.0 - 0.3"). Either end may be left
 * out: only a high prints "Up to 5", only a low "10 and above". */
export interface LabRangeBounds {
  low?: string | null;
  high?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabReferenceRangeEntry (ADR-208). `key` names the
 * result line: "line:sgot" for a line of the built-in templates (ADR-209), "service:{id}" for a
 * test with no template. */
export interface LabReferenceRangeEntry {
  key: string;
  unit?: string | null;
  all?: LabRangeBounds | null;
  male?: LabRangeBounds | null;
  female?: LabRangeBounds | null;
  /** For a patient aged 1 to 15 years. */
  child?: LabRangeBounds | null;
  /** Printed when no number range applies (e.g. "Negative"). */
  text?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabReferenceRangesRequest — saving replaces the
 * whole list. */
export interface LabReferenceRangesRequest {
  entries: LabReferenceRangeEntry[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabReferenceRangesResponse. */
export interface LabReferenceRangesResponse {
  entries: LabReferenceRangeEntry[];
  savedAt?: string | null;
}
