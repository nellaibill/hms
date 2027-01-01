import type { ReactNode } from 'react';
import type { UseFormRegisterReturn } from 'react-hook-form';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { cn } from '@/lib/utils';

const textareaClassName =
  'flex w-full rounded-md border border-input bg-background px-3 py-2 text-sm shadow-sm placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2';

interface SummaryFieldProps {
  id: string;
  label: string;
  registration: UseFormRegisterReturn;
  error?: string;
  /** Shown beside the label. */
  actions?: ReactNode;
}

function FieldLabel({ id, label, actions }: Pick<SummaryFieldProps, 'id' | 'label' | 'actions'>) {
  if (!actions) return <Label htmlFor={id}>{label}</Label>;
  return (
    <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
      <Label htmlFor={id}>{label}</Label>
      <div className="flex flex-wrap items-center gap-1.5">{actions}</div>
    </div>
  );
}

export function TextField({ id, label, registration, error, actions, placeholder }: SummaryFieldProps & { placeholder?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <FieldLabel id={id} label={label} actions={actions} />
      <Input id={id} placeholder={placeholder} {...registration} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}

export function NumberField({ id, label, registration, error, actions, step }: SummaryFieldProps & { step?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <FieldLabel id={id} label={label} actions={actions} />
      <Input id={id} type="number" step={step ?? '0.1'} {...registration} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}

export function TextAreaField({ id, label, registration, error, actions, rows = 3, placeholder }: SummaryFieldProps & { rows?: number; placeholder?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <FieldLabel id={id} label={label} actions={actions} />
      <textarea id={id} rows={rows} placeholder={placeholder} {...registration} className={textareaClassName} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}

/** A detail that comes from its own record and can't be changed here: a shaded box, which still
 * lets the text be selected and copied. Pass rows for one that runs over several lines. */
export function ReadOnlyField({ id, label, value, rows }: { id: string; label: string; value: string; rows?: number }) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      {rows ? (
        <textarea id={id} rows={rows} value={value} readOnly className={cn(textareaClassName, 'bg-muted')} />
      ) : (
        <Input id={id} value={value} readOnly className="bg-muted" />
      )}
    </div>
  );
}
