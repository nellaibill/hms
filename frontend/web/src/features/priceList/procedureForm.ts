import { listOrderSchema } from '@hms/shared';
import { z } from 'zod';
import type { MasterRecord } from '@/features/masters';

/**
 * A procedure's form values and request body (ADR-169) — procedures are Diagnostic Test master
 * records, priced like a scan: price, doctor's share and running cost.
 */

const amountSchema = z.coerce.number({ invalid_type_error: 'Enter an amount' }).min(0, 'Must be zero or greater');

/** Mirrors the backend's DiagnosticTestValidators for a procedure (ADR-169). */
export const procedureFormSchema = z.object({
  name: z.string().trim().min(1, 'Name is required').max(150, 'Up to 150 characters'),
  category: z.string().trim().max(100, 'Up to 100 characters'),
  isActive: z.boolean(),
  sortOrder: listOrderSchema,
  price: amountSchema,
  doctorCharge: amountSchema,
  costPrice: amountSchema,
  doctorChargeAtBilling: z.boolean(),
});

export type ProcedureFormValues = z.infer<typeof procedureFormSchema>;

export const DEFAULT_PROCEDURE_VALUES: ProcedureFormValues = {
  name: '',
  category: 'Procedural Charges',
  isActive: true,
  sortOrder: undefined,
  price: 0,
  doctorCharge: 0,
  costPrice: 0,
  doctorChargeAtBilling: false,
};

function asNumber(value: unknown): number {
  return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

/** A saved procedure (Diagnostic Test master record) as the form's starting values. */
export function toProcedureFormValues(record: MasterRecord): ProcedureFormValues {
  return {
    name: String(record.name ?? ''),
    category: String(record.category ?? ''),
    isActive: record.isActive !== false,
    sortOrder: typeof record.sortOrder === 'number' ? record.sortOrder : undefined,
    price: asNumber(record.price),
    doctorCharge: asNumber(record.doctorCharge),
    costPrice: asNumber(record.costPrice),
    doctorChargeAtBilling: record.doctorChargeAtBilling === true,
  };
}

/** The form's values as the Diagnostic Test create/update body. A procedure whose doctor's charge
 * is entered at billing sends no doctor's share (the API keeps it at 0 too). Fields the form
 * doesn't show (outsourcing) keep the saved record's values. */
export function toProcedureRequest(values: ProcedureFormValues, existing?: MasterRecord): Record<string, unknown> {
  return {
    name: values.name.trim(),
    serviceType: 'Procedure',
    category: values.category.trim() || null,
    price: values.price,
    costPrice: values.costPrice,
    doctorCharge: values.doctorChargeAtBilling ? 0 : values.doctorCharge,
    doctorChargeAtBilling: values.doctorChargeAtBilling,
    isOutsourced: existing?.isOutsourced === true,
    referenceLab: existing?.referenceLab ?? null,
    isActive: values.isActive,
    sortOrder: values.sortOrder ?? null,
  };
}
