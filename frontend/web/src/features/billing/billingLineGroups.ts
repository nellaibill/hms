import { BILLING_TYPES, type BillingType } from '@hms/shared';

const BILLING_TYPE_GROUP_LABELS: Record<BillingType, string> = {
  Consultation: 'Consultation',
  Radiology: 'Radiology',
  Laboratory: 'Laboratory',
  Procedure: 'Procedure',
  Injection: 'Injection',
  File: 'File',
  Pharmacy: 'Pharmacy',
  InpatientCharge: 'Inpatient Charges',
};

export interface BillingLineGroup<T> {
  billingType: BillingType;
  label: string;
  items: T[];
  /** The line number (from 1) of this group's first line — lines are numbered straight through. */
  firstLineNumber: number;
}

/**
 * A bill's lines grouped by service type, for the printed bill: all Laboratory lines together,
 * all Radiology lines together, and so on, in the billing form's own order (BILLING_TYPES:
 * Consultation, Radiology, Laboratory, Procedure, …). The server returns a bill's lines in no set
 * order, so a long bill otherwise printed Lab, Radiology and Lab lines mixed. Lines keep their
 * order within a group; empty groups are left out.
 */
export function groupBillingLines<T extends { billingType: BillingType }>(items: readonly T[]): BillingLineGroup<T>[] {
  const order = (type: BillingType) => {
    const index = BILLING_TYPES.indexOf(type);
    return index === -1 ? BILLING_TYPES.length : index;
  };
  const groups = new Map<BillingType, T[]>();
  for (const item of items) {
    const group = groups.get(item.billingType);
    if (group) group.push(item);
    else groups.set(item.billingType, [item]);
  }
  let nextLineNumber = 1;
  return [...groups.entries()]
    .sort(([a], [b]) => order(a) - order(b))
    .map(([billingType, groupItems]) => {
      const firstLineNumber = nextLineNumber;
      nextLineNumber += groupItems.length;
      return { billingType, label: BILLING_TYPE_GROUP_LABELS[billingType] ?? billingType, items: groupItems, firstLineNumber };
    });
}
