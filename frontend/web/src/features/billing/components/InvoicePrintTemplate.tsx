import { branding } from '@/config/branding';
import { resolveBrandLogoUrl } from '@/features/branding/brandLogo';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { useAuth } from '@/features/auth/AuthContext';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { useMasterOptionsQuery } from '@/features/masters';
import { usePatientQuery } from '@/features/patients/hooks/usePatientQuery';
import { usePatientVisitsQuery } from '@/features/patients/hooks/usePatientVisitsQuery';
import { OP_ENCOUNTER_TYPES } from '@/features/reports/accountsCategories';
import { todayDateInputValue, toLocalDateInputValue } from '@/lib/reportDateRange';
import { RUPEE_FONT_FAMILY } from '@/lib/rupeeFont';
import { formatUhid } from '@/lib/uhid';
import { describeBillingItem, formatCurrency, quantitySuffix } from '../billingCalculations';
import { billTokens, formatBillTokens } from '../billTokens';
import { groupBillingLines } from '../billingLineGroups';
import { useCollectionsQuery } from '../hooks/useCollectionsQuery';
import type { Billing } from '../types';

const PAYMENT_METHOD_LABELS: Record<string, string> = { Cash: 'Cash', Card: 'Card', Upi: 'UPI', BankTransfer: 'Bank Transfer' };

interface InvoicePrintTemplateProps {
  billing: Billing;
}

/**
 * The actual printed page — deliberately not a print stylesheet applied to InvoiceDetailCard
 * itself. That card is an on-screen UI panel (badges, action buttons, hover states, the app's
 * dark/light theme tokens); a receipt handed to a patient needs its own fixed, explicit layout
 * that reads as a real invoice regardless of what theme is active on screen, so this renders
 * completely separately and only becomes visible via the `.print-target` rule in index.css
 * (hidden on screen at all times, shown — and everything else hidden — once printing starts).
 * Explicit black/white/gray colors throughout, not the app's semantic CSS tokens, for the same
 * reason: a printed page shouldn't depend on whatever theme happened to be active.
 *
 * Kept compact for a slip handed over at the counter (ADR-156): small type, the hospital's
 * name and contact on top, and only what the patient needs below it. OP and Emergency bills
 * print on A5 unless Theme & Branding → Print gives invoices a paper size, and carry the
 * Print logo at the left of the hospital's name (ADR-243). Other bills print no logo.
 */
