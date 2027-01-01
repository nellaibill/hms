import type { CollectionSource, InvoiceDiscountRequestStatus, OpdToken, OpdTokenQueue } from '@hms/shared';

export const BILLING_TYPES = ['Consultation', 'Radiology', 'Laboratory', 'Procedure', 'Injection', 'File'] as const;
export type BillingType = (typeof BILLING_TYPES)[number];

export const PAYMENT_STATUSES = ['Pending', 'Paid'] as const;
export type PaymentStatus = (typeof PAYMENT_STATUSES)[number];

/** Mirrors HMS.Modules.Billing.Contracts.PaymentMethod. */
export const PAYMENT_METHODS = ['Cash', 'Card', 'Upi', 'BankTransfer'] as const;
export type PaymentMethod = (typeof PAYMENT_METHODS)[number];
export const PAYMENT_METHOD_LABELS: Record<PaymentMethod, string> = {
  Cash: 'Cash',
  Card: 'Card',
  Upi: 'UPI',
  BankTransfer: 'Bank Transfer',
};

/**
 * One priced line on a bill. Normalized so future billing types (packages, insurance, GST
 * line items, refunds…) are just another `billingType` value on the same shape, not a new
 * one — and so a category can later hold many items (multiple lab tests, multiple
 * procedures) without changing this type at all.
 */
export interface BillingItem {
  id: string;
  /** Wider than this file's own BillingType/BILLING_TYPES (which drives which manual-entry
   * cards the registration/OPD Billing Entry wizard renders — Consultation/Radiology/
   * Laboratory/Procedure only): a real invoice's line item can also be 'Pharmacy' (DispenseService's
   * best-effort billing step, ADR-028) or 'InpatientCharge' (IPDBillingService.
   * GenerateFinalBillAsync at discharge, ADR-066), both generated server-side only — neither
   * has a wizard card, so both are deliberately excluded from BILLING_TYPES above. */
  billingType: BillingType | 'Pharmacy' | 'InpatientCharge';
  departmentId?: string;
  consultantId?: string;
  /** Same value as `consultantId` at creation, but survives payment — see
   * InvoiceLineItemResponse.billedConsultantId's own doc comment. */
  billedConsultantId?: string;
  serviceId?: string;
  /** Set for a Laboratory line that represents a DiagnosticPackage rather than a single
   * DiagnosticService — mutually exclusive with serviceId (never both set on one row). See
   * billingCalculations.ts's laboratoryRowToBillingItem for how a row's itemType/itemId splits
   * into serviceId/packageId. */
  packageId?: string;
  /** Radiology only (ADR-140): the rate option billed — unset for the service's standard rate. */
  rateOptionId?: string;
  /** The rate option's name when billed (e.g. "LH"). */
  rateOptionName?: string;
  /** Radiology only (ADR-140): a bedside scan — unitPrice already includes the bedside add-on. */
  isBedside?: boolean;
  /** A bedside scan's add-on as charged (ADR-144) — the service's bedside price unless the
   * counter changed it. */
  bedsideAmount?: number;
  /** The consultant's part of bedsideAmount (ADR-144): the amount less the hospital's share in
   * Masters. Unset on bedside lines billed before ADR-144 — reports then use the service's
   * bedside doctor's share. */
  bedsideDoctorCharge?: number;
  /** One unit's cost as Masters had it when the line was billed (ADR-153) — the consultant's
   * share for a consultation, the doctor's share + running cost for a scan, the running cost for
   * a lab test or package, the cost price otherwise. Reports use it instead of today's Masters, so
   * a later Masters edit doesn't change days already billed. Unset when Masters had no cost then
   * (or on an older line the fill couldn't cost): reports read Masters, as before. */
  unitCost?: number;
  /** The doctor's share inside unitCost; the rest is running cost. A scan's (ADR-153), or a
   * procedure's doctor's charge (ADR-161). */
  unitDoctorShare?: number;
  /** Lab lines only (ADR-286): the hospital's fixed percentage of the charge, kept at billing, and
   * the outside lab that gets the rest (undefined for our own lab). No percentage when Masters had
   * none then: the Lab Collection report reads Masters. */
  hospitalSharePercent?: number;
  outsideLabId?: string;
  /** Procedures only (ADR-161): the doctor's charge entered at billing for a procedure that
   * takes one. Added on top of the procedure's price, so unitPrice already includes it, and all
   * of it is the doctor's. */
  doctorCharge?: number;
  /** ADR-162: an "Others - Specify" procedure, injection or scan's name, typed at the counter —
   * such a line has no serviceId. */
  customServiceName?: string;
  /** ADR-162: an "Others" line's running cost as entered — sent when the bill is saved; a saved
   * line keeps it inside unitCost (with the doctor's charge as unitDoctorShare). */
  runningCost?: number;
  quantity: number;
  unitPrice: number;
  discount: number;
  discountApproved: boolean;
  /** Username of the Super Admin who approved this line's discount (ADR-109). */
  discountApprovedBy?: string;
  paymentStatus: PaymentStatus;
  total: number;
  /** ADR-200: a Consultation line's OPD token ("R-3" / "P-1", ADR-199), as the bill list and a
   * single bill read it from the visit. Unset on other lines and until the fee is paid. */
  tokenLabel?: string;
  tokenQueue?: OpdTokenQueue;
}

