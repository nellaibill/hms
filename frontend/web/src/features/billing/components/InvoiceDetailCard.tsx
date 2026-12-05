import { Printer, Receipt, TriangleAlert } from 'lucide-react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Separator } from '@/components/ui/separator';
import { useAuth } from '@/features/auth/AuthContext';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { useMasterOptionsQuery } from '@/features/masters';
import { describeBillingItem, formatCurrency, quantitySuffix } from '../billingCalculations';
import type { Billing, BillingItem } from '../types';
import { useIsRevertPending } from '../hooks/useInvoiceRevert';
import { EditBillButton } from './EditBillDialog';
import { CollectPaymentButton, InvoiceDiscountBanner, RequestDiscountButton } from './InvoiceDiscount';
import { InvoicePrintTemplate } from './InvoicePrintTemplate';
import { InvoiceRevertBanner, RequestRevertButton } from './InvoiceRevert';
import { PaymentStatusBadge } from './PaymentStatusBadge';
import { PatientNameLink } from '@/components/PatientNameLink';

interface InvoiceDetailCardProps {
  billing: Billing;
  onRecordPayment: (item: BillingItem) => void;
  onVoidInvoice: () => void;
  /** Called after "Collect Payment" pays the whole bill (ADR-109) — the result carries an OP No
   * when this payment paid the visit's consultation. */
  onPaid?: (updated: Billing) => void;
  /** Called after "Edit Bill" saves (ADR-193) — the result carries an OP No when the edit put the
   * bill on a visit whose consultation is paid. */
  onEdited?: (updated: Billing) => void;
}

