import type { ReactNode } from 'react';
import { Building2, CalendarRange, ChevronDown, FlaskConical, Layers, ListFilter, RotateCcw, ScanLine, Search, User } from 'lucide-react';
import { getDisplayLabel, getMasterConfig, useMasterOptionsQuery, type MasterRecord } from '@/features/masters';
import { Button } from '@/components/ui/button';
import { DateInput } from '@/components/ui/date-input';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { SearchableSelect, type SearchableSelectOption } from '@/components/ui/searchable-select';
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { cn } from '@/lib/utils';
import {
  billingTypeFilterLabel,
  normalizeBillingTypes,
  REPORT_BILLING_TYPES,
  type ProfitReportFilterState,
  type ReportBillingType,
} from '../profitReport';
import type { ReportDateRange } from '../types';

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

/** What the Billing Type button says: "All types", the one type picked, or the first one and
 * how many more ("Consultation +2"); every picked type is in its tooltip. */
function billingTypesButtonText(picked: readonly ReportBillingType[] | undefined): string {
  if (!picked?.length) return 'All types';
  const first = billingTypeFilterLabel(picked[0]);
  return picked.length === 1 ? first : `${first} +${picked.length - 1}`;
}

/**
 * The Billing Type filter (ADR-194): tick any number of types and the report lists lines of any
 * of them; "All types" clears the ticks. The menu stays open while ticking, so several types can
 * be picked in one go. Picks are kept in the menu's own order, so a heading always names them the
 * same way however they were ticked.
 */
function BillingTypeMultiSelect({ value, onChange }: { value: ReportBillingType[] | undefined; onChange: (next: ReportBillingType[] | undefined) => void }) {
  const picked = value ?? [];
  const label = billingTypesButtonText(value);
  function toggle(type: ReportBillingType, checked: boolean) {
    onChange(normalizeBillingTypes(checked ? [...picked, type] : picked.filter((p) => p !== type)));
  }

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        id="report-filter-billing-type"
        aria-label="Filter by billing type"
        title={picked.length > 1 ? picked.map(billingTypeFilterLabel).join(', ') : undefined}
        className="flex h-10 w-44 items-center justify-between gap-2 rounded-md border border-input bg-background px-3 py-2 text-sm shadow-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2"
      >
        <span className={cn('truncate text-left', !picked.length && 'text-muted-foreground')}>{label}</span>
        <ChevronDown className="h-4 w-4 shrink-0 opacity-60" />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="w-[--radix-dropdown-menu-trigger-width] min-w-[11rem]">
        <DropdownMenuCheckboxItem checked={!picked.length} onCheckedChange={() => onChange(undefined)} onSelect={(event) => event.preventDefault()}>
          All types
        </DropdownMenuCheckboxItem>
        <DropdownMenuSeparator />
        {REPORT_BILLING_TYPES.map((type) => (
          <DropdownMenuCheckboxItem
            key={type}
            checked={picked.includes(type)}
            onCheckedChange={(checked) => toggle(type, checked === true)}
            onSelect={(event) => event.preventDefault()}
          >
            {billingTypeFilterLabel(type)}
          </DropdownMenuCheckboxItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

interface ReportFilterBarProps {
  range: ReportDateRange;
  filters: ProfitReportFilterState;
  onRangeChange: (range: ReportDateRange) => void;
  onFiltersChange: (filters: ProfitReportFilterState) => void;
  onReset: () => void;
  /** Hide the Billing Type filter on a report already fixed to one type (Laboratory,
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
  /** The Radiology OP Report's Category dropdown (ADR-200): Digital X-ray, Cardiology,
   * Ultrasound… as `{ value: categoryId, label: name }`, led by the bar's own "All categories".
   * Left out when not given. */
  scanCategoryOptions?: SearchableSelectOption[];
  /** The Service dropdown of the Consultation OP Report (ADR-242: Regular, Priority…) and the
   * File OP Report (ADR-259: General Blue File, ANC File…) as `{ value: name, label: name }`, led
   * by the bar's own "All services". Left out when not given. */
  serviceOptions?: SearchableSelectOption[];
  /** Lab Collection's Lab dropdown (ADR-286): our own lab and every outside lab, led by the bar's
   * own "All labs". Left out when not given. */
  labOptions?: SearchableSelectOption[];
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
 * Billing Type (several can be ticked, ADR-194)/Department/Consultant dropdowns as each report needs (see showBillingType/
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
  scanCategoryOptions,
  serviceOptions,
  labOptions,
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

      {serviceOptions && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-service" className="flex items-center gap-1.5">
            <ListFilter className="h-4 w-4 text-muted-foreground" />
            Service
          </Label>
          <SearchableSelect
            id="report-filter-service"
            value={filters.serviceLabel ?? ''}
            onValueChange={(value) => onFiltersChange({ ...filters, serviceLabel: value || undefined })}
            options={[{ value: '', label: 'All services' }, ...serviceOptions]}
            placeholder="All services"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by service"
            className="w-44"
          />
        </div>
      )}

      {showBillingType && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-billing-type" className="flex items-center gap-1.5">
            <Layers className="h-4 w-4 text-muted-foreground" />
            Billing Type
          </Label>
          <BillingTypeMultiSelect value={filters.billingTypes} onChange={(billingTypes) => onFiltersChange({ ...filters, billingTypes })} />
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

      {scanCategoryOptions && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-scan-category" className="flex items-center gap-1.5">
            <ScanLine className="h-4 w-4 text-muted-foreground" />
            Category
          </Label>
          <SearchableSelect
            id="report-filter-scan-category"
            value={filters.scanCategoryId ?? ''}
            onValueChange={(value) => onFiltersChange({ ...filters, scanCategoryId: value || undefined })}
            options={[{ value: '', label: 'All categories' }, ...scanCategoryOptions]}
            placeholder="All categories"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by category"
            className="w-44"
          />
        </div>
      )}

      {labOptions && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="report-filter-lab" className="flex items-center gap-1.5">
            <FlaskConical className="h-4 w-4 text-muted-foreground" />
            Lab
          </Label>
          <SearchableSelect
            id="report-filter-lab"
            value={filters.labKey ?? ''}
            onValueChange={(value) => onFiltersChange({ ...filters, labKey: value || undefined })}
            options={[{ value: '', label: 'All labs' }, ...labOptions]}
            placeholder="All labs"
            searchPlaceholder="Search by name…"
            ariaLabel="Filter by lab"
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
