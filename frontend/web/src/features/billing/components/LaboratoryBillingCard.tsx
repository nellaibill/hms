import type { DiagnosticPackage } from '@hms/shared';
import { FlaskConical, X } from 'lucide-react';
import { useEffect } from 'react';
import { Controller, useFieldArray, useFormContext, useWatch } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { SearchableSelect, type SearchableSelectOption } from '@/components/ui/searchable-select';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { primeDiagnosticPackageCache, useDiagnosticPackagesQuery, useDiagnosticServices, type BillingServiceOption } from '@/features/diagnostics';
import { Field } from '@/features/patients/components/FormSection';
import { isLaboratoryEntryActive } from '../billingActivity';
import { formatCurrency } from '../billingCalculations';
import type { ServiceConsultant } from '../billingCatalog';
import { emptyLaboratoryRow, type BillingFormValues } from '../billingValidation';
import { useAllActiveConsultants } from '../hooks/useAllActiveConsultants';
import { ChargeDisplay } from './ChargeDisplay';
import { CollapsibleCard } from './CollapsibleCard';

interface LaboratoryBillingCardProps {
  expanded: boolean;
  onToggle: () => void;
  hasError: boolean;
  /** The last consultant picked across Radiology/Laboratory/Procedure (see BillingStep's own
   * comment) — seeds a row's Consultant field the moment it's created, if it doesn't already
   * have one. */
  defaultConsultantId?: string;
  /** Reports a row's consultant the moment it's picked, so BillingStep can remember it for the
   * next row added in any of these three categories. */
  onConsultantSelected?: (consultantId: string) => void;
}

/**
 * ADR-220: the other lab tests (rows with a test picked) whose consultant differs from the first
 * test's — the ones "Apply this consultant to all lab tests" would change. Empty when the first
 * test has no consultant yet. The empty row at the end isn't a test, so it's never counted.
 */
function testsToAlign(rows: BillingFormValues['laboratory'] | undefined): number[] {
  const first = rows?.[0];
  if (!rows || !first?.itemId || !first.consultantId) return [];
  return rows.flatMap((row, index) => (index > 0 && row.itemId && row.consultantId !== first.consultantId ? [index] : []));
}

/** `svc:<id>` / `pkg:<id>` — disambiguates a single flat SearchableSelect's value into
 * itemType/itemId (parsed back out in LaboratoryBillingRow's onValueChange). */
function toOptionValue(itemType: 'service' | 'package', itemId: string): string {
  return `${itemType === 'package' ? 'pkg' : 'svc'}:${itemId}`;
}

function parseOptionValue(value: string): { itemType: 'service' | 'package'; itemId: string } | null {
  if (value.startsWith('svc:')) return { itemType: 'service', itemId: value.slice(4) };
  if (value.startsWith('pkg:')) return { itemType: 'package', itemId: value.slice(4) };
  return null;
}

function findPrice(services: BillingServiceOption[], packages: DiagnosticPackage[], itemType: 'service' | 'package', itemId: string): number {
  if (itemType === 'package') return packages.find((p) => p.id === itemId)?.totalPrice ?? 0;
  return services.find((s) => s.id === itemId)?.price ?? 0;
}

/**
 * Laboratory Billing's own card — no longer a thin wrapper around the shared ServiceBillingCard
 * (see ServiceBillingCard.tsx, still used by Radiology/Procedure): a row here can pick either a
 * DiagnosticService or a DiagnosticPackage from one flat SearchableSelect listing both (ADR-195:
 * tests first, then packages marked "(Package)"; no Individual/Packages switch)
 * (useDiagnosticServices('Laboratory') + useDiagnosticPackagesQuery({isActive:true})), values
 * prefixed svc:/pkg: to disambiguate on selection. Judgment call: the mockup's "Selected Items"
 * table (Item Type/Item Name/Details/Unit Price/Qty/Amount/Actions) is rendered here as this
 * card's own row list (matching every other billing category's row-based editing UI, e.g.
 * ServiceBillingRow) rather than a separate read-only summary table — BillingSummaryCard
 * already provides the cross-category summary, and a second table would just duplicate these
 * same rows with its own remove/edit affordances.
 */
