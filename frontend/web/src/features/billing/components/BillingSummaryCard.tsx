import { BadgePercent, Plus, Receipt, ShieldCheck, TriangleAlert, X } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Controller, useFieldArray, useFormContext } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Separator } from '@/components/ui/separator';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { Field } from '@/features/patients/components/FormSection';
import { useMasterOptionsQuery } from '@/features/masters';
import {
  describeBillingItem,
  formatCurrency,
  isFormDiscountStale,
  quantitySuffix,
  summarizeBilling,
  toBillingItems,
  toDiscountableLines,
  toUndiscountedBillingItems,
} from '../billingCalculations';
import { describeDiscountApprovers, describeDiscountEntry, linesSignature } from '../billingDiscount';
import { useBillingApprovalRules } from '../hooks/useBillingSettings';
import { emptyPaymentSplit, type BillingFormValues } from '../billingValidation';
import { PAYMENT_METHODS, PAYMENT_METHOD_LABELS } from '../types';
import { DiscountDialog, type DiscountDialogResult } from './DiscountDialog';

/**
 * Recomputed live from the four category cards, plus a whole-bill "Collect Payment" block
 * (Amount Received / Payment Mode / Reference No.) — a visit is settled in a single
 * transaction at the counter, not per category, so this is one shared block rather than four
 * separate per-card controls. Sticky on large screens so it stays in view while a long bill is
 * being built up.
 *
 * Payment is mandatory: a single row's Amount auto-fills to Net Payable the moment there's
 * something to bill (still editable, e.g. to split across methods), and the form schema
 * (billingValidation.ts) rejects a save unless every row has a method and the rows add up to
 * exactly Net Payable — there's no "save as Pending, collect later" path from this screen, and
 * no row may ever be entered above Net Payable (capped both here in the input and in the schema
 * — there's no "tender more than the bill, get change back" flow). "Add another payment method"
 * splits the bill across more than one method (e.g. ₹500 UPI + ₹200 Cash against a ₹700 bill).
 *
 * Lines itemize by service (not just "Laboratory (2)") — reuses describeBillingItem, the
 * same resolver InvoiceDetailCard and the patient detail Billing section use, so a service
 * name reads identically everywhere it's shown.
 *
 * "Add discount" (ADR-109) sits above Collect Payment: it opens DiscountDialog to enter a ₹
 * discount per line (or one whole-bill amount split across them) and a reason. A Super Admin's
 * discount comes straight off Net Payable; anyone else's needs approval (ADR-111: the consultant
 * for their consultation fee, the Super Admin for the rest), so Collect
 * Payment is replaced by a note and the save action becomes "Send for Approval" — the bill is
 * saved unpaid and paid from its invoice page once the discount is decided. Settings → Billing
 * Approvals (ADR-136) can hide "Add discount" altogether, or switch the approval off so
 * everyone's discount comes straight off Net Payable like a Super Admin's.
 *
 * The save action itself (onSave/isSaving/saveError) also renders here, inside this sticky
 * card, rather than below the four billing category cards — this card's height doesn't change
 * when a category expands, so an action anchored here stays put instead of jumping down the
 * page every time a section opens. Optional: InvoiceCreatePage is the only caller that wires
 * these up today (BillingStep's own doc comment has the details); omitting onSave renders the
 * summary with no save action at all.
 */
interface BillingSummaryCardProps {
  onSave?: () => void;
  isSaving?: boolean;
  saveError?: string | null;
  saveErrorDetails?: string[];
}

