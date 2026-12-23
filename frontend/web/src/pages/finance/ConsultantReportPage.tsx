import { Stethoscope } from 'lucide-react';
import { useMemo } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { useInvoicesForReportQuery } from '@/features/billing';
import { useMasterOptionsQuery } from '@/features/masters';
import {
  ConsultantProfitTable,
  ProfitSummaryCards,
  ReportFilterBar,
  AccountsNavTabs,
  filterProfitRows,
  getProfitByConsultant,
  getProfitRows,
  getProfitTotals,
  useReportFilters,
} from '@/features/reports';

/**
 * Consultant Profit Report — revenue/cost/profit attributed to each consultant. Scoped to
 * Consultation-type invoice lines only, the only BillingType that carries consultant
 * attribution at all (stated in the subtitle, not silently implied). Reads
 * `billedConsultantId` rather than `consultantId` so a *paid* consultation still attributes
 * correctly — `consultantId` itself is cleared once a line item is paid (ADR-048); the whole
 * point of adding `billedConsultantId` was to make this report possible without that gap
 * silently omitting the majority of real (paid) revenue.
 *
 * Same shared filter bar and live, session-remembered filters every other Finance report uses
 * (see useReportFilters' own doc comment), showing the default range on first load —
 * Billing Type and Consultant dropdowns are
 * hidden here: Billing Type is always Consultation, and this report is already one row per
 * consultant, so filtering it down to a single one has no real use.
 */
export default function ConsultantReportPage() {
  const { range, filters, appliedRange, appliedFilters, setRange, setFilters, reset } = useReportFilters('consultant');

  const { data: billings, isPending: isLoadingBillings } = useInvoicesForReportQuery(appliedRange);
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');

  // Depends on consultantOptions even though getProfitRows doesn't take it as a parameter —
  // resolveItemCostPrice (called inside getProfitRows) reads the consultant reference cache
  // synchronously for Consultation lines (billed consultant's charge per consultation type),
  // same as resolveRecordLabel does for names; without this dependency, `rows` (and everything
  // derived from it below) would freeze at whatever the cache held on the very first render —
  // usually still empty — and never pick up the real figures once the priming query resolves.
  // Mirrors ProfitReportPage's identical reasoning for its own `rows` memo.
  const rows = useMemo(
    () => getProfitRows(billings ?? [], appliedRange),
    [billings, appliedRange, consultantOptions],
  );
  const filteredRows = useMemo(() => filterProfitRows(rows, appliedFilters), [rows, appliedFilters]);
  const consultationRows = useMemo(() => filteredRows.filter((row) => row.billingType === 'Consultation'), [filteredRows]);
  const totals = useMemo(() => getProfitTotals(consultationRows), [consultationRows]);
  const byConsultant = useMemo(() => getProfitByConsultant(consultationRows), [consultationRows]);

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Stethoscope}
        title="Consultant Profit Report"
        subtitle="Consultant share and profit per consultant — Consultation charges only, the only billing type that carries consultant attribution."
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
            showConsultant={false}
          />

          {/* No Revenue (ADR-158). */}
          <ProfitSummaryCards totals={totals} hidden={{ revenue: true }} />

          <div className="flex flex-col gap-3">
            <h2 className="text-sm font-semibold text-foreground">
              By Consultant <span className="font-normal text-muted-foreground">({byConsultant.length} consultants)</span>
            </h2>
            {isLoadingBillings ? (
              <p className="text-sm text-muted-foreground">Loading invoices…</p>
            ) : byConsultant.length === 0 ? (
              <p className="text-sm text-muted-foreground">No consultation charges match the current filters.</p>
            ) : (
              <ConsultantProfitTable rows={byConsultant} />
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
