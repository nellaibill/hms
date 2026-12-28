import { MAX_PREVIOUS_DELIVERIES, type DischargeSummaryFormValues } from '@hms/shared';
import { Plus } from 'lucide-react';
import { useFieldArray, type Control, type FieldErrors, type UseFormRegister } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { BLANK_DELIVERY } from '../previousDeliveries';

const COLUMNS = [
  { key: 'year', label: 'Year', width: 'w-28' },
  { key: 'gestationalAge', label: 'GA', width: 'w-28' },
  { key: 'modeOfDelivery', label: 'Mode of Delivery', width: 'w-44' },
  { key: 'indication', label: 'Indication', width: '' },
  { key: 'babyDetails', label: 'Baby Details', width: '' },
] as const;

interface PreviousDeliveriesTableProps {
  control: Control<DischargeSummaryFormValues>;
  register: UseFormRegister<DischargeSummaryFormValues>;
  errors: FieldErrors<DischargeSummaryFormValues>;
}

/** The Obstetrics form's obstetric history: one row for each earlier delivery (ADR-284). */
export function PreviousDeliveriesTable({ control, register, errors }: PreviousDeliveriesTableProps) {
  const { fields, append } = useFieldArray({ control, name: 'obstetricsGynaecology.previousDeliveries' });

  return (
    <div className="flex flex-col gap-3">
      <div className="overflow-x-auto rounded-md border border-border">
        <table className="w-full min-w-[760px] text-sm">
          <thead className="bg-sidebar-active text-xs uppercase text-sidebar-active-foreground">
            <tr>
              <th className="w-14 px-2 py-2 text-left">S.No</th>
              {COLUMNS.map((column) => (
                <th key={column.key} className={`${column.width} px-2 py-2 text-left`}>
                  {column.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {fields.map((row, index) => (
              <tr key={row.id} className="border-t border-border align-top">
                <td className="px-2 py-3">{index + 1}</td>
                {COLUMNS.map((column) => {
                  const error = errors.obstetricsGynaecology?.previousDeliveries?.[index]?.[column.key]?.message;
                  return (
                    <td key={column.key} className="px-2 py-1.5">
                      <Input
                        aria-label={`${column.label}, delivery ${index + 1}`}
                        {...register(`obstetricsGynaecology.previousDeliveries.${index}.${column.key}`)}
                      />
                      {error && <p className="mt-1 text-xs text-destructive">{error}</p>}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {fields.length < MAX_PREVIOUS_DELIVERIES && (
        <Button type="button" variant="outline" size="sm" className="w-fit gap-1.5" onClick={() => append({ ...BLANK_DELIVERY })}>
          <Plus className="h-4 w-4" />
          Add Row
        </Button>
      )}
    </div>
  );
}
