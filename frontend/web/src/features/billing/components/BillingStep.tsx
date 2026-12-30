import { zodResolver } from '@hookform/resolvers/zod';
import { forwardRef, useEffect, useImperativeHandle, useState } from 'react';
import { FormProvider, useForm } from 'react-hook-form';
import { useAuth } from '@/features/auth/AuthContext';
import { BILLING_TYPE_PERMISSIONS } from '@/features/auth/billingPermissions';
import { useLiveErrorRefresh } from '@/hooks/useLiveErrorRefresh';
import { isConsultationEntryActive } from '../billingActivity';
import { billingFormSchema, defaultBillingFormValues, emptyConsultation, type BillingFormValues } from '../billingValidation';
import type { BillingType } from '../types';
import { BillingSummaryCard } from './BillingSummaryCard';
import { ConsultationBillingCard } from './ConsultationBillingCard';
import { InjectionBillingCard } from './InjectionBillingCard';
import { LaboratoryBillingCard } from './LaboratoryBillingCard';
import { ProcedureBillingCard } from './ProcedureBillingCard';
import { RadiologyBillingCard } from './RadiologyBillingCard';

export interface BillingStepHandle {
  /** Validates every category (marking all as "attempted" so error dots appear) — call before letting the wizard proceed past Billing. */
  validate: () => Promise<boolean>;
  getValues: () => BillingFormValues;
  /** Takes these consultants' consultation rows off the bill (ADR-229: their consultation is
   * already billed on the visit), leaving one blank row when none is left, so the rest of the
   * bill — a File, a lab test — can be saved without them. */
  removeConsultations: (consultantIds: readonly string[]) => void;
}

interface BillingStepProps {
  defaultValues?: BillingFormValues;
  onChange?: (values: BillingFormValues) => void;
  /** Reports whether the Billing tab should show its error dot — true once at least one category has been attempted and currently has an error. */
  onErrorStateChange?: (hasError: boolean) => void;
  /** Reports whether the form has any unsaved edits — true the moment a field first differs from its default, so the caller can warn before navigating away. */
  onDirtyChange?: (isDirty: boolean) => void;
  /** Passed straight through to BillingSummaryCard, which renders the actual save button/error
   * inside its own sticky sidebar — see that component's props for why it lives there instead
   * of below this step. Omit entirely to render the summary with no save action. */
  onSave?: () => void;
  isSaving?: boolean;
  saveError?: string | null;
  saveErrorDetails?: string[];
}

const CATEGORY_FIELD = {
  Consultation: 'consultation',
  Radiology: 'radiology',
  Laboratory: 'laboratory',
  Procedure: 'procedure',
  Injection: 'injection',
  File: 'file',
} as const satisfies Record<BillingType, keyof BillingFormValues>;

const CATEGORY_ORDER: BillingType[] = ['Consultation', 'Radiology', 'Laboratory', 'Procedure', 'Injection', 'File'];

/** ADR-232: the services this role may bill (Roles → Billing). */
function allowedBillingTypes(hasPermission: (key: string) => boolean): Record<BillingType, boolean> {
  return Object.fromEntries(CATEGORY_ORDER.map((type) => [type, hasPermission(BILLING_TYPE_PERMISSIONS[type])])) as Record<BillingType, boolean>;
}

/** The form's starting values without lines this role may not bill — a consultation prefilled
 * from the visit, or tests the doctor ordered, start blank instead, so the bill never carries a
 * line the API would refuse. */
function withoutDisallowedLines(values: BillingFormValues, allowed: Record<BillingType, boolean>): BillingFormValues {
  const result = { ...values };
  for (const type of CATEGORY_ORDER) {
    if (!allowed[type]) {
      const field = CATEGORY_FIELD[type];
      (result as Record<string, unknown>)[field] = defaultBillingFormValues[field];
    }
  }
  return result;
}