export function LaboratoryBillingCard({ expanded, onToggle, hasError, defaultConsultantId, onConsultantSelected }: LaboratoryBillingCardProps) {
  const { control, getValues, setValue } = useFormContext<BillingFormValues>();
  const { fields, append, remove } = useFieldArray({ control, name: 'laboratory' });
  const rows = useWatch({ control, name: 'laboratory' });
  const { services, isLoading: isLoadingServices } = useDiagnosticServices('Laboratory');
  const packagesQuery = useDiagnosticPackagesQuery({ isActive: true, pageSize: 200, sort: 'name' });
  const packages = packagesQuery.data?.items ?? [];
  const { consultants } = useAllActiveConsultants();

  // Primes the diagnostics reference cache describeBillingItem reads from (see
  // referenceCache.ts) — useDiagnosticServices already primes the service half itself.
  useEffect(() => {
    if (packagesQuery.data?.items) primeDiagnosticPackageCache(packagesQuery.data.items);
  }, [packagesQuery.data]);

  const activeRows = (rows ?? []).filter(isLaboratoryEntryActive);
  const isActive = activeRows.length > 0;
  const categoryTotal = activeRows.reduce((sum, row) => sum + Math.max(row.quantity * row.charge - row.discount, 0), 0);

  // One list for both (ADR-195): the receptionist picks whatever the slip says without first
  // choosing between Individual and Packages. Tests come first in their own order, then the
  // packages, each marked "(Package)" so the two can be told apart (typing "package" lists them
  // all). Selection still tells the two apart by the svc:/pkg: value.
  const itemOptions: SearchableSelectOption[] = [
    ...services.map((service) => ({
      value: toOptionValue('service', service.id),
      label: `${service.name} — ${formatCurrency(service.price)}`,
      keywords: `${service.name} test`,
    })),
    ...packages.map((pkg) => ({
      value: toOptionValue('package', pkg.id),
      label: `${pkg.name} (Package) — ${formatCurrency(pkg.totalPrice)}`,
      keywords: `${pkg.name} package`,
    })),
  ];

  const isLoadingItems = isLoadingServices || packagesQuery.isPending;

  // ADR-220: a lab bill is nearly always for one doctor, so the first test's Consultant has a
  // link that puts its consultant on every lab test, instead of picking it again on each row.
  const labTestCount = (rows ?? []).filter((row) => row.itemId).length;
  const applyFirstConsultantToAll =
    testsToAlign(rows).length > 0
      ? () => {
          const current = getValues('laboratory');
          const consultantId = current[0]?.consultantId;
          if (!consultantId) return;
          for (const index of testsToAlign(current)) {
            setValue(`laboratory.${index}.consultantId`, consultantId, { shouldValidate: true });
          }
        }
      : undefined;

  return (
    <CollapsibleCard
      id="billing-laboratory"
      title="Laboratory Billing"
      description="Pathology and diagnostic lab tests (individually or as packages) for this visit."
      icon={<FlaskConical className="h-5 w-5" />}
      expanded={expanded}
      onToggle={onToggle}
      hasError={hasError}
      summary={
        !expanded && isActive ? (
          <span className="text-sm font-semibold text-foreground">
            {formatCurrency(categoryTotal)}
            {activeRows.length > 1 ? ` · ${activeRows.length} items` : ''}
          </span>
        ) : undefined
      }
      onAdd={() => append({ ...emptyLaboratoryRow })}
      addLabel="Add another laboratory test"
    >
      {fields.map((field, index) => (
        <LaboratoryBillingRow
          key={field.id}
          index={index}
          itemOptions={itemOptions}
          services={services}
          packages={packages}
          consultants={consultants}
          // The empty row at the end is only there to pick the next test into, so it has no X.
          showRemove={fields.length > 1 && !(index === fields.length - 1 && !rows?.[index]?.itemId)}
          onRemove={() => remove(index)}
          // Picking a test or package in the last row adds an empty row under it, so the next
          // test can be picked without pressing "Add another laboratory test" first. An empty
          // row is left off the bill and skipped by validation (isLaboratoryEntryActive).
          onItemPicked={() => {
            if (index === fields.length - 1) append({ ...emptyLaboratoryRow }, { shouldFocus: false });
          }}
          isLast={index === fields.length - 1}
          isLoadingItems={isLoadingItems}
          defaultConsultantId={defaultConsultantId}
          onConsultantSelected={onConsultantSelected}
          onApplyConsultantToAll={index === 0 ? applyFirstConsultantToAll : undefined}
          labTestCount={labTestCount}
        />
      ))}
    </CollapsibleCard>
  );
}

interface LaboratoryBillingRowProps {
  index: number;
  itemOptions: SearchableSelectOption[];
  services: BillingServiceOption[];
  packages: DiagnosticPackage[];
  consultants: ServiceConsultant[];
  showRemove: boolean;
  onRemove: () => void;
  /** Called after a test or package is picked in this row. */
  onItemPicked: () => void;
  isLast: boolean;
  isLoadingItems: boolean;
  defaultConsultantId?: string;
  onConsultantSelected?: (consultantId: string) => void;
  /** ADR-220: set on the first test only, while another test has a different (or no)
   * consultant — shows the "Apply this consultant to all lab tests" link under its Consultant. */
  onApplyConsultantToAll?: () => void;
  labTestCount: number;
}

