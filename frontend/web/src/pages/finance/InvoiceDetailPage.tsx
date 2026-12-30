import { ArrowLeft, Loader2 } from 'lucide-react';
import { useState } from 'react';
import { useLocation, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useToast } from '@/components/ui/toast-context';
import {
  InvoiceDetailCard,
  LabDetailsCard,
  RecordPaymentDialog,
  VoidInvoiceDialog,
  describeBillingItem,
  issuedTokensText,
  useBillingQuery,
  useRecordPaymentMutation,
  useVoidInvoiceMutation,
  type BillingItem,
  type PaymentMethod,
} from '../../features/billing';
import { CONSULT_AFTER_BILLING_PARAM, OpdConsultAfterBillingBanner } from '../../features/opd';

export default function InvoiceDetailPage() {
  const { id } = useParams<{ id: string }>();
  // Set when an OPD "Consult" click on this unpaid visit sent the user here to collect payment.
  const [searchParams] = useSearchParams();
  const consultAfterBillingId = searchParams.get(CONSULT_AFTER_BILLING_PARAM);
  const { data: billing, isPending, isError } = useBillingQuery(id);
  const [itemPendingPayment, setItemPendingPayment] = useState<BillingItem | null>(null);
  const [isVoiding, setIsVoiding] = useState(false);
  const recordPaymentMutation = useRecordPaymentMutation();
  const voidInvoiceMutation = useVoidInvoiceMutation();
  const { toast } = useToast();
  const navigate = useNavigate();
  // A bill is opened from many places: OP Report, Collection Summary, the patient's bills, the lab
  // order… Back returns to that page (a report keeps its filters, which it holds in sessionStorage).
  // react-router keys the tab's first page 'default', so a bill opened from a typed or pasted link
  // has nothing in the app to go back to: Back then goes to Accounts and Finance, as before.
  const location = useLocation();
  const cameFromAppPage = location.key !== 'default';

  function handleConfirmPayment(method: PaymentMethod) {
    if (!billing || !itemPendingPayment) return;
    recordPaymentMutation.mutate(
      { billingId: billing.id, itemId: itemPendingPayment.id, method },
      {
        onSuccess: (updated) => {
          setItemPendingPayment(null);
          // Paying the consultation is when an OP visit gets its OP No (ADR-103) and its
          // token (ADR-199).
          if (updated.opNumber || updated.tokens?.length) {
            const tokens = issuedTokensText(updated);
            toast({
              title: updated.opNumber ? `Payment recorded — OP No ${updated.opNumber}` : 'Payment recorded',
              description: [tokens, `${updated.patientName} (${updated.patientUhid})`].filter(Boolean).join(' · '),
              variant: 'success',
            });
          }
        },
      },
    );
  }

  function handleConfirmVoid(reason: string) {
    if (!billing) return;
    voidInvoiceMutation.mutate({ billingId: billing.id, reason }, { onSuccess: () => setIsVoiding(false) });
  }

  if (isPending) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading invoice…
      </div>
    );
  }

  if (isError || !billing) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Invoice not found.
        </p>
      </div>
    );
  }

  // "Lab Details" only makes sense once there's at least one Laboratory line — an invoice with
  // none (the common case for most bills) keeps today's single-card layout, no empty tab strip.
  const hasLaboratoryItems = billing.items.some((item) => item.billingType === 'Laboratory');

  return (
    <div className="flex flex-1 flex-col">
      <div className="px-6 pt-4 lg:px-8">
        <button
          type="button"
          onClick={() => (cameFromAppPage ? navigate(-1) : navigate('/finance/accounts'))}
          className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
        >
          <ArrowLeft className="h-4 w-4" />
          {cameFromAppPage ? 'Back' : 'Back to Accounts and Finance'}
        </button>
      </div>

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        {/* Left-aligned, not centered — matches PatientRegistrationForm/InvoiceCreatePage
            rather than leaving a large empty gutter before the card. */}
        <div className="flex w-full max-w-3xl flex-col gap-4">
          {consultAfterBillingId && (
            <OpdConsultAfterBillingBanner
              consultationId={consultAfterBillingId}
              patientId={billing.patientId}
              visitId={billing.visitId}
              currentInvoiceId={billing.id}
            />
          )}
          {hasLaboratoryItems ? (
            <Tabs defaultValue="summary">
              <TabsList>
                <TabsTrigger value="summary">Summary</TabsTrigger>
                <TabsTrigger value="lab-details">Lab Details</TabsTrigger>
              </TabsList>
              <TabsContent value="summary" className="mt-4">
                <InvoiceDetailCard billing={billing} onRecordPayment={setItemPendingPayment} onVoidInvoice={() => setIsVoiding(true)} />
              </TabsContent>
              <TabsContent value="lab-details" className="mt-4">
                <LabDetailsCard billing={billing} />
              </TabsContent>
            </Tabs>
          ) : (
            <InvoiceDetailCard billing={billing} onRecordPayment={setItemPendingPayment} onVoidInvoice={() => setIsVoiding(true)} />
          )}
        </div>
      </div>

      {itemPendingPayment && (
        <RecordPaymentDialog
          serviceLabel={`${itemPendingPayment.billingType} — ${describeBillingItem(itemPendingPayment).serviceLabel}`}
          amount={itemPendingPayment.total}
          isSaving={recordPaymentMutation.isPending}
          onConfirm={handleConfirmPayment}
          onCancel={() => setItemPendingPayment(null)}
        />
      )}

      {isVoiding && billing && (
        <VoidInvoiceDialog
          invoiceLabel={`Invoice ${billing.invoiceNumber ?? billing.id}`}
          isSaving={voidInvoiceMutation.isPending}
          onConfirm={handleConfirmVoid}
          onCancel={() => setIsVoiding(false)}
        />
      )}
    </div>
  );
}
