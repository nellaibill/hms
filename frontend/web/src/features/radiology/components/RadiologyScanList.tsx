import type { RadiologyBillingStatus, RadiologyListItem } from '@hms/shared';
import { Loader2, ScanLine, Search, User } from 'lucide-react';
import { useEffect, useMemo } from 'react';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { SearchableSelect, type SearchableSelectOption } from '@/components/ui/searchable-select';
import { Pagination } from '@/features/billing';
import { useScanCategoryOptions } from '@/features/diagnostics';
import { getDisplayLabel, getMasterConfig, useMasterOptionsQuery } from '@/features/masters';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import { cn } from '@/lib/utils';
import { useRadiologyLinesQuery } from '../hooks/useRadiologyLinesQuery';
import { defaultScanCategory, type RadiologyScanFilters } from '../scanFilters';

const PAGE_SIZE = 20;

/** The patient a picked scan belongs to, as the Radiology page's header shows them. */
export interface RadiologyScanPatient {
  id: string;
  name: string;
  initials: string;
  uhid: string;
  age?: number | null;
  gender?: string | null;
}

function patientDisplayName(row: RadiologyListItem): string {
  if (!row.patientFirstName) return row.patientName;
  return [row.patientTitle, row.patientFirstName, row.patientLastName].filter(Boolean).join(' ');
}

function toScanPatient(row: RadiologyListItem): RadiologyScanPatient {
  const first = row.patientFirstName ?? row.patientName;
  const last = row.patientLastName ?? '';
  return {
    id: row.patientId,
    name: patientDisplayName(row),
    initials: `${first[0] ?? ''}${last[0] ?? ''}`.toUpperCase(),
    uhid: row.patientUhid,
    age: row.patientAge,
    gender: row.patientGender,
  };
}

function formatBilledAt(iso: string): string {
  return new Date(iso).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: 'numeric', minute: '2-digit', hour12: true });
}

/** The same words the front desk's Billing Status column uses (ADR-181). */
const BILLING_STATUS: Record<RadiologyBillingStatus, { label: string; variant: 'secondary' | 'warning' | 'success' | 'destructive'; title?: string }> = {
  Paid: { label: 'Paid', variant: 'success' },
  NotPaid: { label: 'Not Paid', variant: 'destructive', title: 'Billed, payment not collected yet' },
  OnHold: { label: 'On hold', variant: 'warning', title: 'A discount on this bill is waiting for approval' },
  Cancelled: { label: 'Bill cancelled', variant: 'secondary', title: 'This bill was cancelled' },
};

function BillingStatusBadge({ status }: { status: RadiologyBillingStatus }) {
  const { label, variant, title } = BILLING_STATUS[status];
  return (
    <Badge variant={variant} title={title}>
      {label}
    </Badge>
  );
}

function useConsultantOptions(): SearchableSelectOption[] {
  const { data: consultants } = useMasterOptionsQuery('consultant');
  return useMemo(() => {
    const config = getMasterConfig('consultant');
    return [
      { value: '', label: 'All consultants' },
      ...(consultants ?? []).map((record) => ({ value: record.id, label: config ? getDisplayLabel(config, record) : record.id })),
    ];
  }, [consultants]);
}

interface RadiologyScanListProps {
  filters: RadiologyScanFilters;
  onFiltersChange: (filters: RadiologyScanFilters) => void;
  page: number;
  onPageChange: (page: number) => void;
  onSelect: (patient: RadiologyScanPatient) => void;
}

/**
 * The Radiology page's list (ADR-210): only billed scans, one row per scan, latest first —
 * filtered by Search (patient name, UHID or phone, bill number, scan name), Category (opens on
 * Ultrasound) and Consultant. Billing Status sits right after Select, so the scan room sees
 * whether a scan is paid for before calling the patient in. Select opens the patient's images.
 * The filters and page live in the page, so they're still set on coming back from a patient.
 */
