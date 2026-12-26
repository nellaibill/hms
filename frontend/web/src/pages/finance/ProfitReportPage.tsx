import { Loader2, Printer, TrendingUp } from 'lucide-react';
import { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { consultationTypeReportLabel, useInvoicesForReportQuery, useLabReportTimesQuery } from '@/features/billing';
import { useDiagnosticTestServices } from '@/features/billing/hooks/useDiagnosticTestServices';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache, useScanCategoryOptions } from '@/features/diagnostics';
import { resolveRecordLabel, useMasterOptionsQuery } from '@/features/masters';
import { formatDateRangeLabel } from '@/lib/reportDateRange';
import {
  billingTypesSummary,
  consultantCostPrintColumns,
  consultantLabel,
  DEFAULT_BILL_SORT,
  filterProfitRows,
  getAccountsCategory,
  getProfitRows,
  getProfitTotals,
  groupProfitRowsByHead,
  onlyOpAccountBillings,
  opReportHiddenColumns,
  opSubReportFilters,
  OP_REPORT_PROFIT_LABELS,
  OP_SUB_REPORTS,
  groupRowsByBill,
  LabBillGroupTable,
  nextBillSort,
  Pagination,
  paginate,
  ProfitExportButtons,
  ProfitReportPrint,
  ProfitSummaryCards,
  ProfitTable,
  ProfitTotalsBar,
  ReportFilterBar,
  AccountsNavTabs,
  serviceFilterOptions,
  sortBills,
  useReportFilters,
  withOwnServiceChoice,
  type BillSort,
  type BillSortColumn,
  type OpReportKey,
  type ProfitHeadGroup,
} from '@/features/reports';

/** 50 lines (or Lab bills) a page, scrolled inside the table's own box (ADR-269). */
const ROWS_PER_PAGE = 50;

/**
 * Finance & Billing's OP Report (was "Hospital Profit Report"; ADR-119) — margin per billed
 * service line on bills for OP and Emergency visits only (ADR-121, ADR-146), computed live from
 * each service's current CostPrice against what was actually billed (see
 * features/reports/profitReport.ts's own doc comments for why this is a live lookup rather
 * than a historical snapshot, and why Pharmacy/uncosted services show "—" instead of a
 * fabricated figure). Primes every reference cache describeBillingItem/resolveItemCostPrice
 * read from, the same set InvoiceDetailCard primes for an equivalent reason: this page can be
 * opened directly, without ever visiting a live billing form first.
 *
 * Filters are live and remembered for the browser session — see useReportFilters' own doc
 * comment (shared with every other Finance report, not just this one). The report for the
 * default range is shown on first load; Reset returns to it.
 *
 * `subReport` picks one of OP Report's sub-reports (ADR-155): All Services, or one kind of
 * service with its own columns (see OP_SUB_REPORTS). Every sub-report reads the same stored
 * filters ('profit'), so the dates and search stay put when switching between them.
 *
 * With more than one kind of service in view (All Services, no Billing Type picked), the lines
 * go head by head — Consultation, Radiology, Procedure, Injection, Lab — each with its subtotal,
 * and a totals bar stays at the foot of the screen through scrolling and paging (ADR-171).
 *
 * Print Consultant Cost (ADR-226) prints the same report less Charge and Hospital Cost: only the
 * Consultant Cost and the Discount are left of the money. Not on Lab or File, which pay no consultant.
 */
