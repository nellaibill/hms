import { Link } from 'react-router-dom';
import { PatientNameLink } from '@/components/PatientNameLink';
import { formatCurrency, formatShortInvoiceNumber } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatReportDate } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import type { ProfitReportRow } from '../profitReport';
import {
  lineProfitSplit,
  profitPercent,
  type ProfitFigures,
  type ProfitGroup,
} from '../profitView';
import { ProfitPercentBar } from './ProfitPercentBar';

/** Columns the filters already fix, left out as OP Report leaves them out (ADR-126). */
export interface ProfitViewHidden {
  date?: boolean;
  type?: boolean;
  consultant?: boolean;
}

type Variant = 'screen' | 'print';

const STYLES = {
  screen: {
    frame: 'overflow-x-auto rounded-lg border border-border',
    table: 'w-full text-sm',
    headRow:
      'bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground',
    th: 'px-4 py-2.5',
    td: 'px-4 py-2.5',
    body: 'divide-y divide-border',
    row: 'hover:bg-muted/30',
    muted: 'text-muted-foreground',
    totalRow: 'border-t-2 border-border bg-muted/60 font-bold text-foreground',
  },
  print: {
    frame: '',
    table: 'w-full border-collapse text-[11px]',
    headRow: 'border-y-2 border-black text-left',
    th: 'py-1 pr-2 font-semibold',
    td: 'py-1 pr-2',
    body: '',
    row: 'break-inside-avoid border-b border-gray-300 align-top',
    muted: '',
    totalRow: 'border-y-2 border-black font-bold',
  },
} as const;

const RIGHT = 'text-right whitespace-nowrap';

function money(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : formatCurrency(value);
}

function discountText(discount: number): string {
  return discount > 0 ? `−${formatCurrency(discount)}` : '—';
}

/** The money columns every Profit Report table shares, in reading order (ADR-163): what was
 * billed, the discount, the hospital's share, its running cost, the profit and Profit %. */
const MONEY_HEADERS = [
  'Charge',
  'Discount',
  'Hospital share',
  'Running cost',
  'Profit',
  'Profit %',
] as const;

function FigureCells({
  figures,
  variant,
  className,
}: {
  figures: ProfitFigures;
  variant: Variant;
  className?: string;
}) {
  const s = STYLES[variant];
  // Hospital share, running cost and profit cover the costed lines only (see ProfitFigures); a
  // group where none is costed shows "—" rather than a confirmed ₹0.
  const costed = !(figures.notCostedRevenue > 0 && figures.notCostedRevenue >= figures.revenue);
  return (
    <>
      <td className={cn(s.td, RIGHT, className, variant === 'screen' && CHARGE_TEXT_CLASS)}>{formatCurrency(figures.charge)}</td>
      <td className={cn(s.td, RIGHT, className)}>{discountText(figures.discount)}</td>
      <td className={cn(s.td, RIGHT, className)}>
        {costed ? formatCurrency(figures.hospitalShare) : '—'}
      </td>
      <td className={cn(s.td, RIGHT, className)}>
        {costed ? formatCurrency(figures.runningCost) : '—'}
      </td>
      <td
        className={cn(
          s.td,
          RIGHT,
          'font-medium',
          variant === 'screen' &&
            costed &&
            (figures.profit < 0 ? 'text-destructive' : 'text-success'),
          className,
        )}
      >
        {costed ? formatCurrency(figures.profit) : '—'}
      </td>
      <td className={cn(s.td, RIGHT, className)}>
        <ProfitPercentBar percent={profitPercent(figures)} print={variant === 'print'} />
      </td>
    </>
  );
}

/** By charge head (All Services) or by service (a sub-report), with the total — the report's
 * statistical summary, each group's Profit % drawn as a bar (ADR-163). */