function LaboratoryBillingRow({
  index,
  itemOptions,
  services,
  packages,
  consultants,
  showRemove,
  onRemove,
  onItemPicked,
  isLast,
  isLoadingItems,
  defaultConsultantId,
  onConsultantSelected,
  onApplyConsultantToAll,
  labTestCount,
}: LaboratoryBillingRowProps) {
  const {
    control,
    setValue,
    watch,
    getValues,
    formState: { errors },
  } = useFormContext<BillingFormValues>();
  const basePath = `laboratory.${index}` as const;

  const itemType = watch(`${basePath}.itemType`);
  const itemId = watch(`${basePath}.itemId`);
  const discount = watch(`${basePath}.discount`);
  const charge = watch(`${basePath}.charge`);
  const quantity = watch(`${basePath}.quantity`);

  useEffect(() => {
    setValue(`${basePath}.charge`, findPrice(services, packages, itemType, itemId), { shouldValidate: true });
    // `services`/`packages`/`basePath` are stable per row instance — only the selected item should recompute the price.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [itemType, itemId, services, packages, setValue]);

  useEffect(() => {
    // Fills this row's Consultant once a test or package is chosen — see ServiceBillingCard's
    // identical effect (Radiology/Procedure) for why it waits for a selection; Laboratory has its
    // own row component but shares the same remembered-consultant behavior.
    if (itemId && defaultConsultantId && !getValues(`${basePath}.consultantId`)) {
      setValue(`${basePath}.consultantId`, defaultConsultantId, { shouldValidate: true });
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [itemId]);

  const rowErrors = errors.laboratory?.[index];
  const amount = Math.max(quantity * charge - discount, 0);

  return (
    <div className={showRemove || !isLast ? 'flex flex-col gap-4 border-b border-dashed border-border pb-4' : 'flex flex-col gap-4'}>
      <div className="flex flex-wrap items-start gap-3">
        <Field
          label="Test Name / Package Name"
          htmlFor={`${basePath}-item`}
          error={rowErrors?.itemId?.message}
          className="flex min-w-[240px] flex-1 flex-col gap-1"
        >
          <Controller
            name={`${basePath}.itemId`}
            control={control}
            render={({ field }) => (
              <SearchableSelect
                id={`${basePath}-item`}
                ariaLabel="Laboratory item"
                value={field.value ? toOptionValue(itemType, field.value) : ''}
                onValueChange={(value) => {
                  const parsed = parseOptionValue(value);
                  if (!parsed) return;
                  setValue(`${basePath}.itemType`, parsed.itemType);
                  field.onChange(parsed.itemId);
                  onItemPicked();
                }}
                options={itemOptions}
                placeholder={isLoadingItems ? 'Loading items…' : 'Select a test or package'}
                searchPlaceholder="Search tests and packages…"
                disabled={isLoadingItems}
              />
            )}
          />
        </Field>

        <Field
          label="Consultant"
          htmlFor={`${basePath}-consultant`}
          error={rowErrors?.consultantId?.message}
          className="flex min-w-[200px] flex-1 flex-col gap-1"
        >
          <Controller
            name={`${basePath}.consultantId`}
            control={control}
            render={({ field }) => (
              <Select
                value={field.value || undefined}
                onValueChange={(value) => {
                  field.onChange(value);
                  onConsultantSelected?.(value);
                }}
              >
                <SelectTrigger id={`${basePath}-consultant`} aria-label="Consultant">
                  <SelectValue placeholder="Select consultant" />
                </SelectTrigger>
                <SelectContent>
                  {consultants.map((c) => (
                    <SelectItem key={c.id} value={c.id}>
                      {c.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          />
          {onApplyConsultantToAll && (
            <button
              type="button"
              onClick={onApplyConsultantToAll}
              className="self-start text-xs font-medium text-link underline-offset-4 hover:underline"
            >
              Apply this consultant to all {labTestCount} lab tests
            </button>
          )}
        </Field>

        <ChargeDisplay id={`${basePath}-amount`} amount={amount} label="Amount" />

        {showRemove && (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            aria-label="Remove this item"
            className="mt-6 shrink-0"
            onClick={onRemove}
          >
            <X className="h-4 w-4" />
          </Button>
        )}
      </div>
    </div>
  );
}

