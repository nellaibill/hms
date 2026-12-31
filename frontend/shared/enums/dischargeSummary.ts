/** Mirrors HMS.Modules.DischargeSummary.Contracts.DischargeSummaryEnums — serialized as strings (JsonStringEnumConverter). */
export const DISCHARGE_SUMMARY_STATUSES = ['Draft', 'Finalized'] as const;
export type DischargeSummaryStatus = (typeof DISCHARGE_SUMMARY_STATUSES)[number];

/** The form a summary is filled in and printed on, from the admission's department (ADR-283, ADR-284). */
export const DISCHARGE_SUMMARY_TEMPLATES = ['Standard', 'Orthopaedic', 'Obstetrics', 'Gynaecology'] as const;
export type DischargeSummaryTemplate = (typeof DISCHARGE_SUMMARY_TEMPLATES)[number];

/** Whether a discharge medication line is taken before or after food. */
export const FOOD_INSTRUCTIONS = ['BeforeFood', 'AfterFood'] as const;
export type FoodInstruction = (typeof FOOD_INSTRUCTIONS)[number];
