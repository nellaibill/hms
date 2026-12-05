import type { CancelledBillResponse } from '@hms/shared';
import { Ban, Loader2, Printer } from 'lucide-react';
import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { branding } from '@/config/branding';
import { formatCurrency, useCancelledBillsQuery } from '@/features/billing';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { REPORT_PRINT_STYLE } from '@/features/branding/reportPrintStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { resolveRecordLabel, useMasterOptionsQuery } from '@/features/masters';
import {
  AccountsNavTabs,
  buildCancelledBillsExportSection,
  cancelledByLabel,
  CHARGE_TEXT_CLASS,
  exportReportToCsv,
  exportReportToExcel,
  exportReportToPdf,
  ExportMenu,
  filterCancelledBills,
  ReportFilterBar,
  sumCancelledBills,
  useAccountsCategory,
  useReportFilters,
  type CancelledBillsTotals,
  type ExportFormatOption,
} from '@/features/reports';
import { HOSPITAL_TIME_ZONE, serverNow } from '@/lib/hospitalTime';
import { formatDateRangeLabel, formatReportDateFromIso } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';

/** A timestamp as the report shows it: "05 Dec 2026, 10:42 am", in India time (ADR-147). */
function formatDateTime(iso: string): string {
  const parsed = new Date(iso);
  if (Number.isNaN(parsed.getTime())) return '';
  return parsed.toLocaleString('en-IN', {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: 'numeric',
    minute: '2-digit',
    timeZone: HOSPITAL_TIME_ZONE,
  });
}

function formatDate(iso: string | null | undefined): string {
  return formatReportDateFromIso(iso ?? undefined) || '—';
}

/** The bill's doctors, each by name — "—" for a bill with no consultant (a file-only bill, say). */
function doctorLabel(bill: CancelledBillResponse): string {
  return bill.consultantIds.length === 0 ? '—' : bill.consultantIds.map((id) => resolveRecordLabel('consultant', id)).join(', ');
}

/** Same look as Collection Summary's tables (CollectionSummarySections): a framed table on
 * screen, a plain ruled one in print. */
const STYLES = {
  screen: {
    frame: 'overflow-x-auto rounded-lg border border-border',
    table: 'w-full min-w-[1100px] text-sm',
    headRow: 'bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground',
    th: 'px-3 py-2.5',
    td: 'px-3 py-2.5 align-top',
    body: 'divide-y divide-border',
    totalRow: 'border-t-2 border-border bg-muted/60 font-bold text-foreground',
    muted: 'text-xs text-muted-foreground',
  },
  print: {
    frame: 'mt-4',
    table: 'w-full border-collapse text-[11px]',
    headRow: 'border-y-2 border-black text-left',
    th: 'py-1 pr-2 font-semibold',
    td: 'py-1 pr-2 align-top',
    body: '',
    totalRow: 'border-y-2 border-black font-bold',
    muted: 'text-[10px] text-gray-600',
  },
} as const;