/**
 * Step 5 of the registration wizard. Owns its own useForm/zod resolver rather than being
 * folded into the patient form's schema — Billing is its own bounded context (see the
 * normalized Billing/BillingItem model), so PatientRegistrationForm just drives it via the
 * exposed `validate`/`getValues` handle the same way it drives per-tab validation elsewhere.
 */
export const BillingStep = forwardRef<BillingStepHandle, BillingStepProps>(function BillingStep(
  { defaultValues, onChange, onErrorStateChange, onDirtyChange, onSave, isSaving, saveError, saveErrorDetails },
  ref,
) {
  // No `mode: 'onChange'` — with a whole-schema Zod resolver (not per-field), that mode fires
  // one full-form async validation pass on every single field change, and several of those
  // firing in quick succession (e.g. filling in a second Collect Payment row: amount, mode
  // select, then another row) can resolve out of order, letting an earlier pass's now-stale
  // result overwrite a later, correct one — surfacing a phantom error on a field that's
  // actually valid. Same root cause and same fix already applied to
  // PatientRegistrationForm.tsx for this exact symptom. Errors still don't start appearing
  // before the user has attempted to proceed (toggleCategory's per-category trigger() on
  // collapse, or Save's full validate()), which matches how every other tab in this app
  // behaves; clearing them once fixed is useLiveErrorRefresh's job below, since RHF's
  // reValidateMode only applies after a real submit.
  const { hasPermission } = useAuth();
  // Read once: the role's switches don't change while the bill is being made.
  const [allowed] = useState(() => allowedBillingTypes(hasPermission));
  const [startValues] = useState(() => withoutDisallowedLines(defaultValues ?? defaultBillingFormValues, allowed));
  const methods = useForm<BillingFormValues>({
    resolver: zodResolver(billingFormSchema),
    defaultValues: startValues,
  });
  const {
    trigger,
    watch,
    getValues,
    setValue,
    setError,
    clearErrors,
    formState: { errors, isDirty },
  } = methods;
  useLiveErrorRefresh({ schema: billingFormSchema, watch, errors, setError, clearErrors });

  // A category starts expanded when its rows were prefilled (see InvoiceCreatePage's
  // billingDefaultValues) — Consultation from the patient's visit, Laboratory/Radiology from the
  // doctor's catalog investigations on that visit's consultation (OPD-01) — so reception sees
  // those charges right away rather than having to click to reveal them.
  const [expanded, setExpanded] = useState<Record<BillingType, boolean>>(() => ({
    Consultation: (startValues.consultation ?? []).some(isConsultationEntryActive),
    Radiology: (startValues.radiology ?? []).some((row) => Boolean(row.serviceId)),
    Laboratory: (startValues.laboratory ?? []).some((row) => Boolean(row.itemId)),
    Procedure: false,
    Injection: false,
    File: false,
  }));
  const [attempted, setAttempted] = useState<ReadonlySet<BillingType>>(new Set());

  // Remembers the last consultant picked in Radiology/Laboratory/Procedure/Injection Billing
  // (the categories with a per-row Consultant field — Injection's since ADR-191; Consultation's
  // is locked to the visit's own department/consultant), so the next row added in any of them
  // starts pre-filled with the same consultant instead of asking reception to reselect them
  // for every line item on the same visit. Plain component state (not part of the RHF form —
  // it's a UI convenience, not billing data) that lives only as long as this BillingStep
  // instance does; InvoiceCreatePage remounts a fresh one per patient (key={patient.id}) and
  // "Bill Another Patient" resets to no patient at all, so this always starts blank for a new
  // billing transaction. It starts as the visit's own consultant (the doctor the patient came
  // to see, prefilled in Consultation Billing), so the first lab test or scan billed on the
  // visit isn't left asking "Consultant is required" for the obvious answer.
  const [lastConsultantId, setLastConsultantId] = useState(() => defaultValues?.consultation?.find((row) => row.fromVisit && row.consultantId)?.consultantId ?? '');

  useImperativeHandle(
    ref,
    () => ({
      validate: async () => {
        const valid = await trigger();
        setAttempted(new Set(CATEGORY_ORDER));
        return valid;
      },
      getValues: () => getValues(),
      removeConsultations: (consultantIds) => {
        const kept = getValues('consultation').filter((row) => !consultantIds.includes(row.consultantId));
        setValue('consultation', kept.length > 0 ? kept : [{ ...emptyConsultation }], { shouldDirty: true });
      },
    }),
    [trigger, getValues, setValue],
  );

  useEffect(() => {
    const subscription = watch((values) => onChange?.(values as BillingFormValues));
    return () => subscription.unsubscribe();
  }, [watch, onChange]);

  useEffect(() => {
    const hasAnyError = CATEGORY_ORDER.some((category) => attempted.has(category) && Boolean(errors[CATEGORY_FIELD[category]]));
    onErrorStateChange?.(hasAnyError);
  }, [errors, attempted, onErrorStateChange]);

  useEffect(() => {
    onDirtyChange?.(isDirty);
  }, [isDirty, onDirtyChange]);

  async function toggleCategory(category: BillingType) {
    const willExpand = !expanded[category];
    if (!willExpand) {
      // Collapsing — validate this card's own fields now, so an error surfaces immediately
      // rather than only on final submit (each card validates independently).
      await trigger(CATEGORY_FIELD[category]);
      setAttempted((prev) => new Set(prev).add(category));
    }
    setExpanded((prev) => ({ ...prev, [category]: willExpand }));
  }

  const hasFieldError = (category: BillingType) => attempted.has(category) && Boolean(errors[CATEGORY_FIELD[category]]);

  return (
    <FormProvider {...methods}>
      {/* 380px matches BrandingForm's own two-column sidebar (frontend/web/src/features/
          branding/components/BrandingForm.tsx) — the widest sidebar width already established
          in this codebase, needed here since Collect Payment now packs three fields (Amount/
          Mode/Reference) per payment row plus the split-payment controls. Two columns only
          from xl, not lg: with the 280px sidebar open, a 1024px viewport leaves ~680px of
          content width, which would crush the billing cards to ~280px beside this column. */}
      <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1fr)_380px]">
        <div className="flex flex-col gap-4">
          {/* ADR-232: a card shows only for a service this role may bill; File sits inside
              Consultation Billing, so that card shows for either. */}
          {(allowed.Consultation || allowed.File) && (
            <ConsultationBillingCard
              expanded={expanded.Consultation}
              onToggle={() => toggleCategory('Consultation')}
              hasError={hasFieldError('Consultation')}
              showConsultation={allowed.Consultation}
              showFile={allowed.File}
            />
          )}
          {allowed.Radiology && (
            <RadiologyBillingCard
              expanded={expanded.Radiology}
              onToggle={() => toggleCategory('Radiology')}
              hasError={hasFieldError('Radiology')}
              defaultConsultantId={lastConsultantId}
              onConsultantSelected={setLastConsultantId}
            />
          )}
          {allowed.Laboratory && (
            <LaboratoryBillingCard
              expanded={expanded.Laboratory}
              onToggle={() => toggleCategory('Laboratory')}
              hasError={hasFieldError('Laboratory')}
              defaultConsultantId={lastConsultantId}
              onConsultantSelected={setLastConsultantId}
            />
          )}
          {allowed.Procedure && (
            <ProcedureBillingCard
              expanded={expanded.Procedure}
              onToggle={() => toggleCategory('Procedure')}
              hasError={hasFieldError('Procedure')}
              defaultConsultantId={lastConsultantId}
              onConsultantSelected={setLastConsultantId}
            />
          )}
          {allowed.Injection && (
            <InjectionBillingCard
              expanded={expanded.Injection}
              onToggle={() => toggleCategory('Injection')}
              hasError={hasFieldError('Injection')}
              defaultConsultantId={lastConsultantId}
              onConsultantSelected={setLastConsultantId}
            />
          )}
        </div>
        <BillingSummaryCard onSave={onSave} isSaving={isSaving} saveError={saveError} saveErrorDetails={saveErrorDetails} />
      </div>
    </FormProvider>
  );
});
