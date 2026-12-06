import type { OpdToken, OpdTokenQueue, PatientVisit } from '@hms/shared';
import { resolveRecordLabel } from '@/features/masters';
import type { Billing } from './types';

/** One OPD token to show with a bill (ADR-199): "R-3" / "P-1" and whose queue it is. */
export interface BillToken {
  consultantId: string;
  consultantName: string;
  label: string;
  queue: OpdTokenQueue;
}

/**
 * A save/payment/edit result carries the OP No and the OPD tokens only when that call is the
 * one that paid a consultation; a plain read never does. Keeps the ones an earlier result gave,
 * so the page and the print still show them after a later payment or a reload of the bill.
 */
export function withIssuedNumbers(updated: Billing, previous?: Pick<Billing, 'opNumber' | 'tokens'> | null): Billing {
  return { ...updated, opNumber: updated.opNumber ?? previous?.opNumber, tokens: updated.tokens ?? previous?.tokens };
}

/**
 * The tokens of the doctors this bill's consultations are for: the ones the payment just gave
 * (`billing.tokens`), otherwise the visit's own lines — so a bill printed again later, or from
 * another screen, still shows the token. Empty for a bill with no paid consultation, and for
 * visits from before tokens (ADR-199).
 */
export function billTokens(billing: Pick<Billing, 'items' | 'tokens'>, visit?: Pick<PatientVisit, 'consultations'> | null): BillToken[] {
  const consultantIds = new Set(
    billing.items
      .filter((item) => item.billingType === 'Consultation')
      .map((item) => item.billedConsultantId ?? item.consultantId)
      .filter((id): id is string => Boolean(id)),
  );

  const fromPayment: OpdToken[] = (billing.tokens ?? []).filter((token) => consultantIds.has(token.consultantId));
  const tokens =
    fromPayment.length > 0
      ? fromPayment.map((token) => ({ consultantId: token.consultantId, label: token.tokenLabel, queue: token.tokenQueue }))
      : (visit?.consultations ?? [])
          .filter((line) => consultantIds.has(line.consultantId) && line.tokenLabel && line.tokenQueue)
          .map((line) => ({ consultantId: line.consultantId, label: line.tokenLabel as string, queue: line.tokenQueue as OpdTokenQueue }));

  return tokens.map((token) => ({ ...token, consultantName: resolveRecordLabel('consultant', token.consultantId) }));
}

/** "R-3", or "R-3 (Dr. Ramalakshmi), P-1 (Dr. Karthikeyan)" when the bill has more than one doctor. */
export function formatBillTokens(tokens: BillToken[]): string {
  if (tokens.length === 1) return tokens[0].label;
  return tokens.map((token) => `${token.label} (${token.consultantName})`).join(', ');
}

/** "Token R-3" / "Tokens R-3 (Dr. …), P-1 (Dr. …)" for a save/payment/edit message, or
 * undefined when that call gave none. */
export function issuedTokensText(updated: Pick<Billing, 'items' | 'tokens'>): string | undefined {
  const tokens = billTokens(updated);
  if (tokens.length === 0) return undefined;
  return `${tokens.length === 1 ? 'Token' : 'Tokens'} ${formatBillTokens(tokens)}`;
}
