import type { LabPaymentStatus } from './types';

/** ADR-219: the bill's payment as the lab sees it, in the words the Radiology list uses. */
export const LAB_PAYMENT_LABELS: Record<LabPaymentStatus, { label: string; variant: 'secondary' | 'warning' | 'success' | 'destructive'; title?: string }> = {
  Paid: { label: 'Paid', variant: 'success', title: 'Every lab test on the bill is paid' },
  PartlyPaid: { label: 'Part paid', variant: 'warning', title: 'Some lab tests on the bill are not paid yet' },
  NotPaid: { label: 'Not Paid', variant: 'destructive', title: 'Billed, payment not collected yet' },
  OnHold: { label: 'On hold', variant: 'warning', title: 'A discount on this bill is waiting for approval' },
  Cancelled: { label: 'Bill cancelled', variant: 'secondary', title: 'This bill was cancelled' },
};
