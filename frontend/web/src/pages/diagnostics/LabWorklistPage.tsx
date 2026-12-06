import { ClipboardList, Loader2 } from 'lucide-react';
import { useSearchParams } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { Card, CardContent } from '@/components/ui/card';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { Pagination } from '@/features/billing';
import {
  LAB_RESULT_ENTRY_ONLY,
  LabWorklistFilters,
  LabWorklistTable,
  useLabOrdersQuery,
  type LabOrderPriority,
  type LabOrderStatus,
} from '@/features/laboratory';
import { defaultReportDateRange, toRangeEnd, toRangeStart } from '@/lib/reportDateRange';

const RESULTS_PAGE_SIZE = 20;
const CLEARED = '-';

/** The full lab worklist ('/diagnostics/lab/worklist') — searchable, filterable by status/
 * priority/date-range, paginated. Mirrors InvoiceLedgerPage's own layout shape. The search,
 * filters and page live in the address, so Back from an order returns to the same list. */
export default function LabWorklistPage() {
  const [params, setParams] = useSearchParams();
  const defaults = defaultReportDateRange();
  const search = params.get('q') ?? '';
  const status = (params.get('status') ?? undefined) as LabOrderStatus | undefined;
  const priority = (params.get('priority') ?? undefined) as LabOrderPriority | undefined;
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
    pageSize: RESULTS_PAGE_SIZE,
    sort: '-createdAt',
    search: debouncedSearch || undefined,
    status,
    priority,
    // Full-day bounds — the backend compares CreatedAt <= dateTo, so a bare date would stop at
    // that day's midnight and hide everything created on the To day itself.
    dateFrom: toRangeStart(dateFrom),
    dateTo: toRangeEnd(dateTo),
  });

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={ClipboardList}
        title="Lab Worklist"
        subtitle={LAB_RESULT_ENTRY_ONLY ? 'Every lab order: open one to enter its results and print the report.' : 'Every lab order — sample collection through report release.'}
        backTo="/diagnostics/lab/dashboard"
        backLabel="Back to Laboratory Workflow"
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        <LabWorklistFilters
          filters={{ search, status, priority, dateFrom, dateTo }}
          onChange={(next) =>
            update({
              q: next.search || undefined,
              status: next.status,
              priority: next.priority,
              from: next.dateFrom === defaults.from ? undefined : next.dateFrom || CLEARED,
              to: next.dateTo === defaults.to ? undefined : next.dateTo || CLEARED,
              page: undefined,
            })
          }
        />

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
                {debouncedSearch || status || priority || dateFrom || dateTo ? 'Try a different search or filter.' : 'Lab orders created from Billing will appear here.'}
              </p>
            </CardContent>
          </Card>
        )}

        {!isPending && !isError && data && data.items.length > 0 && (
          <div className="flex flex-col gap-3">
            <LabWorklistTable orders={data.items} backLabel="Back to Lab Worklist" />
            <Pagination meta={data.meta} onPageChange={setPage} />
          </div>
        )}
      </div>
    </div>
  );
}
