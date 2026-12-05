import { Link } from 'react-router-dom';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { hospitalDateOf, hospitalToday } from '@/lib/hospitalTime';
import { formatCurrency, getOverallPaymentStatus } from '../billingCalculations';
import type { Billing } from '../types';
import { EditBillButton } from './EditBillDialog';
import { PaymentStatusBadge } from './PaymentStatusBadge';

/**
 * The patient's bills made today, on OPD Billing Entry (ADR-193) — so a bill saved earlier with
 * the wrong consultant or for the wrong patient can be put right from the billing page itself,
 * through its Edit Bill button (shown only on a bill the server says can be edited). Cancelled
 * and voided bills are left out. Renders nothing when there are none.
 */
export function PatientTodaysBillsCard({ invoices }: { invoices: Billing[] }) {
  const today = hospitalToday();
  const todays = invoices
    .filter((invoice) => !invoice.isVoided && hospitalDateOf(invoice.createdAt) === today)
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
  if (todays.length === 0) return null;

  return (
    <Card>
      <CardHeader className="pb-3">
        <CardTitle className="text-base">Today's bills for this patient</CardTitle>
        <CardDescription>Billed the wrong consultant or patient? Use Edit Bill to put it right — the bill number stays the same.</CardDescription>
      </CardHeader>
      <CardContent className="pt-0">
        <div className="flex flex-col divide-y divide-border rounded-md border border-border">
          {todays.map((invoice) => (
            <div key={invoice.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-2.5">
              <div className="flex flex-col gap-0.5">
                <Link to={`/finance/accounts/${invoice.id}`} className="font-mono text-sm text-primary hover:underline">
                  {invoice.invoiceNumber ?? invoice.id}
                </Link>
                <span className="text-xs text-muted-foreground">
                  {new Date(invoice.createdAt).toLocaleTimeString('en-IN', { hour: 'numeric', minute: '2-digit', hour12: true })} ·{' '}
                  {[...new Set(invoice.items.map((item) => item.billingType))].join(', ')}
                </span>
              </div>
              <div className="flex items-center gap-3">
                <span className="text-sm font-semibold text-foreground">{formatCurrency(invoice.netAmount)}</span>
                <PaymentStatusBadge status={getOverallPaymentStatus(invoice.items)} />
                <EditBillButton billing={invoice} />
              </div>
            </div>
          ))}
        </div>
      </CardContent>
    </Card>
  );
}
