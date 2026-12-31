import type { DischargeSummaryFormValues } from '@hms/shared';

type Delivery = NonNullable<DischargeSummaryFormValues['obstetricsGynaecology']>['previousDeliveries'][number];

/** The obstetric history table on the Obstetrics form has four rows (ADR-284). */
export const PRINTED_DELIVERY_ROWS = 4;

export const BLANK_DELIVERY: Delivery = { year: '', gestationalAge: '', modeOfDelivery: '', indication: '', babyDetails: '' };

/** The saved deliveries, made up to the form's four rows. Rows left empty aren't saved. */
export function withBlankDeliveryRows(deliveries: Delivery[]): Delivery[] {
  return [...deliveries, ...Array.from({ length: Math.max(0, PRINTED_DELIVERY_ROWS - deliveries.length) }, () => ({ ...BLANK_DELIVERY }))];
}
