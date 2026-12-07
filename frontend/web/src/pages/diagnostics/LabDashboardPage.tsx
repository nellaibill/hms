import { ClipboardList, Loader2, Microscope, Ruler } from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';
import { NumberedPagination } from '@/components/NumberedPagination';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import {
  LAB_RESULT_ENTRY_ONLY,
  LAB_WORKFLOW_BACK,
  LabDashboardSummaryCards,
  LabWorklistFilters,
  LabWorklistTable,
  useLabDashboardSummaryQuery,
  useLabOrdersQuery,
  type LabOrderPriority,
  type LabOrderStatus,
  type LabPaymentStatus,
} from '@/features/laboratory';
import { defaultReportDateRange, toRangeEnd, toRangeStart } from '@/lib/reportDateRange';

/** ADR-219: 25 lab orders a page. */
const PAGE_SIZE = 25;
const CLEARED = '-';

/**
 * The Laboratory Workflow page ('/diagnostics/lab/dashboard') is the lab's list (ADR-219): every
 * lab bill's order, searchable and filtered by date range, consultant, payment and results,
 * 25 a page with numbered pages. It replaces the "Recent Activity" strip and its separate Full
 * Worklist page ('/diagnostics/lab/worklist' now opens this one). The search, filters and page
 * live in the address, so Back from an order returns to the same list. The full workflow keeps
 * its summary tiles above the list.
 */
export default function LabDashboardPage() {
  const { data: summary, isPending: summaryPending } = useLabDashboardSummaryQuery();

  const [params, setParams] = useSearchParams();
  const defaults = defaultReportDateRange();
  const search = params.get('q') ?? '';
  const status = (params.get('status') ?? undefined) as LabOrderStatus | undefined;
  const priority = (params.get('priority') ?? undefined) as LabOrderPriority | undefined;
  const consultantId = params.get('consultant') ?? undefined;
  const paymentStatus = (params.get('payment') ?? undefined) as LabPaymentStatus | undefined;
  const resultsParam = params.get('results');
  const resultsEntered = resultsParam === 'entered' ? true : resultsParam === 'pending' ? false : undefined;
  // A date cleared to show every day is kept as "-", so it doesn't fall back to the default.
  const dateParam = (key: string, fallback: string) => {
    const value = params.get(key);
    return value === null ? fallback : value === CLEARED ? '' : value;
  };
  const dateFrom = dateParam('from', defaults.from);
  const dateTo = dateParam('to', defaults.to);
  const page = Math.max(1, Number(params.get('page')) || 1);

  // Replace, not push: typing a search shouldn't fill the history with one entry per letter.
  const update = (next: Record<string, string | undefined>) =>
    setParams(
      (current) => {
        const merged = new URLSearchParams(current);
        for (const [key, value] of Object.entries(next)) {
          if (value) merged.set(key, value);
          else merged.delete(key);
        }
        return merged;
      },
      { replace: true },
    );
  const setPage = (next: number) => update({ page: next > 1 ? String(next) : undefined });

  const debouncedSearch = useDebouncedValue(search);

  const { data, isPending, isError, error } = useLabOrdersQuery({
    page,
    pageSize: PAGE_SIZE,
    sort: '-createdAt',
    search: debouncedSearch || undefined,
    status,
    priority,
    consultantId,
    paymentStatus,
    resultsEntered,
    // Full-day bounds — the backend compares CreatedAt <= dateTo, so a bare date would stop at
    // that day's midnight and hide everything created on the To day itself.
    dateFrom: toRangeStart(dateFrom),
    dateTo: toRangeEnd(dateTo),
  });

  const filtered = Boolean(debouncedSearch || status || priority || consultantId || paymentStatus || resultsEntered !== undefined);

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Microscope}
        title="Laboratory Workflow"
        subtitle={
          LAB_RESULT_ENTRY_ONLY
            ? 'Enter the results of billed lab tests and print the report.'
            : 'Sample collection through result entry, verification, and report release — the day-to-day lab worklist.'
        }
        backTo="/diagnostics/lab"
        backLabel="Back to Central Laboratory"
        rightActions={
          <Button asChild size="sm" className="gap-1.5 bg-blue-600 text-white shadow-sm hover:bg-blue-700">
            <Link to="/diagnostics/lab/reference-ranges" state={LAB_WORKFLOW_BACK}>
              <Ruler className="h-3.5 w-3.5" />
              Reference Ranges
            </Link>
          </Button>
        }
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        {/* The tiles count the full workflow's stages, which the result-entry-only flow (ADR-207) skips. */}
        {!LAB_RESULT_ENTRY_ONLY && <LabDashboardSummaryCards summary={summary} isLoading={summaryPending} />}

        <LabWorklistFilters
          filters={{ search, status, priority, dateFrom, dateTo, consultantId, paymentStatus, resultsEntered }}
          onChange={(next) =>
            update({
              q: next.search || undefined,
              status: next.status,
              priority: next.priority,
              consultant: next.consultantId,
              payment: next.paymentStatus,
              results: next.resultsEntered === undefined ? undefined : next.resultsEntered ? 'entered' : 'pending',
              from: next.dateFrom === defaults.from ? undefined : next.dateFrom || CLEARED,
              to: next.dateTo === defaults.to ? undefined : next.dateTo || CLEARED,
              page: undefined,
            })
          }
          onReset={() => setParams(new URLSearchParams(), { replace: true })}
        />

        <div className="flex flex-col gap-2">
          <div className="flex items-center gap-1.5">
            <ClipboardList className="h-4 w-4 text-primary" />
            <h2 className="text-sm font-semibold text-foreground">Lab Orders</h2>
          </div>

          {isPending && (
            <div className="flex items-center justify-center gap-2 py-16 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" />
              Loading lab orders…
            </div>
          )}

          {isError && (
            <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {error instanceof Error ? error.message : 'Failed to load lab orders.'}
            </p>
          )}

          {!isPending && !isError && data && data.items.length === 0 && (
            <Card className="border-dashed">
              <CardContent className="flex flex-col items-center gap-2 py-16 text-center">
                <p className="text-sm font-medium text-foreground">No lab orders found</p>
                <p className="text-sm text-muted-foreground">
                  {filtered || dateFrom || dateTo ? 'Try a different search, filter or date range.' : 'Lab orders created from Billing will appear here.'}
                </p>
              </CardContent>
            </Card>
          )}

          {!isPending && !isError && data && data.items.length > 0 && (
            <div className="flex flex-col gap-3">
              <LabWorklistTable orders={data.items} backLabel={LAB_WORKFLOW_BACK.backLabel} />
              <NumberedPagination meta={data.meta} onPageChange={setPage} />
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