export function ProfitGroupsTable({
  groups,
  total,
  groupLabel,
  variant,
}: {
  groups: ProfitGroup[];
  total: ProfitFigures;
  groupLabel: string;
  variant: Variant;
}) {
  const s = STYLES[variant];
  return (
    <div className={s.frame}>
      <table className={cn(s.table, variant === 'screen' && 'min-w-[860px]')}>
        <thead className={s.headRow}>
          <tr>
            <th scope="col" className={s.th}>
              {groupLabel}
            </th>
            <th scope="col" className={cn(s.th, 'text-right')}>
              Lines
            </th>
            {MONEY_HEADERS.map((header) => (
              <th key={header} scope="col" className={cn(s.th, 'text-right')}>
                {header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className={s.body}>
          {groups.map((group) => (
            <tr key={group.key} className={s.row}>
              <th scope="row" className={cn(s.td, 'text-left font-medium')}>
                {group.label}
              </th>
              <td className={cn(s.td, RIGHT, s.muted)}>{group.figures.lines}</td>
              <FigureCells figures={group.figures} variant={variant} />
            </tr>
          ))}
          <tr className={s.totalRow}>
            <th scope="row" className={cn(s.td, 'text-left')}>
              Total
            </th>
            <td className={cn(s.td, RIGHT)}>{total.lines}</td>
            <FigureCells figures={total} variant={variant} />
          </tr>
        </tbody>
      </table>
    </div>
  );
}

interface ProfitLinesTableProps {
  rows: ProfitReportRow[];
  hidden: ProfitViewHidden;
  variant: Variant;
  /** The printout ends with a totals row; the screen's paged table doesn't (its totals are above). */
  total?: ProfitFigures;
}

/** Every billed line, latest first (ADR-165), as OP Report lists them — with the profit columns
 * instead of the consultant's and hospital's shares (ADR-163). */
export function ProfitLinesTable({ rows, hidden, variant, total }: ProfitLinesTableProps) {
  const s = STYLES[variant];
  const screen = variant === 'screen';
  // Columns before the money ones that a totals row spans: Date, Invoice, Patient, Type, Service,
  // Consultant, Qty — less whichever are hidden.
  const leadingColumns =
    7 - (['date', 'type', 'consultant'] as const).filter((column) => hidden[column]).length;
  return (
    <div className={s.frame}>
      <table
        className={s.table}
        style={
          screen
            ? { minWidth: 1300 - 100 * Object.values(hidden).filter(Boolean).length }
            : undefined
        }
      >
        <thead className={s.headRow}>
          <tr>
            {!hidden.date && <th className={s.th}>Date</th>}
            <th className={s.th}>Invoice</th>
            <th className={s.th}>Patient</th>
            {!hidden.type && <th className={s.th}>Type</th>}
            <th className={s.th}>Service</th>
            {!hidden.consultant && <th className={s.th}>Consultant</th>}
            <th className={cn(s.th, 'text-right')}>Qty</th>
            {MONEY_HEADERS.map((header) => (
              <th key={header} className={cn(s.th, 'text-right')}>
                {header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className={s.body}>
          {rows.map((row) => {
            const split = lineProfitSplit(row);
            const percent =
              split && row.revenue > 0 ? Math.round((split.profit / row.revenue) * 100) : null;
            return (
              <tr key={row.id} className={s.row}>
                {!hidden.date && (
                  <td
                    className={cn(
                      s.td,
                      'whitespace-nowrap',
                      screen && 'font-mono text-xs text-muted-foreground',
                    )}
                  >
                    {formatReportDate(row.date)}
                  </td>
                )}
                <td className={cn(s.td, 'whitespace-nowrap')}>
                  {screen ? (
                    <Link
                      to={`/finance/accounts/${row.invoiceId}`}
                      title={row.invoiceNumber}
                      className="font-mono text-xs text-primary hover:underline"
                    >
                      {row.invoiceNumber
                        ? formatShortInvoiceNumber(row.invoiceNumber)
                        : row.invoiceId}
                    </Link>
                  ) : row.invoiceNumber ? (
                    formatShortInvoiceNumber(row.invoiceNumber)
                  ) : (
                    row.invoiceId
                  )}
                </td>
                <td className={s.td}>
                  {screen ? (
                    <PatientNameLink patientId={row.patientId} className="font-normal">
                      {row.patientName}
                    </PatientNameLink>
                  ) : (
                    row.patientName
                  )}
                </td>
                {!hidden.type && <td className={cn(s.td, s.muted)}>{row.billingType}</td>}
                <td className={cn(s.td, s.muted)}>{row.serviceLabel}</td>
                {!hidden.consultant && (
                  <td className={cn(s.td, s.muted)}>
                    {resolveRecordLabel('consultant', row.billedConsultantId)}
                  </td>
                )}
                <td className={cn(s.td, RIGHT, s.muted)}>{row.quantity}</td>
                <td className={cn(s.td, RIGHT, screen && CHARGE_TEXT_CLASS)}>{formatCurrency(row.charge)}</td>
                <td
                  className={cn(
                    s.td,
                    RIGHT,
                    screen && (row.discount > 0 ? 'text-foreground' : 'text-muted-foreground'),
                  )}
                >
                  {discountText(row.discount)}
                </td>
                <td className={cn(s.td, RIGHT)}>{money(split?.hospitalShare)}</td>
                <td className={cn(s.td, RIGHT, s.muted)}>{money(split?.runningCost)}</td>
                <td
                  className={cn(
                    s.td,
                    RIGHT,
                    'font-medium',
                    screen && split && (split.profit < 0 ? 'text-destructive' : 'text-success'),
                  )}
                >
                  {money(split?.profit)}
                </td>
                <td className={cn(s.td, RIGHT)}>
                  <ProfitPercentBar percent={percent} print={!screen} />
                </td>
              </tr>
            );
          })}
        </tbody>
        {total && (
          <tfoot>
            <tr className={s.totalRow}>
              <td className={s.td} colSpan={leadingColumns}>
                Total · {rows.length} line item{rows.length === 1 ? '' : 's'}
              </td>
              <FigureCells figures={total} variant={variant} />
            </tr>
          </tfoot>
        )}
      </table>
    </div>
  );
}
