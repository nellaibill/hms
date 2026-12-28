import { FOOD_INSTRUCTIONS, type DischargeSummaryFormValues } from '@hms/shared';
import { Plus, Trash2 } from 'lucide-react';
import { Controller, useFieldArray, type Control, type FieldErrors, type UseFormRegister } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { cn } from '@/lib/utils';

const foodInstructionLabels: Record<(typeof FOOD_INSTRUCTIONS)[number], string> = {
  BeforeFood: 'Before food',
  AfterFood: 'After food',
};

interface DischargeMedicationsTableProps {
  control: Control<DischargeSummaryFormValues>;
  register: UseFormRegister<DischargeSummaryFormValues>;
  errors: FieldErrors<DischargeSummaryFormValues>;
  /** The departments' own forms have their own headings and a Frequency column: 'orthopaedic'
   * (ADR-283) beside the four quantities, 'obgyn' (ADR-284) with one Quantity instead of them. */
  layout?: 'standard' | 'orthopaedic' | 'obgyn';
}

const COLUMN_LABELS = {
  standard: { drug: 'Drug', dose: 'Dose', morning: 'M', noon: 'N', evening: 'E', night: 'N', days: 'Days', food: 'Food' },
  orthopaedic: {
    drug: 'Name of the Drug',
    dose: 'Dosage',
    morning: 'Mor',
    noon: 'Noon',
    evening: 'Eve',
    night: 'Ngt',
    days: 'No. of Days',
    food: 'BF/AF (Food)',
  },
  obgyn: { drug: 'Name of the Drug', dose: 'Dosage', morning: '', noon: '', evening: '', night: '', days: 'No. of Days', food: 'BF/AF (Food)' },
};

/**
 * Dynamic add/remove row table for the Discharge Medications section — columns match the
 * approved plan's PDF layout (drug/dose/route/M/N/E/N qty/days/food-instruction). Discharge
 * medications can't be sourced from Pharmacy (no Prescription entity with dose/route/
 * frequency), so this is direct entry, replaced wholesale on every save (list-sync, no
 * per-line CRUD — mirrors the backend's UpdateDischargeSummaryRequest.Medications).
 */
