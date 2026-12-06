import { formatCurrency } from '@/features/billing';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import { displayedTotalCost, displayedTotalProfit, grandAmount, type HiddenProfitColumns, type ProfitHeadGroup, type ProfitLabels, type ProfitTotals } from '../profitReport';

interface ProfitTotalsBarProps {
  totals: ProfitTotals;
  lineCount: number;
  labels: ProfitLabels;
  hidden: HiddenProfitColumns;
  showCostSplit?: boolean;
  /** All Services' heads (ADR-171): each one's charge, as a button that goes to its first page. */
  headGroups?: ProfitHeadGroup[];
  onSelectHead?: (group: ProfitHeadGroup) => void;
}

/**
 * OP Report's totals, kept in sight at the foot of the screen while the table is scrolled or
 * paged through (ADR-171): each head's charge, then the Total Amount split the way the table's
 * columns are, then the Grand Amount, the Total Amount less the discount (ADR-202). Screen only;
 * the printout has its own subtotal and total rows.
 */
export function ProfitTotalsBar({ totals, lineCount, labels, hidden, showCostSplit = false, headGroups = [], onSelectHead }: ProfitTotalsBarProps) {
  const figures: { label: string; value: number; className?: string; shown: boolean }[] = [
    { label: labels.cost, value: displayedTotalCost(totals, labels), shown: !hidden.cost },
    { label: "Doctor's share", value: totals.totalDoctorShare, shown: showCostSplit },
    { label: labels.profit, value: displayedTotalProfit(totals, labels), className: 'text-success', shown: true },
    { label: 'Discount', value: totals.totalDiscount, shown: true },
  ];

  return (
    <div className="sticky bottom-0 z-10 flex flex-wrap items-center gap-x-6 gap-y-2 rounded-lg border border-border bg-card/95 px-4 py-2.5 text-sm shadow-[0_-4px_12px_rgba(0,0,0,0.06)] backdrop-blur supports-[backdrop-filter]:bg-card/85 print:hidden">
      {headGroups.length > 1 && (
        <div className="flex flex-wrap items-center gap-1.5">
          {headGroups.map((group) => (
            <button
              key={group.billingType}
              type="button"
              onClick={() => onSelectHead?.(group)}
              title={`Go to ${group.label} (${group.rows.length} line item${group.rows.length === 1 ? '' : 's'})`}
              className="flex items-baseline gap-1.5 rounded-md border border-border px-2.5 py-1 text-xs transition-colors hover:bg-muted"
            >
              <span className="text-muted-foreground">{group.label}</span>
              <span className={cn('font-semibold', CHARGE_TEXT_CLASS)}>{formatCurrency(group.totals.totalCharge)}</span>
            </button>
          ))}
        </div>
      )}
      <div className="ml-auto flex flex-wrap items-baseline gap-x-5 gap-y-1">
        <span className="flex items-baseline gap-2">
          <span className="font-semibold text-foreground">Total Amount</span>
          <span className="text-xs text-muted-foreground">
            {lineCount} line item{lineCount === 1 ? '' : 's'}
          </span>
          <span className={cn('text-base font-bold', CHARGE_TEXT_CLASS)}>{formatCurrency(totals.totalCharge)}</span>
        </span>
        {figures
          .filter((figure) => figure.shown)
          .map((figure) => (
            <span key={figure.label} className="flex items-baseline gap-1.5">
              <span className="text-xs text-muted-foreground">{figure.label}</span>
              <span className={cn('font-semibold text-foreground', figure.className)}>
                {figure.label === 'Discount' && figure.value > 0 ? `−${formatCurrency(figure.value)}` : formatCurrency(figure.value)}
              </span>
            </span>
          ))}
        <span className="flex items-baseline gap-2 border-l border-border pl-5" title="Total Amount − Discount">
          <span className="font-semibold text-foreground">Grand Amount</span>
          <span className={cn('text-base font-bold', CHARGE_TEXT_CLASS)}>{formatCurrency(grandAmount(totals))}</span>
        </span>
      </div>
    </div>
  );
}
