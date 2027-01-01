import { Link } from 'react-router-dom';
import { formatRupees } from '@/features/diagnostics';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import { hospitalPercentLabel, labPercentLabel, type LabCollectionRow, type LabCollectionTotals, type LabColumn } from '../labCollectionReport';

interface LabCollectionTableProps {
  rows: LabCollectionRow[];
  columns: LabColumn[];
  totals: LabCollectionTotals;
  variant: 'screen' | 'print';
  /** Opens the patients and bills behind a lab's total (screen only). */
  onOpenLab?: (column: LabColumn) => void;
  /** Link each test to its page, where its percentage is entered (screen only). */
  linkTests?: boolean;
}

/** A framed table on screen, a plain ruled one in print, as Cancelled Bills has them. */
const STYLES = {
  screen: {
    frame: 'overflow-x-auto rounded-lg border border-border',
    table: 'w-full text-sm',
    headRow: 'bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground',
    th: 'px-3 py-2.5',
    td: 'px-3 py-2.5 align-top',
    body: 'divide-y divide-border',
    totalRow: 'border-t-2 border-border bg-muted/60 font-bold text-foreground',
  },
  print: {
    frame: 'mt-4',
    table: 'w-full border-collapse text-[11px]',
    headRow: 'border-y-2 border-black text-left',
    th: 'py-1 pr-2 align-bottom font-semibold',
    td: 'py-1 pr-2 align-top',
    body: '',
    totalRow: 'border-y-2 border-black font-bold',
  },
} as const;

/** A row's own page: where its percentage and lab are entered. */
function editPath(row: LabCollectionRow): string | undefined {
  if (row.packageId) return `/diagnostics/lab/packages/${row.packageId}`;
  return row.serviceId ? `/diagnostics/lab/services/${row.serviceId}/edit` : undefined;
}

export function LabCollectionTable({ rows, columns, totals, variant, onOpenLab, linkTests = false }: LabCollectionTableProps) {
  const s = STYLES[variant];
  const screen = variant === 'screen';
  const money = 'text-right tabular-nums whitespace-nowrap';

  return (
    <div className={s.frame}>
      <table className={s.table}>
        <thead>
          <tr className={s.headRow}>
            <th className={s.th}>Sl</th>
            <th className={s.th}>Test</th>
            <th className={s.th}>Category</th>
            <th className={cn(s.th, 'text-right')}>No. of tests</th>
            <th className={cn(s.th, 'text-right')}>Charge</th>
            <th className={cn(s.th, 'text-right')}>Total</th>
            <th className={cn(s.th, 'text-right')}>Hosp %</th>
            <th className={cn(s.th, 'text-right')}>Lab %</th>
            <th className={cn(s.th, 'text-right')}>Hospital share</th>
            {columns.map((column) => (
              <th key={column.key} className={cn(s.th, 'text-right')}>
                {column.label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className={s.body}>
          {rows.map((row, index) => {
            const path = linkTests ? editPath(row) : undefined;
            return (
              <tr key={row.key}>
                <td className={cn(s.td, 'tabular-nums')}>{index + 1}</td>
                <td className={s.td}>
                  {path ? (
                    <Link to={path} className="font-medium text-foreground hover:text-primary hover:underline">
                      {row.test}
                    </Link>
                  ) : (
                    row.test
                  )}
                </td>
                <td className={s.td}>{row.category}</td>
                <td className={cn(s.td, money)}>{row.quantity}</td>
                <td className={cn(s.td, money, screen && CHARGE_TEXT_CLASS)}>{formatRupees(row.unitPrice)}</td>
                <td className={cn(s.td, money, screen && CHARGE_TEXT_CLASS)}>{formatRupees(row.total)}</td>
                <td className={cn(s.td, money)}>{hospitalPercentLabel(row)}</td>
                <td className={cn(s.td, money)}>{labPercentLabel(row)}</td>
                <td className={cn(s.td, money)}>{row.hospitalPercent === null ? '—' : formatRupees(row.hospitalShare)}</td>
                {columns.map((column) => (
                  <td key={column.key} className={cn(s.td, money)}>
                    {column.key === row.labKey ? formatRupees(row.labShare) : ''}
                  </td>
                ))}
              </tr>
            );
          })}
          <tr className={s.totalRow}>
            <td className={s.td} colSpan={3}>
              Total
            </td>
            <td className={cn(s.td, money)}>{totals.quantity}</td>
            <td className={s.td} />
            <td className={cn(s.td, money, screen && CHARGE_TEXT_CLASS)}>{formatRupees(totals.total)}</td>
            <td className={s.td} colSpan={2} />
            <td className={cn(s.td, money)}>{formatRupees(totals.hospitalShare)}</td>
            {columns.map((column) => {
              const amount = totals.byLab.get(column.key);
              return (
                <td key={column.key} className={cn(s.td, money)}>
                  {amount !== undefined && onOpenLab ? (
                    <button
                      type="button"
                      className="rounded-sm font-bold text-primary underline underline-offset-2 hover:no-underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                      aria-label={`${column.label} ${formatRupees(amount)}: show its patients and bills`}
                      onClick={() => onOpenLab(column)}
                    >
                      {formatRupees(amount)}
                    </button>
                  ) : (
                    formatRupees(amount ?? 0)
                  )}
                </td>
              );
            })}
          </tr>
        </tbody>
      </table>
    </div>
  );
}
