import type { ReactNode } from 'react';
import { Building2, CalendarRange, Layers, RotateCcw, Search, User } from 'lucide-react';
import { BILLING_TYPES, type BillingItem } from '@/features/billing';
import { getDisplayLabel, getMasterConfig, useMasterOptionsQuery, type MasterRecord } from '@/features/masters';
import { Button } from '@/components/ui/button';
import { DateInput } from '@/components/ui/date-input';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { SearchableSelect, type SearchableSelectOption } from '@/components/ui/searchable-select';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import type { ProfitReportFilterState } from '../profitReport';
import type { ReportDateRange } from '../types';

const ALL_VALUE = '__all__';

/** A master list as SearchableSelect options, led by the "All …" choice (value ''), which the
 * bar maps back to an unset filter. The record's code is matched as well as its label, so a
 * department can be found by "GASTRO" as well as by its name. */
function masterFilterOptions(entityKey: 'department' | 'consultant', records: MasterRecord[] | undefined, allLabel: string): SearchableSelectOption[] {
  const config = getMasterConfig(entityKey);
  const codeField = config?.codeField;
  return [
    { value: '', label: allLabel },
    ...(records ?? []).map((record) => {
      const code = codeField ? record[codeField] : undefined;
      return {
        value: record.id,
        label: config ? getDisplayLabel(config, record) : record.id,
        keywords: typeof code === 'string' ? code : undefined,
      };
    }),
  ];
}

/** The two BillingItem.billingType values with no dedicated billing-wizard card (see
 * BillingItem's own doc comment) — generated server-side only, still real line items a report
 * should be able to isolate. */
const SERVER_ONLY_BILLING_TYPES = ['Pharmacy', 'InpatientCharge'] as const;

const BILLING_TYPE_LABELS: Record<BillingItem['billingType'], string> = {
  Consultation: 'Consultation',
  Radiology: 'Radiology',
  Laboratory: 'Laboratory',
  Procedure: 'Procedure',
  Injection: 'Injection',
  File: 'File',
  Pharmacy: 'Pharmacy',
  InpatientCharge: 'Inpatient Charge',
};

interface ReportFilterBarProps {
  range: ReportDateRange;
  filters: ProfitReportFilterState;
  onRangeChange: (range: ReportDateRange) => void;
  onFiltersChange: (filters: ProfitReportFilterState) => void;
  onReset: () => void;
  /** Hide the Billing Type dropdown on a report already fixed to one type (Laboratory,
   * Radiology, Consultant) — showing a filter with no real effect just invites confusion.
   * Defaults to shown (OP Report, which mixes every type). */
  showBillingType?: boolean;
  /** Hide the Consultant dropdown on a report that's already organized by consultant
   * (Consultant Profit Report) — filtering a "one row per consultant" table down to one
   * consultant has no real use there. Defaults to shown. */
  showConsultant?: boolean;
  /** Hide the Department dropdown on a report whose rows carry no department attribution at
   * all (Income & Expense — Income is invoice-level with no per-department breakdown, Expenses
   * are hospital-wide entries with no department concept yet). Defaults to shown. */
  showDepartment?: boolean;
  /** Rendered after Reset, in the same row — each page supplies its own export control
   * (or omits this entirely, like Consultant Profit Report, which has none yet) rather than this
   * shared bar owning export behavior itself. */
  exportSlot?: ReactNode;
  /** Overrides the Search field's placeholder — the default assumes a line-item profit report
   * (service/package/patient/invoice); a report with a different row shape (e.g. Income &
   * Expense) should describe what it actually searches instead. */
  searchPlaceholder?: string;
}

/**
 * Every Finance report's shared one-card filter bar — Date Range + free-text Search always,
 * Billing Type/Department/Consultant dropdowns as each report needs (see showBillingType/
 * showConsultant; Department and Consultant can be searched by typing — ADR-185), Reset (and each page's own export control) grouped at the end of the same
 * row. Live — there is no Search button: every change is handed straight to the page, whose
 * useReportFilters reloads the report for it and remembers it for the rest of the browser
 * session (see that hook's own doc comment). "Reset" clears every field back to the defaults
 * and re-shows the default-range report.
 */
