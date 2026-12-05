import { Fragment, type ReactNode } from 'react';
import { formatCurrency } from '@/features/billing';
import { resolveRecordLabel } from '@/features/masters';
import { formatReportDate } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';
import { CHARGE_TEXT_CLASS } from '../chargeStyle';
import {
  COLLECTION_HEADS,
  PERFORMING_DOCTOR_LABELS,
  type CollectionHead,
  type CollectionTotals,
  type ConsultantCollectionRow,
  type DailyCollectionRow,
  type HeadCollectionSection,
} from '../collectionReport';

export interface CollectionSummaryData {
  days: DailyCollectionRow[];
  dayTotals: Omit<DailyCollectionRow, 'date'>;
  consultants: ConsultantCollectionRow[];
  heads: HeadCollectionSection[];
  grandTotal: CollectionTotals;
}

interface CollectionSummarySectionsProps {
  data: CollectionSummaryData;
  variant: 'screen' | 'print';
  /** One day picked: the day-wise table drops its Date column (ADR-126). */
  singleDay?: boolean;
  /** One consultant picked: the consultant summary is left out and each head shows one line,
   * since every row would name the same consultant (ADR-126). */
  singleConsultant?: boolean;
  /** A sub-report of one kind of service (ADR-164): the day-wise table drops its head columns and
   * the head-wise summary is left out, since every row would be the same head. */
  singleHead?: boolean;
  /** False leaves the consultant summary out. Every sub-report shows it now that an injection is
   * billed under a consultant (ADR-191). */
  showConsultants?: boolean;
  /** False leaves the Consultant Amount column out: Lab, which pays no consultant (ADR-168). */
  showConsultantAmount?: boolean;
}

const DAY_HEADS: CollectionHead[] = [...COLLECTION_HEADS, 'Other'];

const STYLES = {
  screen: {
    title: 'text-sm font-semibold text-foreground',
    frame: 'overflow-x-auto rounded-lg border border-border',
    table: 'w-full min-w-[640px] text-sm',
    headRow: 'bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground',
    th: 'px-4 py-2.5',
    td: 'px-4 py-2.5',
    body: 'divide-y divide-border',
    groupRow: 'bg-muted/40 font-semibold text-foreground',
    subtotalRow: 'font-semibold text-foreground',
    totalRow: 'border-t-2 border-border bg-muted/60 font-bold text-foreground',
    muted: 'text-muted-foreground',
  },
  print: {
    title: 'text-sm font-bold',
    frame: '',
    table: 'w-full border-collapse text-[11px]',
    headRow: 'border-y-2 border-black text-left',
    th: 'py-1 pr-2 font-semibold',
    td: 'py-1 pr-2',
    body: '',
    groupRow: 'border-b border-gray-400 font-semibold',
    subtotalRow: 'border-b border-gray-400 font-semibold',
    totalRow: 'border-y-2 border-black font-bold',
    muted: '',
  },
} as const;

function consultantName(row: Pick<ConsultantCollectionRow, 'consultantId' | 'performingDoctor'>): string {
  if (row.performingDoctor) return PERFORMING_DOCTOR_LABELS[row.performingDoctor];
  return row.consultantId ? resolveRecordLabel('consultant', row.consultantId) : 'No consultant';
}

function consultantKey(row: Pick<ConsultantCollectionRow, 'consultantId' | 'performingDoctor'>): string {
  return row.performingDoctor ? `${row.performingDoctor}-doctor` : (row.consultantId ?? 'none');
}

/**
 * The Collection Summary's three sections (ADR-125), drawn once for the screen and once for the
 * printout: money taken per day by head, per consultant across every head, and per head with
 * its consultants, ending in the grand total of every head together.
 */
