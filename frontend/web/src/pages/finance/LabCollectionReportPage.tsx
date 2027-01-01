import { FlaskConical, Loader2, Printer } from 'lucide-react';
import { useMemo, useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { branding } from '@/config/branding';
import { useAuth } from '@/features/auth/AuthContext';
import { useInvoicesForReportQuery } from '@/features/billing';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { REPORT_PRINT_STYLE } from '@/features/branding/reportPrintStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import {
  formatRupees,
  OWN_LAB,
  useAllDiagnosticServicesQuery,
  useDiagnosticCategoriesQuery,
  useDiagnosticProvidersQuery,
  usePrimeDiagnosticPackageCache,
} from '@/features/diagnostics';
import { useMasterOptionsQuery } from '@/features/masters';
import {
  AccountsNavTabs,
  buildLabCollectionExportSection,
  CHARGE_TEXT_CLASS,
  consultantLabel,
  COST_BASIS_NOTE,
  exportReportToCsv,
  exportReportToExcel,
  exportReportToPdf,
  ExportMenu,
  filterLabCollectionLines,
  getLabCollectionLines,
  groupLabCollection,
  LAB_NOT_SET,
  LabCollectionBillsDialog,
  labCollectionColumns,
  LabCollectionTable,
  ReportFilterBar,
  roundToPaise,
  totalLabCollection,
  useAccountsCategory,
  useReportFilters,
  type ExportFormatOption,
  type LabColumn,
} from '@/features/reports';
import { serverNow } from '@/lib/hospitalTime';
import { formatDateRangeLabel } from '@/lib/reportDateRange';
import { cn } from '@/lib/utils';

/**
 * Accounts & Finance → Lab Accounts → Lab Collection (ADR-286): every lab test and package billed
 * in the period, with its count, charge and total, split between the hospital, its own lab and one
 * column per outside lab. A lab's total is what it is owed; clicking it lists the patients and
 * bills. See labCollectionReport.ts for how a line is split. OPD-billed tests only, like the
 * Laboratory report: an inpatient's lab charges reach the final bill without naming the test.
 * Shows the hospital's share, so it needs "See profit" (ADR-157/236), and it appears once
 * Settings → Reports Visibility turns it on (ADR-120).
 */
