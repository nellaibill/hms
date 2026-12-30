import { RotateCcw, Search } from 'lucide-react';
import { ConsultantSelect } from '@/components/ConsultantSelect';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { humanize } from '@/features/patients/humanize';
import { LAB_PAYMENT_LABELS } from '../labPayment';
import { LAB_RESULT_ENTRY_ONLY } from '../resultEntryMode';
import { LAB_ORDER_PRIORITIES, LAB_ORDER_STATUSES, LAB_PAYMENT_STATUSES, type LabOrderPriority, type LabOrderStatus, type LabPaymentStatus } from '../types';

export interface LabWorklistFilterValues {
  search: string;
  status: LabOrderStatus | undefined;
  priority: LabOrderPriority | undefined;
  dateFrom: string;
  dateTo: string;
  /** ADR-219: the lab list's consultant, payment and results filters. */
  consultantId: string | undefined;
  paymentStatus: LabPaymentStatus | undefined;
  resultsEntered: boolean | undefined;
}

interface LabWorklistFiltersProps {
  filters: LabWorklistFilterValues;
  onChange: (filters: LabWorklistFilterValues) => void;
  /** Puts every filter back to how the list opens. */
  onReset?: () => void;
}

const ALL = 'all';

/** The lab list's filter toolbar — a (page-level debounced) search, consultant, payment,
 * results (or, in the full workflow, status and priority) and a date range, mirroring
 * StockLedgerToolbar's layout shape. */
export function LabWorklistFilters({ filters, onChange, onReset }: LabWorklistFiltersProps) {
  return (
    <div className="flex flex-wrap items-end gap-3 rounded-lg border border-border bg-card p-4 shadow-soft-md">
      <div className="flex flex-col gap-1">
        <Label htmlFor="worklist-search">Search</Label>
        <div className="relative w-64">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            id="worklist-search"
            type="search"
            placeholder="Lab no., patient name, or UHID…"
            value={filters.search}
            onChange={(event) => onChange({ ...filters, search: event.target.value })}
            className="pl-9"
          />
        </div>
      </div>

      <div className="flex w-60 flex-col gap-1">
        <Label htmlFor="worklist-consultant">Consultant</Label>
        <ConsultantSelect
          id="worklist-consultant"
          value={filters.consultantId ?? ''}
          onValueChange={(value) => onChange({ ...filters, consultantId: value || undefined })}
          departmentId={undefined}
          allOptionLabel="All consultants"
          ariaLabel="Filter by consultant"
        />
      </div>

      <div className="flex flex-col gap-1">
        <Label htmlFor="worklist-payment">Payment</Label>
        <Select
          value={filters.paymentStatus ?? ALL}
          onValueChange={(value) => onChange({ ...filters, paymentStatus: value === ALL ? undefined : (value as LabPaymentStatus) })}
        >
          <SelectTrigger id="worklist-payment" className="w-40" aria-label="Filter by payment">
            <SelectValue placeholder="All payments" />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value={ALL}>All payments</SelectItem>
            {LAB_PAYMENT_STATUSES.map((status) => (
              <SelectItem key={status} value={status}>
                {LAB_PAYMENT_LABELS[status].label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </div>

      {LAB_RESULT_ENTRY_ONLY && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="worklist-results">Results</Label>
          <Select
            value={filters.resultsEntered === undefined ? ALL : filters.resultsEntered ? 'entered' : 'pending'}
            onValueChange={(value) => onChange({ ...filters, resultsEntered: value === ALL ? undefined : value === 'entered' })}
          >
            <SelectTrigger id="worklist-results" className="w-40" aria-label="Filter by results">
              <SelectValue placeholder="All results" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value={ALL}>All results</SelectItem>
              <SelectItem value="pending">To enter</SelectItem>
              <SelectItem value="entered">All entered</SelectItem>
            </SelectContent>
          </Select>
        </div>
      )}

      {/* The full workflow's statuses and priorities mean nothing in the result-entry-only flow (ADR-207). */}
      {!LAB_RESULT_ENTRY_ONLY && (
        <>
          <div className="flex flex-col gap-1">
            <Label htmlFor="worklist-status">Status</Label>
            <Select
              value={filters.status ?? ALL}
              onValueChange={(value) => onChange({ ...filters, status: value === ALL ? undefined : (value as LabOrderStatus) })}
            >
              <SelectTrigger id="worklist-status" className="w-48" aria-label="Filter by status">
                <SelectValue placeholder="All statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={ALL}>All statuses</SelectItem>
                {LAB_ORDER_STATUSES.map((status) => (
                  <SelectItem key={status} value={status}>
                    {humanize(status)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="flex flex-col gap-1">
            <Label htmlFor="worklist-priority">Priority</Label>
            <Select
              value={filters.priority ?? ALL}
              onValueChange={(value) => onChange({ ...filters, priority: value === ALL ? undefined : (value as LabOrderPriority) })}
            >
              <SelectTrigger id="worklist-priority" className="w-36" aria-label="Filter by priority">
                <SelectValue placeholder="All priorities" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={ALL}>All priorities</SelectItem>
                {LAB_ORDER_PRIORITIES.map((priority) => (
                  <SelectItem key={priority} value={priority}>
                    {priority}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        </>
      )}

      <div className="flex flex-col gap-1">
        <Label htmlFor="worklist-from">From</Label>
        <Input
          id="worklist-from"
          type="date"
          value={filters.dateFrom}
          max={filters.dateTo || undefined}
          onChange={(event) => onChange({ ...filters, dateFrom: event.target.value })}
          className="w-40"
        />
      </div>

      <div className="flex flex-col gap-1">
        <Label htmlFor="worklist-to">To</Label>
        <Input
          id="worklist-to"
          type="date"
          value={filters.dateTo}
          min={filters.dateFrom || undefined}
          onChange={(event) => onChange({ ...filters, dateTo: event.target.value })}
          className="w-40"
        />
      </div>

      {onReset && (
        <Button type="button" variant="outline" className="gap-1.5" onClick={onReset}>
          <RotateCcw className="h-3.5 w-3.5" />
          Clear
        </Button>
      )}
    </div>
  );
}