export function BillingSummaryCard({ onSave, isSaving, saveError, saveErrorDetails }: BillingSummaryCardProps) {
  const {
    watch,
    control,
    setValue,
    clearErrors,
    formState: { errors },
  } = useFormContext<BillingFormValues>();
  const values = watch();
  const { discountsDisabled, discountAppliesAtOnce } = useBillingApprovalRules();
  const [isDiscountOpen, setIsDiscountOpen] = useState(false);
  // Primes the Masters reference cache describeBillingItem reads from below, so Consultation
  // line items resolve to real department/consultant/type names — Consultation Billing uses
  // the dedicated department/consultant/consultationType typed API clients (via
  // DepartmentSelect/ConsultantSelect/ConsultationTypeSelect), which don't share the generic
  // Masters engine's cache the way useMasterOptionsQuery does.
  useMasterOptionsQuery('department');
  useMasterOptionsQuery('consultant');
  useMasterOptionsQuery('consultationType');
  // Radiology/Laboratory now read the new typed DiagnosticService/DiagnosticPackage catalogs
  // (see billingCalculations.ts's describeBillingItem) — these prime that cache the same way.
  useDiagnosticServices('Radiology');
  useDiagnosticServices('Laboratory');
  usePrimeDiagnosticPackageCache();
  const summary = summarizeBilling(values);
  const items = toBillingItems(values);
  const undiscountedItems = toUndiscountedBillingItems(values);
  const discount = values.discount;
  const discountStale = isFormDiscountStale(values);
  // Payment is collected here unless a discount is waiting for approval (a stale one counts as
  // not applied — it has to be redone before the bill can be saved at all).
  const awaitingApproval = Boolean(discount?.needsApproval) && !discountStale;
  // A bill that comes to ₹0 (a free consultation, a 100% discount) has nothing to collect — it's
  // saved as paid with no payment rows (apiBillingRepository's toCreateRequest).
  const nothingToCollect = items.length > 0 && !awaitingApproval && summary.netTotal <= 0;

  function handleApplyDiscount(result: DiscountDialogResult) {
    setValue(
      'discount',
      {
        type: result.type,
        value: result.value,
        reason: result.reason,
        allocations: result.allocations,
        signature: linesSignature(toDiscountableLines(undiscountedItems)),
        needsApproval: !discountAppliesAtOnce,
      },
      { shouldDirty: true },
    );
    if (!discountAppliesAtOnce) clearErrors('payments');
    setIsDiscountOpen(false);
  }

  function handleRemoveDiscount() {
    setValue('discount', null, { shouldDirty: true });
    setIsDiscountOpen(false);
  }
  const { fields: paymentFields, append: appendPayment, remove: removePayment } = useFieldArray({ control, name: 'payments' });
  const totalTendered = values.payments.reduce((sum, row) => sum + row.amount, 0);

  // Payment is mandatory before this invoice can be saved (the patient isn't sent through to
  // the consultant until billing is settled at the counter), so a single row's Amount defaults
  // to the exact Net Payable as soon as there's something to bill — staff only need to type
  // over it for a cash-tendered amount that differs (to compute change), not to enter the
  // number from scratch every time. Stops re-asserting itself the moment any row is touched —
  // including splitting into a second row, since "auto equals the total" no longer makes sense
  // once the counter is manually dividing it up — so it never fights typing.
  const paymentsManuallyEditedRef = useRef(false);
  // Cash handed over at the counter, only to work out the change to give back — never saved
  // (the bill records what it cost). Shown for a single cash payment (25 Nov staging test: no
  // change was shown when ₹500 was taken for a ₹400 bill).
  const [cashReceived, setCashReceived] = useState('');
  const isSingleCash = paymentFields.length === 1 && values.payments[0]?.method === 'Cash';
  const cashReceivedValue = Number(cashReceived);
  const changeDue = isSingleCash && cashReceived !== '' && !Number.isNaN(cashReceivedValue) ? cashReceivedValue - summary.netTotal : null;
  useEffect(() => {
    if (!paymentsManuallyEditedRef.current && paymentFields.length === 1) {
      setValue('payments.0.amount', summary.netTotal, { shouldValidate: true });
    }
  }, [summary.netTotal, setValue, paymentFields.length]);

  return (
    <Card className="lg:sticky lg:top-20">
      <CardHeader className="flex-row items-center gap-3 space-y-0">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-md bg-accent text-accent-foreground">
          <Receipt className="h-5 w-5" />
        </span>
        <div className="flex flex-col gap-1">
          <CardTitle className="text-lg">Billing Summary</CardTitle>
          <CardDescription>Updates automatically as billing items change.</CardDescription>
        </div>
      </CardHeader>
      <CardContent className="flex flex-col gap-3 pt-0">
        {items.length === 0 ? (
          <p className="text-sm text-muted-foreground">No billing items added yet.</p>
        ) : (
          <div className="flex flex-col gap-2 text-sm">
            {items.map((item) => {
              const { serviceLabel } = describeBillingItem(item);
              return (
                <div key={item.id} className="flex items-center justify-between gap-3">
                  <span className="text-muted-foreground">
                    {item.billingType} — {serviceLabel}
                    {quantitySuffix(item)}
                  </span>
                  <span className="flex shrink-0 flex-col items-end">
                    <span className="font-medium text-foreground">{formatCurrency(item.quantity * item.unitPrice)}</span>
                    {item.discount > 0 && <span className="text-xs text-destructive">− {formatCurrency(item.discount)}</span>}
                  </span>
                </div>
              );
            })}
          </div>
        )}

        <Separator />

        <div className="flex flex-col gap-1.5 text-sm">
          {summary.lines
            .filter((line) => line.active)
            .map((line) => (
              <div key={line.billingType} className="flex items-center justify-between gap-3">
                <span className="text-muted-foreground">{line.label} Total</span>
                <span className="font-medium text-foreground">{formatCurrency(line.net)}</span>
              </div>
            ))}
          <div className="mt-1 flex items-center justify-between gap-3 border-t border-border pt-2">
            <span className="text-muted-foreground">Gross total</span>
            <span className="font-medium text-foreground">{formatCurrency(summary.grossTotal)}</span>
          </div>
          <div className="flex items-center justify-between gap-3">
            <span className="text-muted-foreground">Discount{awaitingApproval ? ' (awaiting approval)' : ''}</span>
            <span className="font-medium text-destructive">
              {summary.discountTotal > 0 ? `- ${formatCurrency(summary.discountTotal)}` : formatCurrency(0)}
            </span>
          </div>
          <div className="mt-1 flex items-center justify-between gap-3 border-t border-border pt-2">
            <span className="text-base font-semibold text-foreground">Net Payable{awaitingApproval ? ' after approval' : ''}</span>
            <span className="text-base font-bold text-primary">{formatCurrency(summary.netTotal)}</span>
          </div>
        </div>

        {/* A discount already on the form stays visible even if discounts were just switched off,
            so it can be removed — the API refuses it on save. */}
        {(discount || (items.length > 0 && !discountsDisabled)) && (
          <>
            <Separator />
            <div className="flex flex-col gap-2">
              {discount ? (
                <div
                  className={
                    discountStale
                      ? 'flex flex-col gap-2 rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm'
                      : 'flex flex-col gap-2 rounded-md border border-border bg-muted/30 px-3 py-2 text-sm'
                  }
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="flex min-w-0 flex-col gap-0.5">
                      <span className="flex items-center gap-1.5 font-medium text-foreground">
                        <BadgePercent className="h-4 w-4 shrink-0 text-primary" />
                        Discount {describeDiscountEntry(discount.type, discount.value)} on {discount.allocations.length}{' '}
                        {discount.allocations.length === 1 ? 'line' : 'lines'}
                      </span>
                      <span className="text-xs text-muted-foreground">Reason: {discount.reason}</span>
                    </div>
                    <Button type="button" variant="outline" size="sm" onClick={() => setIsDiscountOpen(true)}>
                      {discountStale ? 'Update' : 'Edit'}
                    </Button>
                  </div>
                  {discountStale ? (
                    <span className="flex items-start gap-1.5 text-xs text-destructive">
                      <TriangleAlert className="mt-0.5 h-3.5 w-3.5 shrink-0" />
                      The bill changed after this discount was added — update or remove it before saving.
                    </span>
                  ) : (
                    discount.needsApproval && (
                      <span className="flex items-start gap-1.5 text-xs text-foreground">
                        <ShieldCheck className="mt-0.5 h-3.5 w-3.5 shrink-0 text-warning" />
                        Needs approval from{' '}
                        {describeDiscountApprovers(
                          toDiscountableLines(undiscountedItems).filter((line) => discount.allocations.some((a) => a.lineId === line.id)),
                        )}{' '}
                        — the bill is saved without payment and sent for approval.
                      </span>
                    )
                  )}
                </div>
              ) : (
                <Button type="button" variant="outline" size="sm" className="w-full gap-1.5" onClick={() => setIsDiscountOpen(true)}>
                  <BadgePercent className="h-4 w-4" />
                  Add discount
                </Button>
              )}
            </div>
          </>
        )}

        <Separator />

        <div className="flex flex-col gap-3">
          <span className="text-sm font-semibold text-foreground">Collect Payment</span>
          {awaitingApproval && (
            <p className="text-xs text-muted-foreground">
              No payment now — once the discount is decided, collect {formatCurrency(summary.netTotal)} if it’s all approved (up to{' '}
              {formatCurrency(summary.grossTotal)} if it’s rejected) from the bill’s page.
            </p>
          )}
          {nothingToCollect && (
            <p className="text-xs text-muted-foreground">Nothing to collect — this bill comes to {formatCurrency(0)} and is saved as paid.</p>
          )}
          {items.length > 0 && !awaitingApproval && !nothingToCollect && (
            <>
              <p className="text-xs text-muted-foreground">
                Full payment is required before this invoice can be saved — the patient proceeds to the consultant only once billing is settled here.
              </p>

              {paymentFields.map((field, index) => (
                <div
                  key={field.id}
                  className={paymentFields.length > 1 ? 'flex flex-col gap-3 border-b border-dashed border-border pb-3' : 'flex flex-col gap-3'}
                >
                  {paymentFields.length > 1 && (
                    <div className="flex items-center justify-between">
                      <span className="text-xs font-medium text-muted-foreground">Payment method {index + 1}</span>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        aria-label="Remove this payment method"
                        className="h-6 w-6"
                        onClick={() => {
                          paymentsManuallyEditedRef.current = true;
                          removePayment(index);
                        }}
                      >
                        <X className="h-3.5 w-3.5" />
                      </Button>
                    </div>
                  )}

                  <Field
                    label="Amount (₹)"
                    htmlFor={`billing-payment-${index}-amount`}
                    error={errors.payments?.[index]?.amount?.message}
                    className="flex flex-col gap-1"
                  >
                    <Controller
                      name={`payments.${index}.amount`}
                      control={control}
                      render={({ field: amountField }) => (
                        <Input
                          id={`billing-payment-${index}-amount`}
                          type="number"
                          min={0}
                          max={summary.netTotal}
                          inputMode="decimal"
                          // Showing literal 0 here would make it uneditable — deleting it just
                          // re-renders back to "0" every keystroke (field.value is never truly
                          // empty), so a receptionist could never clear it to type a real
                          // amount. Blank reads the same as 0 to every calculation/validation
                          // already (netTotal check, the create request), so hiding it costs
                          // nothing.
                          value={amountField.value === 0 ? '' : amountField.value}
                          onChange={(e) => {
                            paymentsManuallyEditedRef.current = true;
                            // Hard-capped at what's still owed after the *other* rows — there's no
                            // "tender more, get change back" flow, so the rows together should
                            // never exceed the bill (200 + 300 against a 400 bill caps the
                            // second row at 200, not just each row at 400 individually).
                            const raw = e.target.value === '' ? 0 : Number(e.target.value);
                            const otherRowsTotal = totalTendered - amountField.value;
                            const remaining = Math.max(summary.netTotal - otherRowsTotal, 0);
                            amountField.onChange(Number.isNaN(raw) ? 0 : Math.min(raw, remaining));
                          }}
                        />
                      )}
                    />
                  </Field>

                  <Field
                    label="Payment Mode"
                    htmlFor={`billing-payment-${index}-mode`}
                    error={errors.payments?.[index]?.method?.message}
                    className="flex flex-col gap-1"
                  >
                    <Controller
                      name={`payments.${index}.method`}
                      control={control}
                      render={({ field: methodField }) => (
                        <Select
                          value={methodField.value ?? ''}
                          onValueChange={(value) => {
                            methodField.onChange(value);
                            // Cash never has a reference/transaction number — clear any value
                            // already typed in before switching, so it can't linger and get
                            // saved against a cash payment it no longer applies to.
                            if (value === 'Cash') {
                              setValue(`payments.${index}.referenceNumber`, '');
                            }
                          }}
                        >
                          <SelectTrigger id={`billing-payment-${index}-mode`}>
                            <SelectValue placeholder="Select payment mode" />
                          </SelectTrigger>
                          <SelectContent>
                            {PAYMENT_METHODS.map((option) => (
                              <SelectItem key={option} value={option}>
                                {PAYMENT_METHOD_LABELS[option]}
                              </SelectItem>
                            ))}
                          </SelectContent>
                        </Select>
                      )}
                    />
                  </Field>

                  {values.payments[index]?.method !== 'Cash' && (
                    <Field label="Reference / Transaction No. (Optional)" htmlFor={`billing-payment-${index}-reference`} className="flex flex-col gap-1">
                      <Controller
                        name={`payments.${index}.referenceNumber`}
                        control={control}
                        render={({ field: referenceField }) => (
                          <Input
                            id={`billing-payment-${index}-reference`}
                            placeholder="Enter reference or transaction number"
                            value={referenceField.value}
                            onChange={referenceField.onChange}
                          />
                        )}
                      />
                    </Field>
                  )}
                </div>
              ))}

              {isSingleCash && (
                <div className="flex flex-col gap-1 rounded-md border border-dashed border-border p-2">
                  <Field label="Cash received (optional)" htmlFor="billing-cash-received" className="flex flex-col gap-1">
                    <Input
                      id="billing-cash-received"
                      type="number"
                      min={0}
                      inputMode="decimal"
                      placeholder={String(summary.netTotal)}
                      value={cashReceived}
                      onChange={(e) => setCashReceived(e.target.value)}
                    />
                  </Field>
                  {changeDue !== null && changeDue > 0 && (
                    <p className="text-sm font-semibold text-success">Return change: {formatCurrency(changeDue)}</p>
                  )}
                  {changeDue !== null && changeDue < 0 && (
                    <p className="text-sm text-destructive">Short by {formatCurrency(-changeDue)}</p>
                  )}
                </div>
              )}

              <Button
                type="button"
                variant="outline"
                size="sm"
                className="w-full gap-1.5"
                onClick={() => {
                  paymentsManuallyEditedRef.current = true;
                  appendPayment({ ...emptyPaymentSplit });
                }}
              >
                <Plus className="h-4 w-4" />
                Add another payment method
              </Button>

              {/* A superRefine issue at path ['payments'] (the array itself, not one row) lands
                  under RHF's `root` key once the field is registered via useFieldArray, not
                  directly on `errors.payments.message` — this covers both, since which one
                  RHF actually uses isn't part of its public contract. */}
              {(errors.payments?.root?.message ?? errors.payments?.message) && (
                <p className="text-xs text-destructive">{errors.payments?.root?.message ?? errors.payments?.message}</p>
              )}

              {paymentFields.length > 1 && (
                <div className="flex items-center justify-between gap-3 text-xs">
                  <span className="text-muted-foreground">Total entered</span>
                  <span className={totalTendered === summary.netTotal ? 'font-medium text-success' : 'font-medium text-destructive'}>
                    {formatCurrency(totalTendered)} of {formatCurrency(summary.netTotal)}
                  </span>
                </div>
              )}
            </>
          )}
        </div>

        {onSave && (
          <>
            <Separator />

            {(saveError || (saveErrorDetails && saveErrorDetails.length > 0)) && (
              <div role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {saveError && <p>{saveError}</p>}
                {saveErrorDetails && saveErrorDetails.length > 0 && (
                  <ul className="list-inside list-disc">
                    {saveErrorDetails.map((message) => (
                      <li key={message}>{message}</li>
                    ))}
                  </ul>
                )}
              </div>
            )}

            <Button onClick={onSave} disabled={isSaving || discountStale} className="w-full">
              {awaitingApproval
                ? isSaving
                  ? 'Sending…'
                  : 'Send for Approval'
                : nothingToCollect
                  ? isSaving
                    ? 'Saving…'
                    : 'Save Bill'
                  : isSaving
                    ? 'Collecting…'
                    : 'Collect Payment'}
            </Button>
          </>
        )}
      </CardContent>

      {isDiscountOpen && (
        <DiscountDialog
          lines={toDiscountableLines(undiscountedItems)}
          billTotal={undiscountedItems.reduce((sum, item) => sum + item.total, 0)}
          initial={discount ? { type: discount.type, value: discount.value, reason: discount.reason, allocations: discount.allocations } : undefined}
          needsApproval={!discountAppliesAtOnce}
          confirmLabel={discountAppliesAtOnce ? 'Apply discount' : 'Add discount'}
          onConfirm={handleApplyDiscount}
          onRemove={discount ? handleRemoveDiscount : undefined}
          onCancel={() => setIsDiscountOpen(false)}
        />
      )}
    </Card>
  );
}