export default function LabCollectionReportPage() {
  const category = useAccountsCategory();
  const canOpenTests = useAuth().hasPermission('diagnostics.view');
  const { range, filters, appliedRange, appliedFilters, setRange, setFilters, reset } = useReportFilters('lab-collection');
  const [openLab, setOpenLab] = useState<LabColumn | null>(null);

  const billingsQuery = useInvoicesForReportQuery(appliedRange);
  // A test's name, share, lab and running cost, and a package's, are read from the cache these fill.
  const testsQuery = useAllDiagnosticServicesQuery('Laboratory');
  const scansQuery = useAllDiagnosticServicesQuery('Radiology'); // a package can include a scan
  const packages = usePrimeDiagnosticPackageCache();
  const labsQuery = useDiagnosticProvidersQuery({ pageSize: 100, sort: 'name' });
  const sectionsQuery = useDiagnosticCategoriesQuery({ pageSize: 100, sort: 'name' });
  const { data: consultantOptions } = useMasterOptionsQuery('consultant');
  const { data: brandingConfig } = useBrandingQuery();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;

  const isError = billingsQuery.isError || testsQuery.isError || labsQuery.isError;
  // Nothing shows until the Masters are in: half-loaded, every test would read "Not set".
  const isLoading = !billingsQuery.data || !testsQuery.data || !scansQuery.data || !packages || !labsQuery.data;

  const lines = useMemo(() => {
    if (isLoading) return [];
    const sections = new Map((sectionsQuery.data?.items ?? []).map((section) => [section.id, section.name]));
    return getLabCollectionLines(billingsQuery.data ?? [], appliedRange, (id) => sections.get(id));
    // eslint-disable-next-line react-hooks/exhaustive-deps -- the tests, scans and packages are read through the cache their queries fill
  }, [isLoading, billingsQuery.data, appliedRange, testsQuery.data, scansQuery.data, packages, sectionsQuery.data]);

  const { consultantId, labKey, search } = appliedFilters;
  const filteredLines = useMemo(() => filterLabCollectionLines(lines, { consultantId, labKey, search }), [lines, consultantId, labKey, search]);
  const rows = useMemo(() => groupLabCollection(filteredLines), [filteredLines]);
  const totals = useMemo(() => totalLabCollection(filteredLines), [filteredLines]);
  const labs = labsQuery.data?.items ?? [];
  const allColumns = labCollectionColumns(labs, lines);
  const columns = labCollectionColumns(labs, filteredLines, labKey);
  const hasCostBasis = rows.some((row) => row.basis === 'cost');

  const labLabel = (key: string) => allColumns.find((column) => column.key === key)?.label ?? 'Lab';
  const ownLab = totals.byLab.get(OWN_LAB) ?? 0;
  const notSet = totals.byLab.get(LAB_NOT_SET) ?? 0;
  const outsideLabs = roundToPaise([...totals.byLab].reduce((sum, [key, amount]) => (key === OWN_LAB || key === LAB_NOT_SET ? sum : sum + amount), 0));
  const summaryCards: [label: string, value: number][] = [
    ['Total Charge', totals.total],
    ['Hospital share', totals.hospitalShare],
    ['Own lab', ownLab],
    ['Outside labs', outsideLabs],
    ...(notSet > 0 ? [['Not set', notSet] as [string, number]] : []),
    ...(totals.discount > 0
      ? ([
          ['Discount given', totals.discount],
          ['Hospital share after discount', roundToPaise(totals.hospitalShare - totals.discount)],
        ] as [string, number][])
      : []),
  ];

  const filterSummary = [
    consultantId && consultantOptions && `Consultant: ${consultantLabel(consultantId)}`,
    labKey && `Lab: ${labLabel(labKey)}`,
    search?.trim() && `Search: "${search.trim()}"`,
  ].filter((part): part is string => Boolean(part));
  const periodLine = [formatDateRangeLabel(appliedRange.from, appliedRange.to), ...filterSummary].join(' · ');

  async function handleExport(format: ExportFormatOption) {
    const filenameBase = `lab-collection_${appliedRange.from}_to_${appliedRange.to}`;
    const sections = [buildLabCollectionExportSection(rows, columns, totals)];
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, sections);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, sections);
    else exportReportToPdf(`${filenameBase}.pdf`, `Lab Collection (${periodLine})`, sections, 'landscape');
  }

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={FlaskConical}
        title={category.label}
        subtitle="Lab Collection: each test's billed total, split between the hospital, its own lab and every outside lab. OPD-billed data only."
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
            labOptions={allColumns.map((column) => ({ value: column.key, label: column.label }))}
            searchPlaceholder="Search by test, category, patient or bill no…"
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

          {isError ? (
            <p className="text-sm text-destructive">Couldn't load the lab collection for this period. Press Refresh, or pick a shorter period.</p>
          ) : isLoading ? (
            <div className="flex items-center gap-2 py-6 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" />
              Loading lab bills…
            </div>
          ) : (
            <>
              <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 xl:grid-cols-[repeat(auto-fit,minmax(10rem,1fr))]">
                {summaryCards.map(([label, value]) => (
                  <Card key={label}>
                    <CardContent className="flex flex-col gap-0.5 py-4">
                      <span className="text-xs text-muted-foreground">{label}</span>
                      <span className={cn('text-lg font-semibold', label === 'Total Charge' ? CHARGE_TEXT_CLASS : 'text-foreground')}>{formatRupees(value)}</span>
                    </CardContent>
                  </Card>
                ))}
              </div>

              <p className="text-xs text-muted-foreground">{periodLine}</p>

              {rows.length === 0 ? (
                <p className="text-sm text-muted-foreground">No lab tests were billed for the current filters.</p>
              ) : (
                <>
                  <LabCollectionTable rows={rows} columns={columns} totals={totals} variant="screen" onOpenLab={setOpenLab} linkTests={canOpenTests} />
                  <div className="flex flex-col gap-1 text-xs text-muted-foreground">
                    {hasCostBasis && <p>{COST_BASIS_NOTE}</p>}
                    {notSet > 0 && <p>Not set: no percentage and no running cost, or the lab isn't known. Open the test to enter them.</p>}
                    <p>Shares are worked out before any discount: the lab gets its full share, and the hospital bears the discount.</p>
                  </div>
                </>
              )}
            </>
          )}
        </div>
      </div>

      {openLab && (
        <LabCollectionBillsDialog
          column={openLab}
          lines={filteredLines.filter((line) => line.labKey === openLab.key)}
          total={totals.byLab.get(openLab.key) ?? 0}
          periodLine={periodLine}
          onClose={() => setOpenLab(null)}
        />
      )}

      {/* Printed view — hidden on screen, shown alone once printing starts (index.css's
       * `.print-target` rule), the same convention as Cancelled Bills'. */}
      <div className="print-target hidden bg-white p-6 text-black print:block" style={REPORT_PRINT_STYLE}>
        <PrintPageStyle document="report" />
        <div className="flex flex-col items-center gap-1 border-b-2 border-black pb-3 text-center">
          <span className="text-2xl font-bold tracking-tight">{hospitalName}</span>
          <span className="text-sm font-semibold">Lab Collection</span>
        </div>
        <div className="mt-3 flex items-start justify-between gap-6 text-sm">
          <span>{periodLine}</span>
          <span className="whitespace-nowrap text-gray-600">Printed {serverNow().toLocaleString('en-IN')}</span>
        </div>
        <div className="mt-3 flex border border-black text-sm">
          {summaryCards.map(([label, value]) => (
            <div key={label} className="flex flex-1 flex-col gap-0.5 border-r border-black px-2 py-1.5 last:border-r-0">
              <span className="text-xs text-gray-600">{label}</span>
              <span className="font-semibold">{formatRupees(value)}</span>
            </div>
          ))}
        </div>
        <LabCollectionTable rows={rows} columns={columns} totals={totals} variant="print" />
        {hasCostBasis && <p className="mt-2 text-[10px]">{COST_BASIS_NOTE}</p>}
      </div>
    </div>
  );
}