function CancelledBillsTable({ bills, totals, variant }: { bills: CancelledBillResponse[]; totals: CancelledBillsTotals; variant: 'screen' | 'print' }) {
  const s = STYLES[variant];
  const screen = variant === 'screen';
  const right = 'text-right tabular-nums whitespace-nowrap';
  return (
    <div className={s.frame}>
      <table className={s.table}>
        <thead>
          <tr className={s.headRow}>
            <th className={s.th}>Cancelled On</th>
            <th className={s.th}>Bill No</th>
            <th className={s.th}>Bill Date</th>
            <th className={s.th}>Patient</th>
            <th className={s.th}>Doctor</th>
            <th className={cn(s.th, 'text-right')}>Bill Amount</th>
            <th className={cn(s.th, 'text-right')}>Refunded</th>
            <th className={s.th}>Reason</th>
            <th className={s.th}>Requested By</th>
            <th className={s.th}>Approved By</th>
          </tr>
        </thead>
        <tbody className={s.body}>
          {bills.map((bill) => (
            <tr key={bill.revertRequestId}>
              <td className={cn(s.td, 'whitespace-nowrap')}>{formatDateTime(bill.cancelledAt)}</td>
              <td className={cn(s.td, 'whitespace-nowrap')}>
                {screen ? (
                  <Link to={`/finance/accounts/${bill.invoiceId}`} className="font-mono text-xs text-primary hover:underline">
                    {bill.invoiceNumber}
                  </Link>
                ) : (
                  bill.invoiceNumber
                )}
              </td>
              <td className={cn(s.td, 'whitespace-nowrap')}>{formatDate(bill.billedAt)}</td>
              <td className={s.td}>
                <div className="flex flex-col">
                  {screen ? <PatientNameLink patientId={bill.patientId}>{bill.patientName}</PatientNameLink> : <span>{bill.patientName}</span>}
                  <span className={s.muted}>{bill.patientUhid}</span>
                </div>
              </td>
              <td className={s.td}>{doctorLabel(bill)}</td>
              <td className={cn(s.td, right)}>{formatCurrency(bill.netAmount)}</td>
              <td className={cn(s.td, right, 'font-semibold', screen && CHARGE_TEXT_CLASS)}>{formatCurrency(bill.refundedAmount)}</td>
              <td className={cn(s.td, screen && 'max-w-[240px]')}>{bill.reason}</td>
              <td className={s.td}>
                <div className="flex flex-col">
                  <span>{bill.requestedByName ?? '—'}</span>
                  <span className={s.muted}>{formatDateTime(bill.requestedAt)}</span>
                </div>
              </td>
              <td className={s.td}>
                <div className="flex flex-col">
                  <span>{cancelledByLabel(bill)}</span>
                  {bill.decisionNotes && !bill.autoApproved && <span className={s.muted}>{bill.decisionNotes}</span>}
                </div>
              </td>
            </tr>
          ))}
          <tr className={s.totalRow}>
            <td className={s.td} colSpan={5}>
              Total ({totals.bills} bill{totals.bills === 1 ? '' : 's'})
            </td>
            <td className={cn(s.td, right)}>{formatCurrency(totals.netAmount)}</td>
            <td className={cn(s.td, right, screen && CHARGE_TEXT_CLASS)}>{formatCurrency(totals.refundedAmount)}</td>
            <td className={s.td} colSpan={3} />
          </tr>
        </tbody>
      </table>
    </div>
  );
}

/**
 * Accounts & Finance → OP Accounts → Cancelled Bills (ADR-188): every OP bill whose cancellation
 * was approved in the chosen period (ADR-106; approved at once when approval is switched off,
 * ADR-136), by the day it was cancelled — with the bill amount, the refund, the reason, and who
 * asked for and approved it. Unlike the Cancellation Requests tab, which is the Super Admin's
 * approval queue, this is a report: a date range, a doctor filter and a search, totals, print and
 * export. Shown once Settings → Reports Visibility turns it on (ADR-120/151).
 */
