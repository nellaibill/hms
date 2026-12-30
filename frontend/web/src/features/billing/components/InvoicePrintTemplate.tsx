import { Fragment } from 'react';
import { branding } from '@/config/branding';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { useDiagnosticServices, usePrimeDiagnosticPackageCache } from '@/features/diagnostics';
import { useMasterOptionsQuery } from '@/features/masters';
import { usePatientQuery } from '@/features/patients/hooks/usePatientQuery';
import { usePatientVisitsQuery } from '@/features/patients/hooks/usePatientVisitsQuery';
import { todayDateInputValue, toLocalDateInputValue } from '@/lib/reportDateRange';
import { RUPEE_FONT_FAMILY } from '@/lib/rupeeFont';
import { formatUhid } from '@/lib/uhid';
import { describeBillingItem, formatCurrency, quantitySuffix } from '../billingCalculations';
import { billTokens, formatBillTokens } from '../billTokens';
import { groupBillingLines } from '../billingLineGroups';
import { useCollectionsQuery } from '../hooks/useCollectionsQuery';
import type { Billing, BillingItem } from '../types';

const PAYMENT_METHOD_LABELS: Record<string, string> = { Cash: 'Cash', Card: 'Card', Upi: 'UPI', BankTransfer: 'Bank Transfer' };

/** The doctor a bill line was billed under, by name; null for a line with none (a file charge). */
function lineDoctor(item: BillingItem): string | null {
  const { consultantName } = describeBillingItem(item);
  return consultantName === '—' ? null : consultantName;
}

/** The one doctor shared by every line that has a doctor (ADR-249); null when they differ or
 * none has one. Lines with no doctor don't count. */
function sharedDoctor(items: readonly BillingItem[]): string | null {
  const doctors = new Set(items.map(lineDoctor).filter((doctor): doctor is string => doctor !== null));
  return doctors.size === 1 ? [...doctors][0] : null;
}

/** For a section with several doctors (ADR-249): the doctor to print above each line, set on the
 * first line of each run of the same doctor and null elsewhere. Lines keep their billed order
 * (ADR-247); a line with no doctor doesn't end a run. */
function doctorChanges(items: readonly BillingItem[]): (string | null)[] {
  let previous: string | null = null;
  return items.map((item) => {
    const doctor = lineDoctor(item);
    if (doctor === null || doctor === previous) return null;
    previous = doctor;
    return doctor;
  });
}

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
 * Kept compact for a slip handed over at the counter (ADR-156): no logo, small type, the
 * hospital's name and contact on top, and only what the patient needs below it. Every bill,
 * OP included, prints on the paper Theme & Branding → Print sets (A4 by default, ADR-246).
 *
 * The doctor is printed once, not under every line (ADR-249): at the top when the whole bill is
 * one doctor's, else on a section's heading when the section is one doctor's, else above each run
 * of lines with the same doctor.
 *
 * "Billed by" is whoever made the bill, not whoever is printing it (ADR-264).
 */
export function InvoicePrintTemplate({ billing }: InvoicePrintTemplateProps) {
  const { data: brandingConfig } = useBrandingQuery();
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
  const { data: collections } = useCollectionsQuery({ from: toLocalDateInputValue(new Date(billing.createdAt)), to: todayDateInputValue() }, billing.id);
  const payments = (collections ?? []).filter((payment) => payment.invoiceId === billing.id);
  const paidBy = Object.entries(
    payments.reduce<Record<string, number>>((byMethod, payment) => ({ ...byMethod, [payment.method]: (byMethod[payment.method] ?? 0) + payment.amount }), {}),
  ).map(([method, amount]) => `${PAYMENT_METHOD_LABELS[method] ?? method} ${formatCurrency(amount)}`);
  const references = [...new Set(payments.map((payment) => payment.referenceNumber).filter(Boolean))];
  const hospitalContact = [brandingConfig?.address, brandingConfig?.phoneNumber ? `Ph: ${brandingConfig.phoneNumber}` : ''].filter(Boolean).join(' · ');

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
  const billDoctor = sharedDoctor(billing.items);

  return (
    <div
      className="print-target hidden bg-white text-black print:block"
      style={{ fontFamily: `Arial, Helvetica, ${RUPEE_FONT_FAMILY}, sans-serif`, fontSize: '11px', lineHeight: 1.35 }}
    >
      <PrintPageStyle document="invoice" />
      <div className="border-b border-black pb-1.5 text-center">
        <div className="text-[15px] font-bold leading-tight">{hospitalName}</div>
        {hospitalContact && <div className="text-[10px] text-gray-700">{hospitalContact}</div>}
      </div>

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
          {billDoctor && (
            <span>
              Consultant: <span className="font-semibold">{billDoctor}</span>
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
        {lineGroups.map((group) => {
          const sectionDoctor = billDoctor ? null : sharedDoctor(group.items);
          const doctorAbove = billDoctor || sectionDoctor ? [] : doctorChanges(group.items);
          return (
            <tbody key={group.billingType}>
              <tr>
                <td colSpan={columnCount} className="pt-1.5 pb-0.5 font-bold">
                  {group.label}
                  {sectionDoctor && <span className="font-normal text-gray-700"> — {sectionDoctor}</span>}
                </td>
              </tr>
              {group.items.map((item, index) => {
                const { serviceLabel } = describeBillingItem(item);
                const doctor = doctorAbove[index];
                return (
                  <Fragment key={item.id}>
                    {doctor && (
                      <tr>
                        <td colSpan={columnCount} className="pt-1 text-[10px] font-semibold text-gray-700">
                          {doctor}
                        </td>
                      </tr>
                    )}
                    <tr className="border-b border-gray-300">
                      <td className="py-1 pr-2 align-top">{group.firstLineNumber + index}</td>
                      <td className="py-1 pr-2 align-top">
                        {serviceLabel}
                        {quantitySuffix(item)}
                      </td>
                      {hasDiscount && <td className="py-1 pr-2 text-right align-top">{formatCurrency(item.quantity * item.unitPrice)}</td>}
                      {hasDiscount && <td className="py-1 pr-2 text-right align-top">{item.discount > 0 ? `− ${formatCurrency(item.discount)}` : '—'}</td>}
                      <td className="py-1 text-right align-top">{formatCurrency(item.total)}</td>
                    </tr>
                  </Fragment>
                );
              })}
            </tbody>
          );
        })}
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

      <p className="mt-3 text-[10px] text-gray-700">Billed by {billing.billedByName ?? 'Front Desk'}</p>
    </div>
  );
}
