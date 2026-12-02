import type { ApiError } from '@hms/shared';
import { zodResolver } from '@hookform/resolvers/zod';
import { Controller, useForm, useWatch } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Switch } from '@/components/ui/switch';
import { ProfitBreakdownView } from '@/features/diagnostics/components/ProfitBreakdownView';
import { computeProfit } from '@/features/diagnostics/tariff';
import { cn } from '@/lib/utils';
import { DEFAULT_PROCEDURE_VALUES, procedureFormSchema, type ProcedureFormValues } from '../procedureForm';

interface ProcedureFormProps {
  defaultValues?: ProcedureFormValues;
  onSubmit: (values: ProcedureFormValues) => void;
  onCancel: () => void;
  isSubmitting: boolean;
  submitLabel: string;
  apiError: ApiError | null;
}

/**
 * A procedure's create/edit form (ADR-169), laid out like a radiology service's (ADR-140): its
 * details on the left and, on the right, the price, the doctor's share and the hospital's running
 * cost, with the profit and profit % worked out as they're typed. A procedure whose doctor's
 * charge varies takes it at billing instead (ADR-161), so it has no doctor's share here.
 */
export function ProcedureForm({ defaultValues, onSubmit, onCancel, isSubmitting, submitLabel, apiError }: ProcedureFormProps) {
  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<ProcedureFormValues>({
    resolver: zodResolver(procedureFormSchema),
    defaultValues: defaultValues ?? DEFAULT_PROCEDURE_VALUES,
  });

  const [price, doctorCharge, costPrice, doctorChargeAtBilling] = useWatch({ control, name: ['price', 'doctorCharge', 'costPrice', 'doctorChargeAtBilling'] });
  const breakdown = computeProfit(price, costPrice, doctorChargeAtBilling ? 0 : doctorCharge);
  const serverErrors = apiError?.validationErrors?.map((error) => error.message).filter(Boolean) ?? [];

  return (
    <form onSubmit={handleSubmit(onSubmit)} noValidate className="mx-auto flex w-full max-w-6xl flex-col gap-6">
      {apiError && (
        <div role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {serverErrors.length > 0 ? serverErrors.join(' ') : apiError.message}
        </div>
      )}

      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_380px]">
        <div className="flex min-w-0 flex-col gap-6">
          <Card>
            <CardHeader>
              <CardTitle className="text-base">Procedure details</CardTitle>
            </CardHeader>
            <CardContent className="grid gap-4 sm:grid-cols-2">
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="pr-name">Procedure name</Label>
                <Input id="pr-name" {...register('name')} />
                {errors.name && <p className="text-sm text-destructive">{errors.name.message}</p>}
              </div>

              <div className="flex flex-col gap-1.5">
                <Label htmlFor="pr-category">Section</Label>
                <Input id="pr-category" placeholder="e.g. Procedural Charges" {...register('category')} />
                <p className="text-xs text-muted-foreground">The Price List heading it sits under.</p>
                {errors.category && <p className="text-sm text-destructive">{errors.category.message}</p>}
              </div>

              <div className="flex flex-col gap-1.5">
                <span className="text-sm font-medium leading-none text-foreground">Status</span>
                <Controller
                  name="isActive"
                  control={control}
                  render={({ field }) => (
                    <div className="flex h-10 items-center gap-2">
                      <Switch checked={field.value} onCheckedChange={field.onChange} aria-label="Active" />
                      <span className="text-sm text-muted-foreground">{field.value ? 'Active — can be billed' : 'Inactive'}</span>
                    </div>
                  )}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <Label htmlFor="pr-sortOrder">List order</Label>
                <Input id="pr-sortOrder" type="number" min={1} step={1} placeholder="e.g. 10" {...register('sortOrder')} />
                <p className="text-xs text-muted-foreground">Where it sits in the Price List — lower comes first. Blank lists it at the end of its section.</p>
                {errors.sortOrder && <p className="text-sm text-destructive">{errors.sortOrder.message}</p>}
              </div>
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle className="text-base">Doctor's charge at billing</CardTitle>
              <CardDescription>
                For a procedure whose doctor's fee changes from case to case: the counter enters it on the bill, on top of the price, and all of it goes
                to the doctor. Such a procedure has no doctor's share here.
              </CardDescription>
            </CardHeader>
            <CardContent>
              <Controller
                name="doctorChargeAtBilling"
                control={control}
                render={({ field }) => (
                  <div className="flex items-center gap-2">
                    <Switch id="pr-doctorChargeAtBilling" checked={field.value} onCheckedChange={field.onChange} />
                    <Label htmlFor="pr-doctorChargeAtBilling" className="cursor-pointer">
                      Doctor's charge entered at billing
                    </Label>
                  </div>
                )}
              />
            </CardContent>
          </Card>
        </div>

        <Card className="border-primary/30 lg:sticky lg:top-4">
          <CardHeader>
            <CardTitle className="text-base">Standard rate and profit</CardTitle>
            <CardDescription>
              {doctorChargeAtBilling
                ? "Enter the price and our running cost. The doctor's charge is added at billing. Profit is worked out for you."
                : "Enter the price, the doctor's share and our running cost. Income and profit are worked out for you."}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="pr-price">Price — patient pays (₹)</Label>
              <Input id="pr-price" type="number" min={0} step="any" className="text-lg font-semibold" {...register('price')} />
              {errors.price && <p className="text-sm text-destructive">{errors.price.message}</p>}
            </div>

            <div className={cn('grid gap-4', !doctorChargeAtBilling && 'sm:grid-cols-2 lg:grid-cols-1 xl:grid-cols-2')}>
              {!doctorChargeAtBilling && (
                <div className="flex flex-col gap-1.5">
                  <Label htmlFor="pr-doctorCharge">Doctor's share (₹)</Label>
                  <Input id="pr-doctorCharge" type="number" min={0} step="any" {...register('doctorCharge')} />
                  {errors.doctorCharge && <p className="text-sm text-destructive">{errors.doctorCharge.message}</p>}
                </div>
              )}
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="pr-costPrice">Running cost (₹)</Label>
                <Input id="pr-costPrice" type="number" min={0} step="any" {...register('costPrice')} />
                {errors.costPrice && <p className="text-sm text-destructive">{errors.costPrice.message}</p>}
              </div>
            </div>
            <p className="text-xs text-muted-foreground">
              {doctorChargeAtBilling
                ? 'Dressings, consumables and other materials for one procedure. Leave 0 if not yet costed.'
                : 'Dressings, consumables and other materials for one procedure. Leave both at 0 if not yet costed.'}
            </p>

            <ProfitBreakdownView breakdown={breakdown} showDoctorShare={!doctorChargeAtBilling} />
          </CardContent>
        </Card>
      </div>

      <div className="sticky bottom-0 z-10 -mx-4 flex justify-end gap-3 border-t border-border bg-background/95 px-4 py-3 backdrop-blur supports-[backdrop-filter]:bg-background/80">
        <Button type="button" variant="outline" onClick={onCancel} disabled={isSubmitting}>
          Cancel
        </Button>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Saving…' : submitLabel}
        </Button>
      </div>
    </form>
  );
}
