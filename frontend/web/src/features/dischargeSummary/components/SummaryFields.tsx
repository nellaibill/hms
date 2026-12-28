import type { UseFormRegisterReturn } from 'react-hook-form';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';

const textareaClassName =
  'flex w-full rounded-md border border-input bg-background px-3 py-2 text-sm shadow-sm placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2';

interface SummaryFieldProps {
  id: string;
  label: string;
  registration: UseFormRegisterReturn;
  error?: string;
}

export function TextField({ id, label, registration, error, placeholder }: SummaryFieldProps & { placeholder?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Input id={id} placeholder={placeholder} {...registration} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}

export function NumberField({ id, label, registration, error, step }: SummaryFieldProps & { step?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Input id={id} type="number" step={step ?? '0.1'} {...registration} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}

export function TextAreaField({ id, label, registration, error, rows = 3, placeholder }: SummaryFieldProps & { rows?: number; placeholder?: string }) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <textarea id={id} rows={rows} placeholder={placeholder} {...registration} className={textareaClassName} />
      {error && <p className="text-sm text-destructive">{error}</p>}
    </div>
  );
}