/** One department/consultant pairing on the visit behind a recent bill. */
export interface RecentBillConsultant {
  departmentId: string;
  consultantId: string;
}

/**
 * One row of the Patient Billing page's "Recent Patient Bills" table — the latest N bills
 * across every patient, composed with the demographic/visit context (age, gender, contact,
 * registration type, consultant(s)) the Billing API's `/invoices/recent` endpoint already
 * joins in. Fields beyond invoice/patient identity come back undefined (never an error) when
 * the source patient or visit record can no longer be resolved — see
 * HMS.Modules.Billing.Contracts.RecentPatientBillResponse's own doc comment.
 */
export interface RecentBill {
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  age?: number;
  gender?: string;
  contactNumber?: string;
  /** OP/IP/Emergency/DayCare/Observation — the visit's own encounter type, i.e. the patient's
   * registration type for that visit. */
  registrationType?: string;
  consultants: RecentBillConsultant[];
  appointmentDateTime: string;
  /** The bill's approved discount (ADR-109/111) — `netAmount` is already net of it. */
  totalDiscount: number;
  netAmount: number;
  paymentStatus: PaymentStatus;
  isVoided: boolean;
  /** Voided by an approved OP bill revert request (ADR-106) rather than a plain void. */
  isReverted: boolean;
  /** The bill's latest discount request (ADR-109); undefined when none was raised. */
  discountStatus?: InvoiceDiscountRequestStatus;
}

/** One payment as money actually received (ADR-125) — the Collection Summary's raw row. */
export interface CollectionPayment {
  paymentId: string;
  /** When it was taken (ISO, UTC). */
  paidAt: string;
  amount: number;
  /** Cash / Card / Upi / BankTransfer. */
  method: string;
  referenceNumber?: string;
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  /** The visit's encounter type (OP/IP/Emergency/DayCare/Observation), when known. */
  encounterType?: string;
  /** The bill line this payment was for. */
  item: BillingItem;
  /** Counter, IP advance, or a bill line paid from an IP advance (ADR-257). */
  source: CollectionSource;
}

/** The bill for one visit — totals are always derived from `items`, never stored independently. */
export interface Billing {
  id: string;
  /** Human-readable business identifier (e.g. "INV-2026-000001"). Prefer this for display;
   * `id` remains the routing/API key. */
  invoiceNumber?: string;
  patientId: string;
  visitId: string;
  /**
   * Patient name/UHID snapshotted at billing time — not a live join to the patient record.
   * An invoice should keep showing who it was billed to at the time, even if the patient's
   * demographic record is edited later (see docs/DecisionLog.md ADR-008 on billing/edit scope).
   */
  patientName: string;
  patientUhid: string;
  createdAt: string;
  items: BillingItem[];
  grossAmount: number;
  totalDiscount: number;
  netAmount: number;
  isVoided: boolean;
  voidedAt?: string;
  voidReason?: string;
  /** Voided by an approved OP bill revert request (ADR-106) rather than a plain void. */
  isReverted: boolean;
  /** The bill's latest discount request (ADR-109); undefined when none was raised. While Pending
   * the bill can't be paid. */
  discountStatus?: InvoiceDiscountRequestStatus;
  /** The visit's OP No, present only on the create/record-payment result that paid its
   * consultation fee (ADR-103) — never on an invoice read back later. */
  opNumber?: string;
  /** The visit's OPD tokens ("R-3" / "P-1", ADR-199), present only on a save/record-payment/edit
   * result once a consultation fee is paid — never on an invoice read back later. */
  tokens?: OpdToken[];
  /** The visit's encounter type (OP/IP/Emergency/DayCare/Observation) — set on invoices read
   * from the paged list only (ADR-121), which is what every Finance report loads. */
  encounterType?: string;
  /** Name of the staff member who made the bill, printed as "Billed by" (ADR-264) — set when one
   * bill is read or saved, not on lists. */
  billedByName?: string;
}