export function CollectionSummarySections({
  data,
  variant,
  singleDay = false,
  singleConsultant = false,
  singleHead = false,
  showConsultants = true,
  showConsultantAmount = true,
}: CollectionSummarySectionsProps) {
  const s = STYLES[variant];
  const dayHeads = singleHead ? [] : DAY_HEADS;
  const right = 'text-right whitespace-nowrap';
  const amountCells = (totals: Pick<CollectionTotals, 'consultantAmount' | 'hospitalAmount' | 'collected'>, className?: string) => (
    <>
      {showConsultantAmount && <td className={cn(s.td, right, className)}>{formatCurrency(totals.consultantAmount)}</td>}
      <td className={cn(s.td, right, className)}>{formatCurrency(totals.hospitalAmount)}</td>
      {/* What was charged and taken, in blue on screen (ADR-168). */}
      <td className={cn(s.td, right, 'font-semibold', className, variant === 'screen' && CHARGE_TEXT_CLASS)}>{formatCurrency(totals.collected)}</td>
    </>
  );
  const amountHeaders = (
    <>
      {showConsultantAmount && <th className={cn(s.th, 'text-right')}>Consultant Amount</th>}
      <th className={cn(s.th, 'text-right')}>Hospital Amount</th>
      <th className={cn(s.th, 'text-right')}>Total</th>
    </>
  );
  const section = (title: string, table: ReactNode) => (
    <section className="flex flex-col gap-2 break-inside-avoid-page">
      <h3 className={s.title}>{title}</h3>
      <div className={s.frame}>{table}</div>
    </section>
  );

  return (
    <div className={cn('flex flex-col', variant === 'screen' ? 'gap-5' : 'mt-4 gap-4')}>
      {section(
        'Day-wise collection',
        // Ten columns on screen, so it needs more room before the frame scrolls sideways.
        <table className={cn(s.table, variant === 'screen' && !singleHead && 'min-w-[960px]')}>
          <thead>
            <tr className={s.headRow}>
              {!singleDay && <th className={s.th}>Date</th>}
              {dayHeads.map((head) => (
                <th key={head} className={cn(s.th, 'text-right')}>
                  {head === 'Laboratory' ? 'Lab' : head}
                </th>
              ))}
              {amountHeaders}
            </tr>
          </thead>
          <tbody className={s.body}>
            {data.days.map((day) => (
              <tr key={day.date}>
                {!singleDay && <td className={cn(s.td, 'whitespace-nowrap')}>{formatReportDate(day.date)}</td>}
                {dayHeads.map((head) => (
                  <td key={head} className={cn(s.td, right, day.byHead[head] === 0 && s.muted)}>
                    {day.byHead[head] === 0 ? '—' : formatCurrency(day.byHead[head])}
                  </td>
                ))}
                {amountCells({ consultantAmount: day.consultantAmount, hospitalAmount: day.hospitalAmount, collected: day.total })}
              </tr>
            ))}
          </tbody>
          {!singleDay && (
            <tfoot>
              <tr className={s.totalRow}>
                <td className={s.td}>Total</td>
                {dayHeads.map((head) => (
                  <td key={head} className={cn(s.td, right)}>
                    {formatCurrency(data.dayTotals.byHead[head])}
                  </td>
                ))}
                {amountCells({ consultantAmount: data.dayTotals.consultantAmount, hospitalAmount: data.dayTotals.hospitalAmount, collected: data.dayTotals.total })}
              </tr>
            </tfoot>
          )}
        </table>,
      )}

      {!singleConsultant &&
        showConsultants &&
        section(
          singleHead ? 'Consultant summary' : 'Consultant summary (all heads)',
          <table className={s.table}>
            <thead>
              <tr className={s.headRow}>
                <th className={s.th}>Consultant</th>
                {amountHeaders}
              </tr>
            </thead>
            <tbody className={s.body}>
              {data.consultants.map((row) => (
                <tr key={consultantKey(row)}>
                  <td className={s.td}>{consultantName(row)}</td>
                  {amountCells(row)}
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className={s.totalRow}>
                <td className={s.td}>All consultants</td>
                {amountCells(data.grandTotal)}
              </tr>
            </tfoot>
          </table>,
        )}

      {!singleHead &&
        section(
        'Head-wise summary',
        <table className={s.table}>
          <thead>
            <tr className={s.headRow}>
              <th className={s.th}>{singleConsultant ? 'Head' : 'Head / Consultant'}</th>
              {amountHeaders}
            </tr>
          </thead>
          <tbody className={s.body}>
            {data.heads.map((head) =>
              singleConsultant ? (
                <tr key={head.billingType}>
                  <td className={s.td}>{head.billingType}</td>
                  {amountCells(head.subtotal)}
                </tr>
              ) : (
                <Fragment key={head.billingType}>
                  <tr className={s.groupRow}>
                    <td className={s.td} colSpan={showConsultantAmount ? 4 : 3}>
                      {head.billingType}
                    </td>
                  </tr>
                  {head.consultants.map((row) => (
                    <tr key={consultantKey(row)}>
                      <td className={cn(s.td, 'pl-8')}>{consultantName(row)}</td>
                      {amountCells(row)}
                    </tr>
                  ))}
                  <tr className={s.subtotalRow}>
                    <td className={cn(s.td, 'pl-8')}>{head.billingType} subtotal</td>
                    {amountCells(head.subtotal)}
                  </tr>
                </Fragment>
              ),
            )}
          </tbody>
          <tfoot>
            <tr className={s.totalRow}>
              <td className={s.td}>Grand total (all heads)</td>
              {amountCells(data.grandTotal)}
            </tr>
          </tfoot>
        </table>,
      )}

      {data.grandTotal.collectedWithUnknownCost > 0 && (
        <p className={cn('text-xs', variant === 'screen' ? 'text-muted-foreground' : 'text-gray-600')}>
          {formatCurrency(data.grandTotal.collectedWithUnknownCost)} collected has no cost data yet (a service or package with no running cost, or
          a consultant with no charge set), so it is in Total but not split into consultant and hospital amounts.
        </p>
      )}
    </div>
  );
}