export function InvoicePrintTemplate({ billing }: InvoicePrintTemplateProps) {
  const { data: brandingConfig } = useBrandingQuery();
  const { user } = useAuth();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;

  // Same reference-cache priming InvoiceDetailCard does — kept here too so this template
  // resolves real names even if it's ever rendered without that card mounted alongside it.
  useMasterOptionsQuery('diagnosticTest');
  useMasterOptionsQuery('department');
  useMasterOptionsQuery('consultationType');
  useMasterOptionsQuery('consultant');
  useDiagnosticServices('Radiology');
  useDiagnosticServices('Laboratory');
  usePrimeDiagnosticPackageCache();

  // What a patient's receipt needs beyond the bill itself: who they are (age, gender, phone),
  // the visit's OP/IP No, and how the money was paid. The bill doesn't carry these, so they come
  // from the patient record, the visit list and the payments taken since the bill was made.
  const { data: patient } = usePatientQuery(billing.patientId);
  const { data: visits } = usePatientVisitsQuery(billing.patientId);
  const visit = visits?.find((candidate) => candidate.visitId === billing.visitId);
  const visitNumber = billing.opNumber ?? visit?.visitNumber ?? undefined;
  // The OPD token the patient is called by (ADR-199) — printed big, beside the visit number.
  const tokens = billTokens(billing, visit);
  // OP and Emergency bills print on A5 (ADR-156); the list read carries the type, a single read
  // only through the visit.
  const visitType = billing.encounterType ?? visit?.visitType;
  const isOpBill = (OP_ENCOUNTER_TYPES as readonly (string | undefined)[]).includes(visitType);
  const { data: collections } = useCollectionsQuery({ from: toLocalDateInputValue(new Date(billing.createdAt)), to: todayDateInputValue() });
  const payments = (collections ?? []).filter((payment) => payment.invoiceId === billing.id);
  const paidBy = Object.entries(
    payments.reduce<Record<string, number>>((byMethod, payment) => ({ ...byMethod, [payment.method]: (byMethod[payment.method] ?? 0) + payment.amount }), {}),
  ).map(([method, amount]) => `${PAYMENT_METHOD_LABELS[method] ?? method} ${formatCurrency(amount)}`);
  const references = [...new Set(payments.map((payment) => payment.referenceNumber).filter(Boolean))];
  const hospitalContact = [brandingConfig?.address, brandingConfig?.phoneNumber ? `Ph: ${brandingConfig.phoneNumber}` : ''].filter(Boolean).join(' · ');
  // OP bills carry the hospital's logo (ADR-243): the Print logo, else the Primary one when
  // Logos says to fall back to it — never the bundled default artwork, so a hospital with no
  // logo keeps the plain header.
  const logoUrl = isOpBill ? resolveBrandLogoUrl(brandingConfig, 'print', null) : null;

  const statusLabel = billing.isVoided
    ? billing.isReverted
      ? 'CANCELLED'
      : 'VOIDED'
    : billing.items.length > 0 && billing.items.every((item) => item.paymentStatus === 'Paid')
      ? 'PAID'
      : 'PENDING';
  // Charge and Discount columns only when the bill has an approved discount (ADR-109/111), so
  // the patient can see what each line cost before it; an undiscounted bill keeps one Amount column.
  const hasDiscount = billing.totalDiscount > 0;
  // Lines grouped by service type under one heading each (Laboratory, Radiology, …), numbered
  // straight through, instead of the order the server happened to return them in.
  const lineGroups = groupBillingLines(billing.items);
  const columnCount = hasDiscount ? 5 : 3;

  return (
    <div
      className="print-target hidden bg-white text-black print:block"
      style={{ fontFamily: `Arial, Helvetica, ${RUPEE_FONT_FAMILY}, sans-serif`, fontSize: '11px', lineHeight: 1.35 }}
    >
      <PrintPageStyle document="invoice" fallbackPaperSize={isOpBill ? 'A5' : undefined} />
      {logoUrl ? (
        // Logo in the left column, the name and contact in the middle one; the empty right column
        // matches the left so the name stays centred on the page.
        <div className="grid grid-cols-[1fr_auto_1fr] items-center gap-3 border-b border-black pb-1.5">
          <img src={logoUrl} alt={hospitalName} className="h-[52px] w-auto max-w-[140px] justify-self-start object-contain" />
          <div className="min-w-0 text-center">
            <div className="text-[15px] font-bold leading-tight">{hospitalName}</div>
            {hospitalContact && <div className="text-[10px] text-gray-700">{hospitalContact}</div>}
          </div>
          <div aria-hidden="true" />
        </div>
      ) : (
        <div className="border-b border-black pb-1.5 text-center">
          <div className="text-[15px] font-bold leading-tight">{hospitalName}</div>
          {hospitalContact && <div className="text-[10px] text-gray-700">{hospitalContact}</div>}
        </div>
      )}

      <div className="mt-2 flex items-start justify-between gap-4">
        <div className="flex min-w-0 flex-col">
          <span className="font-bold">{billing.patientName}</span>
          <span>UHID: {formatUhid(billing.patientUhid)}</span>
          {patient && (
            <span>
              {patient.age} yrs · {patient.gender}
              {patient.primaryPhone ? ` · Ph: ${patient.primaryPhone}` : ''}
            </span>
          )}
        </div>
        <div className="flex shrink-0 flex-col items-end text-right">
          <span className="whitespace-nowrap">
            <span className="font-bold">Bill No:</span> {billing.invoiceNumber ?? billing.id}
          </span>
          <span className="whitespace-nowrap">{new Date(billing.createdAt).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })}</span>
          {visitNumber && <span className="whitespace-nowrap">Visit No: {visitNumber}</span>}
          {tokens.length > 0 && (
            <span className={tokens.length === 1 ? 'whitespace-nowrap text-[14px] font-bold' : 'text-[12px] font-bold'}>
              {tokens.length === 1 ? 'Token' : 'Tokens'}: {formatBillTokens(tokens)}
            </span>
          )}
          <span className="font-bold" style={{ color: statusLabel === 'PENDING' ? '#92400e' : 'black' }}>
            {statusLabel}
          </span>
        </div>
      </div>
      {billing.isVoided && billing.voidReason && <p className="mt-1 text-[10px] text-gray-700">Reason: {billing.voidReason}</p>}

      <table className="mt-2 w-full border-collapse">
        <thead>
          <tr className="border-y border-black">
            <th className="py-1 pr-2 text-left font-semibold">#</th>
            <th className="py-1 pr-2 text-left font-semibold">Service</th>
            {hasDiscount && <th className="py-1 pr-2 text-right font-semibold">Charge</th>}
            {hasDiscount && <th className="py-1 pr-2 text-right font-semibold">Discount</th>}
            <th className="py-1 text-right font-semibold">Amount</th>
          </tr>
        </thead>
        {lineGroups.map((group) => (
          <tbody key={group.billingType}>
            <tr>
              <td colSpan={columnCount} className="pt-1.5 pb-0.5 font-bold">
                {group.label}
              </td>
            </tr>
            {group.items.map((item, index) => {
              const { serviceLabel, consultantName } = describeBillingItem(item);
              return (
                <tr key={item.id} className="border-b border-gray-300">
                  <td className="py-1 pr-2 align-top">{group.firstLineNumber + index}</td>
                  <td className="py-1 pr-2 align-top">
                    {serviceLabel}
                    {quantitySuffix(item)}
                    {consultantName !== '—' && <div className="text-[10px] text-gray-700">{consultantName}</div>}
                  </td>
                  {hasDiscount && <td className="py-1 pr-2 text-right align-top">{formatCurrency(item.quantity * item.unitPrice)}</td>}
                  {hasDiscount && <td className="py-1 pr-2 text-right align-top">{item.discount > 0 ? `− ${formatCurrency(item.discount)}` : '—'}</td>}
                  <td className="py-1 text-right align-top">{formatCurrency(item.total)}</td>
                </tr>
              );
            })}
          </tbody>
        ))}
      </table>

      <div className="mt-1.5 flex justify-end">
        <div className="flex w-52 flex-col gap-0.5">
          {hasDiscount && (
            <>
              <div className="flex justify-between">
                <span>Gross total</span>
                <span>{formatCurrency(billing.grossAmount)}</span>
              </div>
              <div className="flex justify-between">
                <span>Discount</span>
                <span>− {formatCurrency(billing.totalDiscount)}</span>
              </div>
            </>
          )}
          <div className="flex justify-between border-t border-black pt-0.5 text-[12px] font-bold">
            <span>{hasDiscount ? 'Net Payable' : 'Total'}</span>
            <span>{formatCurrency(billing.netAmount)}</span>
          </div>
          {paidBy.length > 0 && (
            <div className="flex items-start justify-between gap-3">
              <span>Paid by</span>
              <span className="text-right">
                {paidBy.join(' + ')}
                {references.length > 0 && <span className="block text-[10px] text-gray-700">Ref: {references.join(', ')}</span>}
              </span>
            </div>
          )}
        </div>
      </div>

      <p className="mt-3 text-[10px] text-gray-700">Billed by {user?.name ?? 'Front Desk'}</p>
    </div>
  );
}