export function DischargeMedicationsTable({ control, register, errors, layout = 'standard' }: DischargeMedicationsTableProps) {
  const labels = COLUMN_LABELS[layout];
  const showFrequency = layout !== 'standard';
  const showTotalQuantity = layout === 'obgyn';
  // Wide enough to read a "0.5" beside the number box's own arrows.
  const quantityWidth = layout === 'orthopaedic' ? 'w-[4.5rem]' : 'w-14';
  const { fields, append, remove } = useFieldArray({ control, name: 'medications' });

  function addRow() {
    append({
      sortOrder: fields.length,
      drugName: '',
      dose: '',
      route: '',
      morningQty: 0,
      noonQty: 0,
      eveningQty: 0,
      nightQty: 0,
      durationDays: 0,
      foodInstruction: 'AfterFood',
      frequency: '',
      quantity: '',
    });
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="overflow-x-auto rounded-md border border-border">
        <table className={cn('w-full text-sm', layout === 'orthopaedic' ? 'min-w-[1080px]' : 'min-w-[880px]')}>
          <thead className="bg-sidebar-active text-xs uppercase text-sidebar-active-foreground">
            <tr>
              <th className={cn(showFrequency && 'w-56', 'px-2 py-2 text-left')}>{labels.drug}</th>
              <th className={cn(showFrequency && 'w-28', 'px-2 py-2 text-left')}>{labels.dose}</th>
              <th className={cn(showFrequency && 'w-24', 'px-2 py-2 text-left')}>Route</th>
              {showFrequency && <th className="w-28 px-2 py-2 text-left">Frequency</th>}
              {!showTotalQuantity && (
                <>
                  <th className={cn(quantityWidth, 'px-2 py-2 text-left')}>{labels.morning}</th>
                  <th className={cn(quantityWidth, 'px-2 py-2 text-left')}>{labels.noon}</th>
                  <th className={cn(quantityWidth, 'px-2 py-2 text-left')}>{labels.evening}</th>
                  <th className={cn(quantityWidth, 'px-2 py-2 text-left')}>{labels.night}</th>
                </>
              )}
              <th className={cn(showTotalQuantity ? 'w-24' : showFrequency ? 'w-[4.5rem]' : 'w-16', 'px-2 py-2 text-left')}>{labels.days}</th>
              {showTotalQuantity && <th className="w-28 px-2 py-2 text-left">Quantity</th>}
              <th className={cn(showFrequency && 'w-32', 'px-2 py-2 text-left')}>{labels.food}</th>
              <th className="w-10 px-2 py-2" />
            </tr>
          </thead>
          <tbody>
            {fields.length === 0 && (
              <tr>
                <td colSpan={showTotalQuantity ? 8 : showFrequency ? 11 : 10} className="px-2 py-4 text-center text-muted-foreground">
                  No medications added yet.
                </td>
              </tr>
            )}
            {fields.map((field, index) => (
              <tr key={field.id} className="border-t border-border align-top">
                <td className="px-2 py-1.5">
                  <Input aria-label="Drug name" {...register(`medications.${index}.drugName`)} />
                  {errors.medications?.[index]?.drugName && (
                    <p className="mt-1 text-xs text-destructive">{errors.medications[index]?.drugName?.message}</p>
                  )}
                </td>
                <td className="px-2 py-1.5">
                  <Input aria-label="Dose" {...register(`medications.${index}.dose`)} />
                  {errors.medications?.[index]?.dose && <p className="mt-1 text-xs text-destructive">{errors.medications[index]?.dose?.message}</p>}
                </td>
                <td className="px-2 py-1.5">
                  <Input aria-label="Route" {...register(`medications.${index}.route`)} />
                  {errors.medications?.[index]?.route && <p className="mt-1 text-xs text-destructive">{errors.medications[index]?.route?.message}</p>}
                </td>
                {showFrequency && (
                  <td className="px-2 py-1.5">
                    <Input aria-label="Frequency" {...register(`medications.${index}.frequency`)} />
                    {errors.medications?.[index]?.frequency && (
                      <p className="mt-1 text-xs text-destructive">{errors.medications[index]?.frequency?.message}</p>
                    )}
                  </td>
                )}
                {!showTotalQuantity && (
                  <>
                    <td className="px-2 py-1.5">
                      <Input aria-label="Morning quantity" type="number" step="0.5" min={0} {...register(`medications.${index}.morningQty`)} />
                    </td>
                    <td className="px-2 py-1.5">
                      <Input aria-label="Noon quantity" type="number" step="0.5" min={0} {...register(`medications.${index}.noonQty`)} />
                    </td>
                    <td className="px-2 py-1.5">
                      <Input aria-label="Evening quantity" type="number" step="0.5" min={0} {...register(`medications.${index}.eveningQty`)} />
                    </td>
                    <td className="px-2 py-1.5">
                      <Input aria-label="Night quantity" type="number" step="0.5" min={0} {...register(`medications.${index}.nightQty`)} />
                    </td>
                  </>
                )}
                <td className="px-2 py-1.5">
                  <Input aria-label="Duration in days" type="number" min={0} {...register(`medications.${index}.durationDays`)} />
                </td>
                {showTotalQuantity && (
                  <td className="px-2 py-1.5">
                    <Input aria-label="Quantity" {...register(`medications.${index}.quantity`)} />
                    {errors.medications?.[index]?.quantity && (
                      <p className="mt-1 text-xs text-destructive">{errors.medications[index]?.quantity?.message}</p>
                    )}
                  </td>
                )}
                <td className="px-2 py-1.5">
                  <Controller
                    control={control}
                    name={`medications.${index}.foodInstruction`}
                    render={({ field: foodField }) => (
                      <Select value={foodField.value} onValueChange={foodField.onChange}>
                        <SelectTrigger aria-label="Food instruction">
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {FOOD_INSTRUCTIONS.map((instruction) => (
                            <SelectItem key={instruction} value={instruction}>
                              {foodInstructionLabels[instruction]}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  />
                </td>
                <td className="px-2 py-1.5">
                  <Button type="button" variant="ghost" size="icon" aria-label="Remove medication" onClick={() => remove(index)}>
                    <Trash2 className="h-4 w-4 text-destructive" />
                  </Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <Button type="button" variant="outline" size="sm" className="w-fit gap-1.5" onClick={addRow}>
        <Plus className="h-4 w-4" />
        Add Medication
      </Button>
    </div>
  );
}
