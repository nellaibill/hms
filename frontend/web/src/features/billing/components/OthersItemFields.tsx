import { Controller, useFormContext, type FieldErrors, type FieldValues } from 'react-hook-form';
import { Input } from '@/components/ui/input';
import { Field } from '@/features/patients/components/FormSection';
import { cn } from '@/lib/utils';
import { formatCurrency } from '../billingCalculations';
import { othersChargeTooLowMessage } from '../billingValidation';

interface OthersItemFieldsProps {
  /** The row's path in the billing form, e.g. "procedure.0". */
  basePath: string;
  /** A procedure or scan has a doctor's charge; an injection doesn't (its whole cost is the
   * hospital's running cost). */
  withDoctorCharge: boolean;
}

/** A row's error for one field, read off the form's nested errors by its path. */
function fieldError(errors: FieldErrors<FieldValues>, path: string): string | undefined {
  const found = path.split('.').reduce<unknown>((node, key) => (node as Record<string, unknown> | undefined)?.[key], errors);
  return (found as { message?: string } | undefined)?.message;
}

/** Turns a number box's text into the amount: blank is null (not entered yet), and a leading
 * zero typed over ("0600") is dropped, as in the bedside amount box. */
function amountFrom(input: HTMLInputElement): number | null {
  let raw = input.value;
  if (/^0+(?=\d)/.test(raw)) {
    raw = raw.replace(/^0+/, '');
    input.value = raw;
  }
  return raw === '' ? null : Number(raw);
}

/**
 * ADR-162: the fields of an "Others - Specify" procedure, injection or scan — something not in
 * the Price List. The counter types what it is and enters the doctor's charge (procedure or scan
 * only), the hospital's running cost and the charge to the patient; the reports split the money
 * by these amounts. The charge can't be less than the doctor's charge + running cost: the line
 * under the fields shows what the hospital keeps, and the same rule blocks saving.
 */
export function OthersItemFields({ basePath, withDoctorCharge }: OthersItemFieldsProps) {
  const {
    control,
    watch,
    setError,
    clearErrors,
    formState: { errors },
  } = useFormContext();
  const doctorCharge = withDoctorCharge ? Number(watch(`${basePath}.doctorCharge`)) || 0 : 0;
  const runningCost = Number(watch(`${basePath}.runningCost`)) || 0;
  const charge = Number(watch(`${basePath}.charge`)) || 0;
  const minimum = doctorCharge + runningCost;
  const hospitalShare = charge - minimum;

  // Checked as it's typed, like the bedside amount: a charge below the costs is flagged at once.
  function checkCharge(nextCharge: number, nextMinimum: number) {
    if (nextCharge < nextMinimum) setError(`${basePath}.charge`, { type: 'manual', message: othersChargeTooLowMessage(nextMinimum) });
    else clearErrors(`${basePath}.charge`);
  }

  const amountBox = (name: 'doctorCharge' | 'runningCost' | 'charge', label: string, placeholder: string) => (
    <Field label={label} htmlFor={`${basePath}-${name}`} error={fieldError(errors, `${basePath}.${name}`)} className="flex w-full flex-col gap-1 sm:w-44">
      <Controller
        name={`${basePath}.${name}`}
        control={control}
        render={({ field }) => (
          <Input
            id={`${basePath}-${name}`}
            type="number"
            min={0}
            inputMode="decimal"
            placeholder={placeholder}
            aria-required="true"
            value={field.value ?? ''}
            onFocus={(e) => e.target.select()}
            onChange={(e) => {
              const amount = amountFrom(e.target);
              // The charge is never null: blank reads as ₹0 until something is typed.
              field.onChange(name === 'charge' ? (amount ?? 0) : amount);
              if (amount !== null && amount < 0) {
                setError(`${basePath}.${name}`, { type: 'manual', message: 'Cannot be negative' });
                return;
              }
              if (name !== 'charge') clearErrors(`${basePath}.${name}`);
              const nextDoctor = name === 'doctorCharge' ? (amount ?? 0) : doctorCharge;
              const nextRunning = name === 'runningCost' ? (amount ?? 0) : runningCost;
              checkCharge(name === 'charge' ? (amount ?? 0) : charge, nextDoctor + nextRunning);
            }}
            onBlur={field.onBlur}
          />
        )}
      />
    </Field>
  );

  return (
    <div className="flex w-full flex-col gap-2">
      <div className="flex flex-wrap items-start gap-3">
        <Field label="Specify" htmlFor={`${basePath}-customName`} error={fieldError(errors, `${basePath}.customName`)} className="flex min-w-[220px] flex-1 flex-col gap-1">
          <Controller
            name={`${basePath}.customName`}
            control={control}
            render={({ field }) => (
              <Input
                id={`${basePath}-customName`}
                maxLength={100}
                placeholder="What is it? e.g. Wound wash with dressing"
                aria-required="true"
                value={field.value ?? ''}
                onChange={(e) => {
                  field.onChange(e.target.value);
                  if (e.target.value.trim()) clearErrors(`${basePath}.customName`);
                }}
                onBlur={field.onBlur}
              />
            )}
          />
        </Field>
        {withDoctorCharge && amountBox('doctorCharge', "Doctor's charge (₹)", 'e.g. 1500')}
        {amountBox('runningCost', "Hospital's running cost (₹)", 'e.g. 400')}
        {amountBox('charge', 'Charge (₹)', 'Charged to patient')}
      </div>
      <p className={cn('text-xs', hospitalShare < 0 ? 'font-medium text-destructive' : 'text-muted-foreground')}>
        {withDoctorCharge ? `Doctor ${formatCurrency(doctorCharge)} · ` : ''}Running cost {formatCurrency(runningCost)} · Hospital keeps {formatCurrency(hospitalShare)}
      </p>
    </div>
  );
}
