import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { useCanViewProfit } from '@/features/auth/useCanViewProfit';
import { formatRupees, hospitalShareFromCost, hospitalShareOfCharge } from '../tariff';

interface LabShareFieldProps {
  id: string;
  /** The percentage as typed; '' when none is entered. */
  value: string;
  onChange: (value: string) => void;
  price: unknown;
  /** What the lab charges for it (its running cost); 0 while not costed. */
  runningCost: unknown;
  /** Who gets the rest, e.g. "Q Lab" or "Our lab". */
  labName: string;
  error?: string;
  disabled?: boolean;
}

/**
 * The hospital's fixed share of a lab test's or package's price, for the Lab Collection report
 * (ADR-286): the percentage, the rupees each side gets, and — while it is blank or differs — the
 * percentage the price and running cost give, with a button to use it. It is the hospital's
 * profit, so it shows only to those who see profit (ADR-157).
 */
export function LabShareField({ id, value, onChange, price, runningCost, labName, error, disabled = false }: LabShareFieldProps) {
  const canViewProfit = useCanViewProfit();
  if (!canViewProfit) return null;

  const entered = value.trim() === '' ? null : Number(value);
  const percent = entered !== null && entered >= 0 && entered <= 100 ? entered : null;
  const amount = Number(price) || 0;
  const hospital = percent === null ? 0 : hospitalShareOfCharge(amount, percent);
  const labPercent = percent === null ? 0 : Math.round((100 - percent) * 100) / 100;
  const fromCost = hospitalShareFromCost(price, runningCost);

  return (
    <div className="flex flex-col gap-1.5 border-t border-dashed border-border pt-4">
      <Label htmlFor={id}>Hospital's share of the price (%)</Label>
      <Input id={id} type="number" min={0} max={100} step="any" placeholder="e.g. 40" value={value} disabled={disabled} onChange={(event) => onChange(event.target.value)} />
      {error && <p className="text-sm text-destructive">{error}</p>}
      <p className="text-xs text-muted-foreground">
        {percent === null
          ? 'For the Lab Collection report. Left blank, the report splits the price by the running cost.'
          : `Hospital ${formatRupees(hospital)}, ${labName} ${formatRupees(Math.round((amount - hospital) * 100) / 100)} (${labPercent}%).`}
      </p>
      {fromCost !== null && fromCost !== percent && (
        <div className="flex flex-wrap items-center gap-2 rounded-md bg-amber-100 px-3 py-2 text-xs text-amber-900 dark:bg-amber-950 dark:text-amber-200">
          <span>Price and running cost give {fromCost}%.</span>
          {!disabled && (
            <Button type="button" variant="outline" size="sm" onClick={() => onChange(String(fromCost))}>
              Use {fromCost}%
            </Button>
          )}
        </div>
      )}
    </div>
  );
}