export default function CancelledBillsReportPage() {
  const category = useAccountsCategory();
  const { range, filters, appliedRange, appliedFilters, setRange, setFilters, reset } = useReportFilters('cancelled-bills');
  const { data: bills, isPending, isError } = useCancelledBillsQuery(appliedRange);
  const { data: brandingConfig } = useBrandingQuery();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;
  // Primes the consultant names doctorLabel reads; listed below so the rows re-render once they load.
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');

  const rows = useMemo(
    () => filterCancelledBills(bills ?? [], { consultantId: appliedFilters.consultantId, search: appliedFilters.search }),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- consultantOptions is a recompute trigger, see above
    [bills, appliedFilters.consultantId, appliedFilters.search, consultantOptions],
  );
  const totals = useMemo(() => sumCancelledBills(rows), [rows]);

  const filterSummary = [
    appliedFilters.consultantId && `Consultant: ${resolveRecordLabel('consultant', appliedFilters.consultantId)}`,
    appliedFilters.search?.trim() && `Search: "${appliedFilters.search.trim()}"`,
  ].filter((part): part is string => Boolean(part));
  const periodLine = [formatDateRangeLabel(appliedRange.from, appliedRange.to), ...filterSummary].join(' · ');

  async function handleExport(format: ExportFormatOption) {
    const filenameBase = `cancelled-bills_${appliedRange.from}_to_${appliedRange.to}`;
    const sections = [buildCancelledBillsExportSection(rows, { formatDateTime, formatDate, doctorLabel })];
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else exportReportToPdf(`${filenameBase}.pdf`, `Cancelled Bills (${periodLine})`, sections);
  }

  const summaryCards: [string, string][] = [
    ['Cancelled Bills', String(totals.bills)],
    ['Bill Amount', formatCurrency(totals.netAmount)],
    ['Refunded', formatCurrency(totals.refundedAmount)],
  ];

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Ban}
        title={category.label}
        subtitle="Cancelled Bills: every OP bill cancelled in the period, with the refund, the reason and who approved it."
        backTo="/finance/accounts"
        backLabel="Back to Accounts and Finance"
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        <AccountsNavTabs />

        <div className="flex w-full flex-col gap-4">
          <ReportFilterBar
            range={range}
            filters={filters}
            onRangeChange={setRange}
            onFiltersChange={setFilters}
            onReset={reset}
            showBillingType={false}
            showDepartment={false}
            searchPlaceholder="Search by bill no, patient, UHID, reason or staff…"
            exportSlot={
              <>
                <Button type="button" variant="outline" size="sm" className="gap-1.5" onClick={() => window.print()} disabled={rows.length === 0}>
                  <Printer className="h-4 w-4" />
                  Print
                </Button>
                <ExportMenu onExport={handleExport} />
              </>
            }
          />

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            {summaryCards.map(([label, value]) => (
              <Card key={label}>
                <CardContent className="flex flex-col gap-0.5 py-4">
                  <span className="text-xs text-muted-foreground">{label}</span>
                  <span className={cn('text-lg font-semibold', label === 'Refunded' ? CHARGE_TEXT_CLASS : 'text-foreground')}>{value}</span>
                </CardContent>
              </Card>
            ))}
          </div>

          <p className="text-xs text-muted-foreground">{periodLine}</p>

          {isPending ? (
            <div className="flex items-center gap-2 py-6 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" />
              Loading cancelled bills…
            </div>
          ) : isError ? (
            <p className="text-sm text-destructive">Couldn't load cancelled bills for this period. Try again, or pick a shorter period (up to a year).</p>
          ) : rows.length === 0 ? (
            <p className="text-sm text-muted-foreground">No OP bills were cancelled for the current filters.</p>
          ) : (
            <CancelledBillsTable bills={rows} totals={totals} variant="screen" />
          )}
        </div>
      </div>

      {/* Printed view — hidden on screen, shown alone once printing starts (index.css's
       * `.print-target` rule), the same convention as Collection Summary's. */}
      <div className="print-target hidden bg-white p-6 text-black print:block" style={REPORT_PRINT_STYLE}>
        <PrintPageStyle document="report" />
        <div className="flex flex-col items-center gap-1 border-b-2 border-black pb-3 text-center">
          <span className="text-2xl font-bold tracking-tight">{hospitalName}</span>
          <span className="text-sm font-semibold">Cancelled Bills</span>
        </div>
        <div className="mt-3 flex items-start justify-between gap-6 text-sm">
          <span>{periodLine}</span>
          <span className="whitespace-nowrap text-gray-600">Printed {serverNow().toLocaleString('en-IN')}</span>
        </div>
        <div className="mt-3 grid grid-cols-3 border border-black text-sm">
          {summaryCards.map(([label, value]) => (
            <div key={label} className="flex flex-col gap-0.5 border-r border-black px-2 py-1.5 last:border-r-0">
              <span className="text-xs text-gray-600">{label}</span>
              <span className="font-semibold">{value}</span>
            </div>
          ))}
        </div>
        <CancelledBillsTable bills={rows} totals={totals} variant="print" />
      </div>
    </div>
  );
}
