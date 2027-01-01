import { z } from 'zod';
import { DIAGNOSTIC_SAMPLE_TYPES, DIAGNOSTIC_SERVICE_TYPES } from '../../dtos/diagnostics/diagnosticService';

/** A Price List place (ADR-154): blank for "not placed yet", else a whole number from 1 to
 * 99999 — mirrors the backend's ListOrderRules. */
export const listOrderSchema = z.preprocess(
  (value) => (value === '' || value === null || (typeof value === 'number' && Number.isNaN(value)) ? undefined : value),
  z.coerce.number().int('Whole numbers only').min(1, 'From 1 up').max(99999, 'Up to 99999').optional(),
);

/** A lab test's or package's fixed hospital share (ADR-286): blank for "not entered", else 0 to
 * 100 percent with at most two decimals — mirrors the backend's LabShareRules. */
export const hospitalSharePercentSchema = z.preprocess(
  (value) => (value === '' || value === null || (typeof value === 'number' && Number.isNaN(value)) ? undefined : value),
  z.coerce
    .number({ invalid_type_error: 'Enter a percentage from 0 to 100' })
    .min(0, 'From 0 to 100')
    .max(100, 'From 0 to 100')
    .refine((percent) => Math.round(percent * 100) / 100 === percent, 'At most two decimals')
    .optional(),
);

/**
 * Mirrors HMS.Modules.Masters.Application.Validators.DiagnosticServiceValidators — Code
 * (create-only, natural key, immutable after creation), Name, Category, and Service Type are
 * required; Provider is required only when Outsourced is checked (superRefine below), same
 * rule the backend validator enforces. Client-side convenience only, the backend remains
 * authoritative (docs/ApiStandards.md §7, docs/FrontendArchitecture.md §9).
 */
/** One Radiology rate option row on the service form (ADR-140). `id` is kept for an existing
 * option so the backend updates it in place. */
export const diagnosticServiceRateOptionSchema = z.object({
  id: z.string().optional(),
  name: z.string().trim().min(1, 'Name is required').max(40, 'Up to 40 characters'),
  price: z.coerce.number().min(0, 'Must be zero or greater'),
  doctorCharge: z.coerce.number().min(0, 'Must be zero or greater'),
  costPrice: z.coerce.number().min(0, 'Must be zero or greater'),
});

const diagnosticServiceCommonSchema = {
  name: z.string().trim().min(1, 'Name is required').max(200),
  categoryId: z.string().trim().min(1, 'Category is required'),
  serviceType: z.enum(DIAGNOSTIC_SERVICE_TYPES, { errorMap: () => ({ message: 'Service type is required' }) }),
  isOutsourced: z.boolean(),
  providerId: z.string().trim().optional().or(z.literal('')),
  price: z.coerce.number().min(0, 'Must be zero or greater'),
  costPrice: z.coerce.number().min(0, 'Must be zero or greater'),
  isActive: z.boolean(),
  // ADR-140 — Radiology only. A lab test's form never shows these; its page sends 0, no bedside
  // add-on and no rate options whatever they hold.
  doctorCharge: z.coerce.number().min(0, 'Must be zero or greater').default(0),
  bedsideEnabled: z.boolean().default(false),
  bedsidePrice: z.coerce.number().min(0, 'Must be zero or greater').default(0),
  bedsideDoctorCharge: z.coerce.number().min(0, 'Must be zero or greater').default(0),
  rateOptions: z.array(diagnosticServiceRateOptionSchema).max(10, 'At most 10 rate options').default([]),
  // ADR-154 — where it's listed. The sample is a lab test's only; '' for none.
  sampleType: z.enum(DIAGNOSTIC_SAMPLE_TYPES).or(z.literal('')).default(''),
  sortOrder: listOrderSchema,
  // ADR-196 — Radiology only: Radiology Billing asks how many are billed.
  quantityAtBilling: z.boolean().default(false),
  // ADR-286 — Laboratory only: the hospital's fixed part of the price, in percent.
  hospitalSharePercent: hospitalSharePercentSchema,
};

function providerRequiredWhenOutsourced(
  data: { isOutsourced: boolean; providerId?: string; serviceType: string; rateOptions: { name: string }[] },
  ctx: z.RefinementCtx,
) {
  if (data.isOutsourced && !data.providerId) {
    ctx.addIssue({ code: z.ZodIssueCode.custom, path: ['providerId'], message: 'Provider is required for an outsourced service' });
  }
  // Mirrors DiagnosticServiceTariffRules: each rate option needs a different name.
  if (data.serviceType === 'Radiology') {
    const seen = new Set<string>();
    data.rateOptions.forEach((option, index) => {
      const key = option.name.trim().toLowerCase();
      if (key && seen.has(key)) {
        ctx.addIssue({ code: z.ZodIssueCode.custom, path: ['rateOptions', index, 'name'], message: 'Each rate option needs a different name' });
      }
      seen.add(key);
    });
  }
}

export const createDiagnosticServiceSchema = z
  .object({
    code: z.string().trim().min(1, 'Code is required').max(30),
    ...diagnosticServiceCommonSchema,
  })
  .superRefine(providerRequiredWhenOutsourced);

export const updateDiagnosticServiceSchema = z
  .object({
    code: z.string().trim().min(1, 'Code is required').max(30),
    ...diagnosticServiceCommonSchema,
  })
  .superRefine(providerRequiredWhenOutsourced);

export type DiagnosticServiceFormValues = z.infer<typeof createDiagnosticServiceSchema>;
export type DiagnosticServiceRateOptionFormValues = z.infer<typeof diagnosticServiceRateOptionSchema>;