export function ReportFilterBar({
  range,
  filters,
  onRangeChange,
  onFiltersChange,
  onReset,
  showBillingType = true,
  showConsultant = true,
  showDepartment = true,
  exportSlot,
  searchPlaceholder = 'Search by service, package, patient or invoice…',
}: ReportFilterBarProps) {
  const { data: departments } = useMasterOptionsQuery('department');
  const { data: consultants } = useMasterOptionsQuery('consultant');
  const departmentOptions = masterFilterOptions('department', departments, 'All departments');
  const consultantOptions = masterFilterOptions('consultant', consultants, 'All consultants');

  return (
    <div className="flex flex-wrap items-end gap-4 rounded-lg border border-border bg-card p-4 shadow-soft-md">
      <div className="flex flex-col gap-1">
        <Label className="flex items-center gap-1.5">
          <CalendarRange className="h-4 w-4 text-muted-foreground" />
          Date Range
        </Label>
        <div className="flex items-end gap-2">
          <div className="flex flex-col gap-1">
            <span className="text-xs text-muted-foreground">From</span>
            <DateInput
              aria-label="From"
              value={range.from}
              max={range.to}
              onChange={(e) => onRangeChange({ ...range, from: e.target.value })}
              className="w-40"
            />
          </div>
          <div className="flex flex-col gap-1">
            <span className="text-xs text-muted-foreground">To</span>
            <DateInput
              aria-label="To"
              value={range.to}
              min={range.from}
              onChange={(e) => onRangeChange({ ...range, to: e.target.value })}
              className="w-40"
            />
          </div>
        </div>
      </div>

      <div className="hidden h-14 w-px bg-border sm:block" />

      <div className="flex flex-col gap-1">
        <Label htmlFor="report-filter-search" className="flex items-center gap-1.5">
          <Search className="h-4 w-4 text-muted-foreground" />
          Search
        </Label>
        <Input
          id="report-filter-search"
          type="search"
          placeholder={searchPlaceholder}
          value={filters.search ?? ''}
          onChange={(event) => onFiltersChange({ ...filters, search: event.target.value || undefined })}
          className="w-64"
        />
      </div>

      {showBillingType && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-billing-type" className="flex items-center gap-1.5">
            <Layers className="h-4 w-4 text-muted-foreground" />
            Billing Type
          </Label>
          <Select
            value={filters.billingType ?? ALL_VALUE}
            onValueChange={(value) => onFiltersChange({ ...filters, billingType: value === ALL_VALUE ? undefined : (value as BillingItem['billingType']) })}
          >
            <SelectTrigger id="report-filter-billing-type" className="w-40" aria-label="Filter by billing type">
              <SelectValue placeholder="All types" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value={ALL_VALUE}>All types</SelectItem>
              {[...BILLING_TYPES, ...SERVER_ONLY_BILLING_TYPES].map((type) => (
                <SelectItem key={type} value={type}>
                  {BILLING_TYPE_LABELS[type]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
      )}

      {showDepartment && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-department" className="flex items-center gap-1.5">
            <Building2 className="h-4 w-4 text-muted-foreground" />
            Department
          </Label>
          <SearchableSelect
            id="report-filter-department"
            value={filters.departmentId ?? ''}
            onValueChange={(value) => onFiltersChange({ ...filters, departmentId: value || undefined })}
            options={departmentOptions}
            placeholder="All departments"
            searchPlaceholder="Search by name or code…"
            ariaLabel="Filter by department"
            className="w-44"
          />
        </div>
      )}

      {showConsultant && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-consultant" className="flex items-center gap-1.5">
            <User className="h-4 w-4 text-muted-foreground" />
            Consultant
          </Label>
          <SearchableSelect
            id="report-filter-consultant"
            value={filters.consultantId ?? ''}
            onValueChange={(value) => onFiltersChange({ ...filters, consultantId: value || undefined })}
            options={consultantOptions}
            placeholder="All consultants"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by consultant"
            className="w-44"
          />
        </div>
      )}

      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" className="gap-1.5" onClick={onReset}>
          <RotateCcw className="h-4 w-4" />
          Reset
        </Button>
        {exportSlot}
      </div>
    </div>
  );
}
