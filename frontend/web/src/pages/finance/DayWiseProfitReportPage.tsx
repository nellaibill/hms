import { CalendarRange, Loader2, Printer } from 'lucide-react';
import { useMemo, useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { branding } from '@/config/branding';
import { formatCurrency, useInvoicesForReportQuery } from '@/features/billing';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { REPORT_PRINT_STYLE } from '@/features/branding/reportPrintStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { resolveRecordLabel, useMasterOptionsQuery } from '@/features/masters';
import {
  AccountsNavTabs,
  CHARGE_TEXT_CLASS,
  billingTypesSummary,
  consultantLabel,
  filterProfitRows,
  getAccountsCategory,
  getProfitRows,
  onlyOpAccountBillings,
  opSubReportFilters,
  OP_SUB_REPORTS,
  Pagination,
  paginate,
  ReportFilterBar,
  useReportFilters,
  type OpReportKey,
} from '@/features/reports';
import { ProfitViewExportButtons } from '@/features/reports/components/ProfitViewExportButtons';
import {
  ProfitGroupsTable,
  ProfitLinesTable,
  type ProfitViewHidden,
} from '@/features/reports/components/ProfitViewTables';
import {
  groupProfit,
  profitPercent,
  PROFIT_SUB_REPORTS,
  sumProfit,
} from '@/features/reports/profitView';
import { serverNow } from '@/lib/hospitalTime';
import { formatDateRangeLabel } from '@/lib/reportDateRange';

const ROWS_PER_PAGE = 10;

/**
 * Profit Report (ADR-163; was Day-wise Profit, ADR-142/160) — the Super Admin's (ADR-157). Laid
 * out like OP Report: the same filters, sub-reports (opSubReportFilters), print and export, and
 * the same billed lines latest first (ADR-165) — but read for profit. Each line shows what was
 * billed, the discount, the hospital's share, its running cost, the profit and Profit % with a
 * green bar; no doctor's share (see profitView.ts). Above the lines, a summary by charge head (or,
 * on a sub-report, by service). There is no day-by-day grouping: the date range already picks
 * the days. Uses the shared, session-remembered report filters.
 */
export default function DayWiseProfitReportPage({
  subReport: subReportKey = 'all',
}: {
  subReport?: OpReportKey;
}) {
  const opSubReport = OP_SUB_REPORTS[subReportKey];
  const subReport = PROFIT_SUB_REPORTS[subReportKey];
  const { title } = subReport;
  const groupLabel = subReport.grouping === 'head' ? 'Charge head' : 'Service';
  const [page, setPage] = useState(1);
  const {
    range,
    filters,
    appliedRange,
    appliedFilters: storedFilters,
    setRange,
    setFilters,
    reset,
  } = useReportFilters('day-wise-profit', () => setPage(1));
  const appliedFilters = useMemo(
    () => opSubReportFilters(opSubReport, storedFilters),
    [opSubReport, storedFilters],
  );
  const { data: brandingConfig } = useBrandingQuery();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;

  const { data: billings, isPending: isLoadingBillings } = useInvoicesForReportQuery(appliedRange);

  // Each hook primes a reference cache that the cost and label resolvers read synchronously;
  // listing their data in the memo below recomputes the rows once they load (see OP Report).
  const { data: diagnosticTestOptions } = useMasterOptionsQuery('diagnosticTest');
  const { data: departmentOptions } = useMasterOptionsQuery('department');
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');
  const { data: consultationTypeOptions } = useMasterOptionsQuery('consultationType');
  const { services: radiologyServices } = useDiagnosticServices('Radiology');
  const { services: laboratoryServices } = useDiagnosticServices('Laboratory');
  const diagnosticPackages = usePrimeDiagnosticPackageCache();

  const rows = useMemo(
    () => getProfitRows(onlyOpAccountBillings(billings ?? []), appliedRange),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the priming hooks' data is what makes the resolvers' answers change
    [
      billings,
      appliedRange,
      diagnosticTestOptions,
      departmentOptions,
      consultantOptions,
      consultationTypeOptions,
      radiologyServices,
      laboratoryServices,
      diagnosticPackages,
    ],
  );
  const filteredRows = useMemo(
    () => filterProfitRows(rows, appliedFilters),
    [rows, appliedFilters],
  );
  const total = useMemo(() => sumProfit(filteredRows), [filteredRows]);
  const groups = useMemo(
    () => groupProfit(filteredRows, subReport.grouping),
    [filteredRows, subReport],
  );
  const percent = profitPercent(total);
  const pagedRows = paginate(filteredRows, page, ROWS_PER_PAGE);

  // A column whose value the filters already fix is left out, as on OP Report (ADR-126).
  const hidden: ProfitViewHidden = {
    date: appliedRange.from === appliedRange.to,
    type: appliedFilters.billingTypes?.length === 1,
    consultant: !opSubReport.showConsultant || Boolean(appliedFilters.consultantId),
  };
  const filterSummary = [
    !opSubReport.billingType && billingTypesSummary(appliedFilters),
    appliedFilters.departmentId &&
      `Department: ${resolveRecordLabel('department', appliedFilters.departmentId)}`,
    appliedFilters.consultantId &&
      `Consultant: ${consultantLabel(appliedFilters.consultantId)}`,
    appliedFilters.search?.trim() && `Search: "${appliedFilters.search.trim()}"`,
  ].filter((part): part is string => Boolean(part));
  const periodLine = [
    formatDateRangeLabel(appliedRange.from, appliedRange.to),
    ...filterSummary,
  ].join(' · ');

  const tiles: { label: string; value: string; hint: string; tone?: 'success' | 'charge' }[] = [
    {
      label: 'Amount',
      value: formatCurrency(total.charge),
      tone: 'charge',
      hint: `${total.lines} bill line${total.lines === 1 ? '' : 's'}${total.discount > 0 ? ` · −${formatCurrency(total.discount)} discount` : ''}`,
    },
    {
      label: 'Hospital share',
      value: formatCurrency(total.hospitalShare),
      hint: "After the doctor's part",
    },
    {
      label: 'Running cost',
      value: formatCurrency(total.runningCost),
      hint: 'Tests, scans, outside labs, injections',
    },
    {
      label: 'Hospital profit',
      value: formatCurrency(total.profit),
      hint: percent === null ? 'Nothing costed yet' : `${percent}% profit`,
      tone: 'success',
    },
  ];
  const notCostedNote =
    total.notCostedRevenue > 0
      ? `${formatCurrency(total.notCostedRevenue)} billed has no cost set yet (a consultant with no charge for that consultation type, or a service with no running cost) and isn't in the share, running cost or profit.`
      : null;

  return (
    <div className="flex flex-1 flex-col">
      {/* The banner names the account, as on OP Report (ADR-159/163); print and export keep the report's own title. */}
      <PageBanner
        icon={CalendarRange}
        title={getAccountsCategory('op').label}
        subtitle={subReport.subtitle}
        backTo="/finance/accounts"
        backLabel="Back to Accounts and Finance"
      />

      <div className="flex flex-1 flex-col gap-4 p-4 sm:p-6 lg:p-8">
        <AccountsNavTabs />

        <ReportFilterBar
          range={range}
          filters={filters}
          onRangeChange={setRange}
          onFiltersChange={setFilters}
          onReset={reset}
          showBillingType={!opSubReport.billingType}
          showDepartment={opSubReport.showDepartment}
          showConsultant={opSubReport.showConsultant}
          exportSlot={
            <>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="gap-1.5"
                onClick={() => window.print()}
                disabled={filteredRows.length === 0}
              >
                <Printer className="h-4 w-4" />
                Print
              </Button>
              <ProfitViewExportButtons
                range={appliedRange}
                title={title}
                groupLabel={groupLabel}
                groups={groups}
                total={total}
                rows={filteredRows}
                hidden={hidden}
              />
            </>
          }
        />

        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
          {tiles.map((tile) => (
            <div
              key={tile.label}
              className="flex flex-col gap-0.5 rounded-lg border border-border bg-card p-4"
            >
              <span className="text-xs text-muted-foreground">{tile.label}</span>
              <span
                className={
                  tile.tone === 'success'
                    ? 'text-lg font-semibold text-success'
                    : tile.tone === 'charge'
                      ? `text-lg font-semibold ${CHARGE_TEXT_CLASS}`
                      : 'text-lg font-semibold text-foreground'
                }
              >
                {tile.value}
              </span>
              <span className="text-[11px] text-muted-foreground">{tile.hint}</span>
            </div>
          ))}
        </div>
        {notCostedNote && <p className="text-xs text-muted-foreground">{notCostedNote}</p>}

        {isLoadingBillings ? (
          <div className="flex items-center gap-2 py-6 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Loading bills…
          </div>
        ) : filteredRows.length === 0 ? (
          <p className="text-sm text-muted-foreground">
            No OP or Emergency bills match the current filters.
          </p>
        ) : (
          <>
            <section aria-labelledby="profit-groups" className="flex flex-col gap-2">
              <h2 id="profit-groups" className="text-sm font-semibold text-foreground">
                By {groupLabel.toLowerCase()}
              </h2>
              <ProfitGroupsTable
                groups={groups}
                total={total}
                groupLabel={groupLabel}
                variant="screen"
              />
            </section>

            <section aria-labelledby="profit-lines" className="flex flex-col gap-2">
              <div className="flex flex-col gap-0.5">
                <h2 id="profit-lines" className="text-sm font-semibold text-foreground">
                  Billed Services{' '}
                  <span className="font-normal text-muted-foreground">
                    ({filteredRows.length} line items, latest first)
                  </span>
                </h2>
                <p className="text-xs text-muted-foreground">{periodLine}</p>
              </div>
              <ProfitLinesTable rows={pagedRows.items} hidden={hidden} variant="screen" />
              <Pagination meta={pagedRows.meta} onPageChange={setPage} />
            </section>
          </>
        )}
      </div>

      {/* Printed view — hidden on screen, shown alone once printing starts (index.css's
       * `.print-target` rule), as on OP Report: every line, not just the page on screen. */}
      <div
        className="print-target hidden bg-white p-6 text-black print:block"
        style={REPORT_PRINT_STYLE}
      >
        <PrintPageStyle document="report" />
        <div className="flex flex-col items-center gap-1 border-b-2 border-black pb-3 text-center">
          <span className="text-2xl font-bold tracking-tight">{hospitalName}</span>
          <span className="text-sm font-semibold">{title}</span>
        </div>
        <div className="mt-3 flex items-start justify-between gap-6 text-sm">
          <span>{periodLine}</span>
          <span className="whitespace-nowrap text-gray-600">
            Printed {serverNow().toLocaleString('en-IN')}
          </span>
        </div>
        <div className="mt-3 grid grid-cols-4 border border-black text-sm">
          {tiles.map((tile) => (
            <div
              key={tile.label}
              className="flex flex-col gap-0.5 border-r border-black px-2 py-1.5 last:border-r-0"
            >
              <span className="text-xs text-gray-600">{tile.label}</span>
              <span className="font-semibold">{tile.value}</span>
            </div>
          ))}
        </div>
        {notCostedNote && <p className="mt-1 text-xs text-gray-600">{notCostedNote}</p>}
        <h3 className="mt-4 text-sm font-bold">By {groupLabel.toLowerCase()}</h3>
        <ProfitGroupsTable groups={groups} total={total} groupLabel={groupLabel} variant="print" />
        <h3 className="mt-4 text-sm font-bold">Billed Services</h3>
        <ProfitLinesTable rows={filteredRows} hidden={hidden} variant="print" total={total} />
      </div>
    </div>
  );
}