export function InvoiceDetailCard({
  billing,
  onRecordPayment,
  onVoidInvoice,
  onPaid,
  onEdited,
}: InvoiceDetailCardProps) {
  const { hasPermission } = useAuth();
  const canEdit = hasPermission('finance-billing.edit');
  const canVoid = hasPermission('finance-billing.delete');
  const hasAnyPayment = billing.items.some((item) => item.paymentStatus === 'Paid');
  // No payment while a discount waits for Super Admin approval (ADR-109) — the server refuses it.
  const discountPending = billing.discountStatus === 'Pending';
  // Nor while a revert waits for the Super Admin (ADR-118) — the server refuses that too.
  const revertPending = useIsRevertPending(billing.id);
  // Primes the Masters reference cache describeBillingItem reads from below, so every line
  // item resolves to its real name instead of a raw id — this page can be opened directly,
  // without ever visiting the live billing form.
  useMasterOptionsQuery('diagnosticTest');
  useMasterOptionsQuery('department');
  useMasterOptionsQuery('consultant');
  useMasterOptionsQuery('consultationType');
  // Radiology/Laboratory now read the new typed DiagnosticService/DiagnosticPackage catalogs
  // (see billingCalculations.ts's describeBillingItem) — these prime that cache the same way.
  useDiagnosticServices('Radiology');
  useDiagnosticServices('Laboratory');
  usePrimeDiagnosticPackageCache();
  return (
    <>
      <Card>
        <CardHeader className="flex-row flex-wrap items-center gap-3 space-y-0">
          <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-md bg-accent text-accent-foreground">
            <Receipt className="h-5 w-5" />
          </span>
          <div className="flex min-w-[12rem] flex-1 flex-col gap-1">
            <CardTitle className="text-lg">
              <PatientNameLink patientId={billing.patientId} tab="billing">{billing.patientName}</PatientNameLink>{' '}
              <span className="font-normal text-muted-foreground">· {billing.patientUhid}</span>
            </CardTitle>
            <CardDescription>
              Invoice {billing.invoiceNumber ?? billing.id} ·{' '}
              {new Date(billing.createdAt).toLocaleString('en-IN')}
            </CardDescription>
          </div>
          <Button size="sm" variant="outline" className="gap-1.5" onClick={() => window.print()}>
            <Printer className="h-4 w-4" />
            Print
          </Button>
          <EditBillButton billing={billing} onEdited={onEdited} />
          <CollectPaymentButton billing={billing} onPaid={onPaid} />
          <RequestDiscountButton billing={billing} />
          <RequestRevertButton billing={billing} />
          {!billing.isVoided && !hasAnyPayment && canVoid && (
            <Button
              size="sm"
              variant="outline"
              className="text-destructive hover:text-destructive"
              onClick={onVoidInvoice}
            >
              Void Invoice
            </Button>
          )}
        </CardHeader>
        <CardContent className="flex flex-col gap-4 pt-0">
          {billing.isVoided && (
            <div className="flex items-start gap-2 rounded-md border border-destructive/30 bg-destructive/10 px-3 py-2 text-sm text-destructive">
              <TriangleAlert className="mt-0.5 h-4 w-4 shrink-0" />
              <div className="flex flex-col">
                <span className="font-medium">
                  {billing.isReverted ? 'Cancelled' : 'Voided'}
                  {billing.voidedAt
                    ? ` on ${new Date(billing.voidedAt).toLocaleString('en-IN')}`
                    : ''}
                </span>
                {billing.voidReason && <span>{billing.voidReason}</span>}
              </div>
            </div>
          )}
          <InvoiceDiscountBanner billing={billing} />
          <InvoiceRevertBanner billing={billing} />
          <div className="flex flex-col divide-y divide-border rounded-md border border-border">
            {billing.items.map((item) => {
              const { serviceLabel, consultantName } = describeBillingItem(item);
              return (
                <div
                  key={item.id}
                  className="flex flex-wrap items-center justify-between gap-3 px-4 py-3"
                >
                  <div className="flex flex-col gap-0.5">
                    <span className="text-sm font-medium text-foreground">
                      {item.billingType} — {serviceLabel}
                      {quantitySuffix(item)}
                    </span>
                    {consultantName !== '—' && <span className="text-xs text-muted-foreground">{consultantName}</span>}
                    {item.discount > 0 && (
                      <span className="text-xs text-muted-foreground">
                        {formatCurrency(item.quantity * item.unitPrice)} − {formatCurrency(item.discount)} discount
                        {item.discountApprovedBy ? ` (approved by ${item.discountApprovedBy})` : ''}
                      </span>
                    )}
                  </div>
                  <div className="flex items-center gap-3">
                    <span className="text-sm font-semibold text-foreground">
                      {formatCurrency(item.total)}
                    </span>
                    {/* A voided or reverted bill's lines keep their Paid status underneath (the
                        refund is recorded on the bill), so say what happened to the bill instead. */}
                    {billing.isVoided ? (
                      <Badge variant="destructive">{billing.isReverted ? 'Cancelled' : 'Voided'}</Badge>
                    ) : (
                      <PaymentStatusBadge status={item.paymentStatus} />
                    )}
                    {item.paymentStatus === 'Pending' && canEdit && !billing.isVoided && !discountPending && !revertPending && (
                      <Button size="sm" variant="outline" onClick={() => onRecordPayment(item)}>
                        Record Payment
                      </Button>
                    )}
                  </div>
                </div>
              );
            })}
          </div>

          <Separator />

          <div className="flex flex-col gap-1.5 text-sm">
            <div className="flex items-center justify-between gap-3">
              <span className="text-muted-foreground">Gross total</span>
              <span className="font-medium text-foreground">
                {formatCurrency(billing.grossAmount)}
              </span>
            </div>
            <div className="flex items-center justify-between gap-3">
              <span className="text-muted-foreground">Discount</span>
              <span className="font-medium text-destructive">
                {billing.totalDiscount > 0
                  ? `- ${formatCurrency(billing.totalDiscount)}`
                  : formatCurrency(0)}
              </span>
            </div>
            <div className="mt-1 flex items-center justify-between gap-3 border-t border-border pt-2">
              <span className="text-base font-semibold text-foreground">Net amount</span>
              <span className="text-base font-bold text-primary">
                {formatCurrency(billing.netAmount)}
              </span>
            </div>
          </div>
        </CardContent>
      </Card>
      <InvoicePrintTemplate billing={billing} />
    </>
  );
}