export function RadiologyScanList({ filters, onFiltersChange, page, onPageChange, onSelect }: RadiologyScanListProps) {
  const { options: categoryOptions, isSettled: categoriesSettled } = useScanCategoryOptions();
  const consultantOptions = useConsultantOptions();
  const search = useDebouncedValue(filters.search.trim(), 300);

  // Open on Ultrasound once the categories are in (every category when the hospital has none).
  useEffect(() => {
    if (filters.categoryId === undefined && categoriesSettled) {
      onFiltersChange({ ...filters, categoryId: defaultScanCategory(categoryOptions)?.value ?? '' });
    }
  }, [filters, categoriesSettled, categoryOptions, onFiltersChange]);

  const { data, isPending, isError, isFetching } = useRadiologyLinesQuery(
    {
      page,
      pageSize: PAGE_SIZE,
      search: search || undefined,
      categoryId: filters.categoryId || undefined,
      consultantId: filters.consultantId || undefined,
    },
    { enabled: filters.categoryId !== undefined },
  );

  function change(next: Partial<RadiologyScanFilters>) {
    onFiltersChange({ ...filters, ...next });
    onPageChange(1);
  }

  const isFiltered = Boolean(search || filters.categoryId || filters.consultantId);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-end gap-4 rounded-lg border border-border bg-card p-4 shadow-soft-md">
        <div className="flex flex-col gap-1">
          <Label htmlFor="radiology-filter-search" className="flex items-center gap-1.5">
            <Search className="h-4 w-4 text-muted-foreground" />
            Search
          </Label>
          <Input
            id="radiology-filter-search"
            type="search"
            placeholder="Search by patient, UHID, phone or scan"
            value={filters.search}
            onChange={(event) => change({ search: event.target.value })}
            className="w-72"
          />
        </div>

        <div className="flex flex-col gap-1">
          <Label htmlFor="radiology-filter-category" className="flex items-center gap-1.5">
            <ScanLine className="h-4 w-4 text-muted-foreground" />
            Category
          </Label>
          <SearchableSelect
            id="radiology-filter-category"
            value={filters.categoryId ?? ''}
            onValueChange={(value) => change({ categoryId: value })}
            options={[{ value: '', label: 'All categories' }, ...categoryOptions]}
            placeholder="All categories"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by category"
            disabled={filters.categoryId === undefined}
            className="w-44"
          />
        </div>

        <div className="flex flex-col gap-1">
          <Label htmlFor="radiology-filter-consultant" className="flex items-center gap-1.5">
            <User className="h-4 w-4 text-muted-foreground" />
            Consultant
          </Label>
          <SearchableSelect
            id="radiology-filter-consultant"
            value={filters.consultantId}
            onValueChange={(value) => change({ consultantId: value })}
            options={consultantOptions}
            placeholder="All consultants"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by consultant"
            className="w-44"
          />
        </div>

        {isFetching && !isPending && <Loader2 className="mb-3 h-4 w-4 animate-spin text-muted-foreground" aria-label="Loading" />}
      </div>

      <div className="flex flex-col gap-2">
        <p className="text-sm font-medium text-foreground">Billed scans</p>

        {(isPending || filters.categoryId === undefined) && !isError && (
          <div className="flex items-center justify-center gap-2 py-16 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Loading…
          </div>
        )}

        {isError && (
          <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
            Failed to load billed scans.
          </p>
        )}

        {!isPending && !isError && data && data.items.length === 0 && (
          <Card className="border-dashed">
            <CardContent className="flex flex-col items-center gap-2 py-16 text-center">
              <ScanLine className="h-6 w-6 text-muted-foreground" />
              <p className="text-sm font-medium text-foreground">{isFiltered ? 'No scans match these filters.' : 'No scans billed yet.'}</p>
              {isFiltered && <p className="text-sm text-muted-foreground">Try another category or consultant, or clear the search.</p>}
            </CardContent>
          </Card>
        )}

        {!isPending && !isError && data && data.items.length > 0 && (
          <>
            <div className="overflow-hidden rounded-lg border border-border">
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
                    <tr>
                      <th className="px-3 py-2">Action</th>
                      <th className="px-3 py-2">Billing Status</th>
                      <th className="px-3 py-2">Patient</th>
                      <th className="min-w-[11rem] px-3 py-2">Scan</th>
                      <th className="px-3 py-2">Age / Gender</th>
                      <th className="px-3 py-2">UHID</th>
                      <th className="px-3 py-2">Phone</th>
                      <th className="min-w-[10rem] px-3 py-2">Consultant</th>
                      <th className="min-w-[8rem] px-3 py-2">Department</th>
                      <th className="px-3 py-2">Billed At</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {data.items.map((row, index) => (
                      <tr key={row.invoiceLineItemId} className={cn('hover:bg-accent/60', index % 2 === 1 && 'bg-muted/40')}>
                        <td className="px-3 py-2.5">
                          <Button size="sm" onClick={() => onSelect(toScanPatient(row))}>
                            Select
                          </Button>
                        </td>
                        <td className="whitespace-nowrap px-3 py-2.5">
                          <BillingStatusBadge status={row.billingStatus} />
                        </td>
                        <td className="whitespace-nowrap px-3 py-2.5">
                          <PatientNameLink patientId={row.patientId}>{patientDisplayName(row)}</PatientNameLink>
                        </td>
                        <td className="min-w-[11rem] px-3 py-2.5 text-foreground">{row.serviceName ?? '—'}</td>
                        <td className="whitespace-nowrap px-3 py-2.5 text-muted-foreground">
                          {row.patientAge != null ? `${row.patientAge} Yrs · ${row.patientGender ?? '—'}` : '—'}
                        </td>
                        <td className="whitespace-nowrap px-3 py-2.5 font-mono text-xs text-muted-foreground">{row.patientUhid}</td>
                        <td className="whitespace-nowrap px-3 py-2.5 text-muted-foreground">{row.patientPhone || '—'}</td>
                        <td className="min-w-[10rem] px-3 py-2.5 text-muted-foreground">{row.consultantName ?? '—'}</td>
                        <td className="min-w-[8rem] px-3 py-2.5 text-muted-foreground">{row.departmentName ?? '—'}</td>
                        <td className="whitespace-nowrap px-3 py-2.5 text-muted-foreground">{formatBilledAt(row.createdAt)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
            <Pagination meta={data.meta} onPageChange={onPageChange} />
          </>
        )}
      </div>
    </div>
  );
}
