import { ArrowUpCircle, CircleDollarSign, Percent, Stethoscope, Tag, TrendingUp, type LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { formatCurrency } from '@/features/billing';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import { displayedTotalCost, displayedTotalProfit, displayedUnknownRevenue, DEFAULT_PROFIT_LABELS, type HiddenProfitColumns, type ProfitLabels, type ProfitTotals } from '../profitReport';

interface ProfitSummaryCardsProps {
  totals: ProfitTotals;
  /** OP Report passes OP_REPORT_PROFIT_LABELS (ADR-124); other reports keep Cost/Profit. */
  labels?: ProfitLabels;
  /** Leaves the Margin card out — OP Report doesn't show margin (ADR-126). */
  hideMargin?: boolean;
  /** The table's hidden columns: their cards go too — OP Report's Revenue, and Cost where it is
   * only the running cost (ADR-158). */
  hidden?: HiddenProfitColumns;
  /** With the cost card hidden, shows the doctor's share total instead (Radiology OP Report). */
  showCostSplit?: boolean;
  /** OP Report (ADR-165): a Total Charge card first and the discount last, so the cards read
   * Charge = the shares + the discount, like the table. */
  chargeFirstDiscountLast?: boolean;
}

/** Grid widths by card count — Tailwind needs the class names written out. */
const GRID_COLUMNS: Record<number, string> = {
  2: 'xl:grid-cols-2',
  3: 'xl:grid-cols-3',
  4: 'xl:grid-cols-4',
  5: 'lg:grid-cols-3 xl:grid-cols-5',
};

export function ProfitSummaryCards({
  totals,
  labels = DEFAULT_PROFIT_LABELS,
  hideMargin = false,
  hidden = {},
  showCostSplit = false,
  chargeFirstDiscountLast = false,
}: ProfitSummaryCardsProps) {
  const totalProfit = displayedTotalProfit(totals, labels);
  const unknownRevenue = displayedUnknownRevenue(totals, labels);
  const cards: { key: string; shown: boolean; icon: LucideIcon; iconClass: string; label: string; value: ReactNode; note?: ReactNode }[] = [
    {
      key: 'charge',
      shown: chargeFirstDiscountLast,
      icon: ArrowUpCircle,
      iconClass: 'bg-success/15 text-success',
      label: 'Total Charge',
      value: <span className={cn('text-lg font-semibold', CHARGE_TEXT_CLASS)}>{formatCurrency(totals.totalCharge)}</span>,
    },
    {
      key: 'revenue',
      shown: !hidden.revenue,
      icon: ArrowUpCircle,
      iconClass: 'bg-success/15 text-success',
      label: 'Total Revenue',
      value: <span className="text-lg font-semibold text-foreground">{formatCurrency(totals.totalRevenue)}</span>,
    },
    {
      key: 'discount',
      shown: true,
      icon: Tag,
      iconClass: 'bg-destructive/15 text-destructive',
      label: 'Total Discount',
      value: <span className="text-lg font-semibold text-foreground">{formatCurrency(totals.totalDiscount)}</span>,
      note: !chargeFirstDiscountLast && totals.totalDiscount > 0 && <span className="text-xs text-muted-foreground">on {formatCurrency(totals.totalCharge)} charged</span>,
    },
    {
      key: 'cost',
      shown: !hidden.cost,
      icon: CircleDollarSign,
      iconClass: 'bg-warning/15 text-warning',
      label: `Total ${labels.cost}`,
      value: <span className="text-lg font-semibold text-foreground">{formatCurrency(displayedTotalCost(totals, labels))}</span>,
    },
    {
      key: 'doctorShare',
      shown: Boolean(hidden.cost && showCostSplit),
      icon: Stethoscope,
      iconClass: 'bg-warning/15 text-warning',
      label: "Total Doctor's share",
      value: <span className="text-lg font-semibold text-foreground">{formatCurrency(totals.totalDoctorShare)}</span>,
    },
    {
      key: 'profit',
      shown: true,
      icon: TrendingUp,
      iconClass: 'bg-accent text-accent-foreground',
      label: `Total ${labels.profit}`,
      value: (
        <span className={cn('text-lg font-semibold', totalProfit >= 0 ? 'text-success' : 'text-destructive')}>{formatCurrency(totalProfit)}</span>
      ),
    },
    {
      key: 'margin',
      shown: !hideMargin,
      icon: Percent,
      iconClass: 'bg-primary/15 text-primary',
      label: 'Margin',
      value: <span className="text-lg font-semibold text-foreground">{totals.overallMarginPercent === null ? '—' : `${totals.overallMarginPercent}%`}</span>,
    },
  ];
  const shownCards = cards.filter((card) => card.shown);
  if (chargeFirstDiscountLast) shownCards.push(...shownCards.splice(shownCards.findIndex((card) => card.key === 'discount'), 1));

  return (
    <div className="flex flex-col gap-2">
      <div className={cn('grid grid-cols-1 gap-4 sm:grid-cols-2', GRID_COLUMNS[shownCards.length])}>
        {shownCards.map(({ key, icon: Icon, iconClass, label, value, note }) => (
          <Card key={key}>
            <CardContent className="flex items-center gap-3 py-4">
              <span className={cn('flex h-9 w-9 shrink-0 items-center justify-center rounded-md', iconClass)}>
                <Icon className="h-5 w-5" />
              </span>
              <div className="flex flex-col">
                <span className="text-xs text-muted-foreground">{label}</span>
                {value}
                {note}
              </div>
            </CardContent>
          </Card>
        ))}
      </div>
      {unknownRevenue > 0 && (
        <p className="text-xs text-muted-foreground">
          {formatCurrency(unknownRevenue)} billed has no cost data yet (Pharmacy, a service or package with no running cost, or a consultant with
          no charge set for that consultation type) and isn't reflected in the figures above.
        </p>
      )}
    </div>
  );
}