export default function ProfitReportPage({ subReport: subReportKey = 'all' }: { subReport?: OpReportKey }) {
  const subReport = OP_SUB_REPORTS[subReportKey];
  const { title, labels } = subReport;
  const [page, setPage] = useState(1);
  const { range, filters, appliedRange, appliedFilters: storedFilters, setRange, setFilters, reset } = useReportFilters('profit', () => setPage(1));
  const subReportFilters = useMemo(() => opSubReportFilters(subReport, storedFilters), [subReport, storedFilters]);

  const { data: billings, isPending: isLoadingBillings } = useInvoicesForReportQuery(appliedRange);

  // Each hook below primes a synchronous, module-level reference cache (Masters' registry.ts /
  // diagnostics' referenceCache.ts) that resolveItemCostPrice/describeBillingItem read
  // directly — mutating that cache doesn't itself trigger a re-render. Capturing each hook's
  // `data` and listing it in the rows useMemo's dependency array below is what makes `rows`
  // actually recompute once priming resolves; without it, this page would keep showing its
  // first (cache-still-empty) render's service labels/costs forever, since `billings` and
  // `appliedRange` — the memo's other real inputs — never themselves change when priming
  // finishes.
  const { data: diagnosticTestOptions } = useMasterOptionsQuery('diagnosticTest');
  const { data: departmentOptions } = useMasterOptionsQuery('department');
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');
  const { data: consultationTypeOptions } = useMasterOptionsQuery('consultationType');
  const { services: radiologyServices } = useDiagnosticServices('Radiology');
  const { services: laboratoryServices } = useDiagnosticServices('Laboratory');
  const diagnosticPackages = usePrimeDiagnosticPackageCache();
  // The File OP Report's Service filter (ADR-259) lists the active File services.
  const { services: fileServices } = useDiagnosticTestServices('File');

  // The Radiology OP Report's Category filter (ADR-200): the categories that hold a scan, in the
  // Price List's order (see useScanCategoryOptions).
  const { options: allScanCategoryOptions } = useScanCategoryOptions();
  const scanCategoryOptions = subReport.showScanCategory ? allScanCategoryOptions : undefined;

  const rows = useMemo(
    () => getProfitRows(onlyOpAccountBillings(billings ?? []), appliedRange),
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
  // The Service filter, by the name the Service column shows, so the report can be printed for
  // one of them: Regular, Priority… on Consultation (ADR-242); each File service on File (ADR-259).
  const serviceLabels = useMemo(() => {
    const { billingType } = subReport;
    if (!subReport.showServiceFilter || !billingType) return undefined;
    const masterLabels =
      billingType === 'File'
        ? fileServices.map((service) => resolveRecordLabel('diagnosticTest', service.id))
        : (consultationTypeOptions ?? []).map((type) => consultationTypeReportLabel(type.id));
    return serviceFilterOptions(billingType, masterLabels, rows);
  }, [subReport, fileServices, consultationTypeOptions, rows]);
  const serviceOptions = useMemo(() => serviceLabels?.map((label) => ({ value: label, label })), [serviceLabels]);
  const appliedFilters = useMemo(() => withOwnServiceChoice(subReportFilters, serviceLabels), [subReportFilters, serviceLabels]);
  const filteredRows = useMemo(() => filterProfitRows(rows, appliedFilters), [rows, appliedFilters]);
  const totals = useMemo(() => getProfitTotals(filteredRows), [filteredRows]);
  // Head by head only when the list can hold more than one kind of service (ADR-171) — every
  // type, or two or more ticked (ADR-194).
  const groupByHead = appliedFilters.billingTypes?.length !== 1;
  const headGroups = useMemo(() => (groupByHead ? groupProfitRowsByHead(filteredRows) : undefined), [groupByHead, filteredRows]);
  const orderedRows = useMemo(() => (headGroups ? headGroups.flatMap((group) => group.rows) : filteredRows), [headGroups, filteredRows]);

  // ADR-231: the Lab OP Report lists bills, not tests: one row per bill, its tests opened under it.
  const groupByBill = subReportKey === 'laboratory';
  const billGroups = useMemo(() => (groupByBill ? groupRowsByBill(orderedRows) : []), [groupByBill, orderedRows]);

  // ADR-274: a sort puts every page's bills in order, so one by Report Generation Time needs all
  // their times, asked for only while sorted by it. Until they arrive the bills keep the usual order.
  const [chosenBillSort, setChosenBillSort] = useState<BillSort>(DEFAULT_BILL_SORT);
  const isSortedByReport = chosenBillSort.by === 'report';
  const billIdsToSort = useMemo(() => (isSortedByReport ? billGroups.map((bill) => bill.invoiceId) : []), [isSortedByReport, billGroups]);
  const { data: allReportTimes, isFetching: isFetchingAllReportTimes, isError: isSortFailed, refetch: retrySort } = useLabReportTimesQuery(billIdsToSort);
  const billSort = isSortedByReport && !allReportTimes ? DEFAULT_BILL_SORT : chosenBillSort;
  const sortedBills = useMemo(() => sortBills(billGroups, billSort, allReportTimes), [billGroups, billSort, allReportTimes]);
  function changeBillSort(column: BillSortColumn) {
    if (column === 'report' && isSortFailed && !allReportTimes) {
      void retrySort();
      return;
    }
    setChosenBillSort(nextBillSort(chosenBillSort, column));
    setPage(1);
  }

  const pagedRows = paginate(orderedRows, page, ROWS_PER_PAGE);
  const pagedBills = paginate(sortedBills, page, ROWS_PER_PAGE);
  const pageMeta = groupByBill ? pagedBills.meta : pagedRows.meta;
  // ADR-270: the Lab OP Report's Report Generation Time, asked for the bills on this page.
  const { data: pageReportTimes } = useLabReportTimesQuery(groupByBill && !allReportTimes ? pagedBills.items.map((bill) => bill.invoiceId) : []);
  const reportTimes = allReportTimes ?? pageReportTimes;
  const isLastPage = pageMeta.page >= pageMeta.totalPages;

  // The table scrolls inside its own box (ADR-269), which starts at the top of each page and of a
  // new date range, filter or sort. Not on a reload of the same figures (Refresh), so it stays put then.
  const tableTopRef = useRef<HTMLDivElement>(null);
  const tableBoxRef = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    tableBoxRef.current?.scrollTo({ top: 0 });
  }, [page, appliedRange, storedFilters, billSort]);

  // A head's chip in the totals bar goes to the page its first line is on, and the box scrolls to
  // that head's heading row, just under the pinned column headings.
  function goToHead(group: ProfitHeadGroup) {
    const firstIndex = orderedRows.indexOf(group.rows[0]);
    if (firstIndex < 0) return;
    flushSync(() => setPage(Math.floor(firstIndex / ROWS_PER_PAGE) + 1));
    tableTopRef.current?.scrollIntoView({ behavior: 'instant', block: 'start' });
    const box = tableBoxRef.current;
    const headRow = box?.querySelector<HTMLElement>(`[data-head="${group.billingType}"]`);
    if (box && headRow) box.scrollTop = headRow.offsetTop - (box.querySelector('thead')?.offsetHeight ?? 0);
  }

  // A column whose value the filters already fix is left out (ADR-126); the value is named in
  // the heading (and the printout's header line) instead.
  const hidden = opReportHiddenColumns(appliedRange, appliedFilters, subReport);
  // One consultant picked hides Department too — name it when all their lines share one.
  const consultantDepartmentIds =
    appliedFilters.consultantId && !appliedFilters.departmentId ? [...new Set(filteredRows.map((row) => row.departmentId).filter(Boolean))] : [];
  const departmentId = appliedFilters.departmentId ?? (consultantDepartmentIds.length === 1 ? consultantDepartmentIds[0] : undefined);
  // ADR-226: Print Consultant Cost switches the printout over for one print, then back, so the
  // Print button and the browser's own Ctrl+P keep printing the full report.
  const [consultantCostPrint, setConsultantCostPrint] = useState(false);
  function printConsultantCost() {
    flushSync(() => setConsultantCostPrint(true));
    window.addEventListener('afterprint', () => setConsultantCostPrint(false), { once: true });
    window.print();
  }

  const filterSummary = [
    // A sub-report's own type is in its title.
    !subReport.billingType && billingTypesSummary(appliedFilters),
    departmentId && `Department: ${resolveRecordLabel('department', departmentId)}`,
    appliedFilters.consultantId && `Consultant: ${consultantLabel(appliedFilters.consultantId)}`,
    appliedFilters.scanCategoryId &&
      `Category: ${scanCategoryOptions?.find((option) => option.value === appliedFilters.scanCategoryId)?.label ?? appliedFilters.scanCategoryId}`,
    appliedFilters.serviceLabel && `Service: ${appliedFilters.serviceLabel}`,
    appliedFilters.search?.trim() && `Search: "${appliedFilters.search.trim()}"`,
  ].filter((part): part is string => Boolean(part));

  const listOrder = headGroups
    ? 'head by head, latest first in each'
    : billSort.by === 'report'
      ? `${billSort.direction === 'asc' ? 'earliest' : 'latest'} report first`
      : `${billSort.direction === 'asc' ? 'earliest' : 'latest'} first`;

  return (
    <div className="flex flex-1 flex-col">
      {/* The banner names the account (ADR-159); the sub-tab says which report, and print and export keep the report's own title. */}
      <PageBanner icon={TrendingUp} title={getAccountsCategory('op').label} subtitle={subReport.subtitle} backTo="/finance/accounts" backLabel="Back to Accounts and Finance" />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        <AccountsNavTabs />

        <div className="flex w-full flex-col gap-4">
          <ReportFilterBar
            range={range}
            filters={filters}
            onRangeChange={setRange}
            onFiltersChange={setFilters}
            onReset={reset}
            showBillingType={!subReport.billingType}
            showDepartment={subReport.showDepartment}
            showConsultant={subReport.showConsultant}
            scanCategoryOptions={scanCategoryOptions}
            serviceOptions={serviceOptions}
            exportSlot={
              <>
                <Button type="button" variant="outline" size="sm" className="gap-1.5" onClick={() => window.print()} disabled={filteredRows.length === 0}>
                  <Printer className="h-4 w-4" />
                  Print
                </Button>
                {!subReport.hideConsultantAmount && (
                  <Button type="button" variant="outline" size="sm" className="gap-1.5" onClick={printConsultantCost} disabled={filteredRows.length === 0}>
                    <Printer className="h-4 w-4" />
                    Print Consultant Cost
                  </Button>
                )}
                <ProfitExportButtons
                  range={appliedRange}
                  rows={filteredRows}
                  title={title}
                  labels={labels}
                  hideMargin
                  hidden={hidden}
                  showCostSplit={subReport.showCostSplit}
                  showToken={subReport.showToken}
                  discountLast
                  headGroups={headGroups}
                  totals={totals}
                />
              </>
            }
          />

          <ProfitSummaryCards totals={totals} labels={labels} hideMargin hidden={hidden} showCostSplit={subReport.showCostSplit} chargeFirstDiscountLast />

          <div className="flex flex-col gap-3">
            <div ref={tableTopRef} className="flex scroll-mt-20 flex-col gap-0.5">
              <h2 className="text-sm font-semibold text-foreground">
                Billed Services{' '}
                <span className="font-normal text-muted-foreground">
                  ({groupByBill && `${billGroups.length} bills, `}
                  {filteredRows.length} line items, {listOrder})
                </span>
              </h2>
              <p className="text-xs text-muted-foreground">{[formatDateRangeLabel(appliedRange.from, appliedRange.to), ...filterSummary].join(' · ')}</p>
            </div>
            {isLoadingBillings ? (
              <div className="flex items-center gap-2 py-6 text-sm text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" />
                Loading invoices…
              </div>
            ) : filteredRows.length === 0 ? (
              <p className="text-sm text-muted-foreground">No billed services match the current filters.</p>
            ) : (
              <>
                {groupByBill ? (
                  <LabBillGroupTable
                    bills={pagedBills.items}
                    labels={labels}
                    hidden={hidden}
                    reportTimes={reportTimes}
                    sort={billSort}
                    isSortLoading={isFetchingAllReportTimes && !allReportTimes}
                    onSortClick={changeBillSort}
                    grandTotal={isLastPage ? { totals, lineCount: filteredRows.length } : undefined}
                    scrollable
                    scrollRef={tableBoxRef}
                  />
                ) : (
                  <ProfitTable
                    rows={pagedRows.items}
                    labels={labels}
                    hidden={hidden}
                    showCostSplit={subReport.showCostSplit}
                    showToken={subReport.showToken}
                    discountLast
                    headGroups={headGroups}
                    grandTotal={isLastPage ? { totals, lineCount: filteredRows.length } : undefined}
                    scrollable
                    scrollRef={tableBoxRef}
                  />
                )}
                <Pagination meta={pageMeta} onPageChange={setPage} />
                <ProfitTotalsBar
                  totals={totals}
                  lineCount={filteredRows.length}
                  labels={labels}
                  hidden={hidden}
                  showCostSplit={subReport.showCostSplit}
                  headGroups={headGroups}
                  onSelectHead={goToHead}
                />
              </>
            )}
          </div>
        </div>
      </div>

      <ProfitReportPrint
        title={consultantCostPrint ? `${title} · Consultant Cost` : title}
        range={appliedRange}
        filterSummary={filterSummary}
        rows={orderedRows}
        totals={totals}
        labels={consultantCostPrint ? OP_REPORT_PROFIT_LABELS : labels}
        hidden={consultantCostPrint ? consultantCostPrintColumns(hidden) : hidden}
        showCostSplit={consultantCostPrint ? false : subReport.showCostSplit}
        showToken={subReport.showToken}
        discountLast
        headGroups={headGroups}
      />
    </div>
  );
}
