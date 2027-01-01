import type { BillingType, Gender, InvoicePaymentStatus, PaymentMethod, Title, VisitType } from '../../enums';
import type { OpdToken, OpdTokenQueue } from '../patients/patientVisit';

/** Mirrors HMS.Modules.Billing.Contracts.CreateInvoiceLineItemRequest. */
export interface CreateInvoiceLineItemRequest {
  billingType: BillingType;
  departmentId?: string | null;
  consultantId?: string | null;
  serviceId?: string | null;
  /** App-level reference into Masters' DiagnosticPackage — set for a package line, null for a
   * plain service line. */
  packageId?: string | null;
  /** Radiology only (ADR-140): the rate option billed — null for the service's standard rate. */
  rateOptionId?: string | null;
  /** The rate option's name when billed (e.g. "LH"). */
  rateOptionName?: string | null;
  /** Radiology only (ADR-140): a bedside scan — unitPrice already includes the bedside add-on. */
  isBedside?: boolean;
  /** A bedside scan's add-on as charged (ADR-144), part of unitPrice. Null bills the service's
   * bedside price. Never below the hospital's share in Masters; the rest is the consultant's. */
  bedsideAmount?: number | null;
  /** Procedures only (ADR-161): the doctor's charge for a procedure that takes one at billing —
   * required for such a procedure (0 allowed), refused on any other line. Added on top of the
   * procedure's price, so unitPrice already includes it; all of it is the doctor's. */
  doctorCharge?: number | null;
  /** ADR-162: an "Others - Specify" procedure, injection or scan's typed name (no serviceId).
   * Comes with runningCost; a procedure or scan also with doctorCharge (an injection never).
   * unitPrice can't be less than runningCost + doctorCharge. */
  customServiceName?: string | null;
  runningCost?: number | null;
  quantity: number;
  unitPrice: number;
  /** The discount asked for on this line (ADR-109). The server decides whether it applies: a
   * Super Admin's applies straight away, anyone else's becomes a discount request and the line
   * stays at full price until a Super Admin approves it. */
  discount: number;
}

/** Mirrors HMS.Modules.Billing.Contracts.CreateInvoicePaymentRequest — one payment-method row. */
export interface CreateInvoicePaymentRequest {
  method: PaymentMethod;
  /** How much was tendered via this method. */
  amount: number;
  referenceNumber?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.CreateInvoiceRequest. */
export interface CreateInvoiceRequest {
  patientId: string;
  visitId: string;
  patientName: string;
  patientUhid: string;
  items: CreateInvoiceLineItemRequest[];
  /** Optional — when supplied, the whole invoice is paid in full at creation time. Null/undefined/
   * empty saves Pending, exactly like before this field existed. One row pays in full with a
   * single method (may tender more than the net total, with the excess treated as change and
   * not stored); more than one row is a split payment across methods and must add up to exactly
   * the net total. See Contracts/InvoiceContracts.cs. */
  payments?: CreateInvoicePaymentRequest[] | null;
  /** Required, with `discountValue` and `discountReason`, when any line has a discount (ADR-109).
   * Display only — the per-line discounts are what is applied. A non-Super Admin's discounted
   * bill must come without `payments`: it is saved unpaid until the discount is decided. */
  discountType?: InvoiceDiscountType;
  discountValue?: number;
  discountReason?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.PayInvoiceRequest — collects everything still owed on a
 * bill. Empty only when nothing is owed (a fully discounted bill). */
export interface PayInvoiceRequest {
  payments: CreateInvoicePaymentRequest[];
}

/** Mirrors HMS.Modules.Billing.Contracts.RecordPaymentRequest. */
export interface RecordPaymentRequest {
  method: PaymentMethod;
}

/** Mirrors HMS.Modules.Billing.Contracts.VoidInvoiceRequest. */
export interface VoidInvoiceRequest {
  reason: string;
}

/** One line of an edited bill (ADR-193) — mirrors HMS.Modules.Billing.Contracts.UpdateInvoiceLineItemRequest:
 * a line as at creation, plus `id`, the saved line it is (null for a line added in the edit). A
 * saved line left out is removed from the bill. */
export interface UpdateInvoiceLineItemRequest extends CreateInvoiceLineItemRequest {
  id?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.UpdateInvoiceRequest (ADR-193) — the bill as it should
 * now read. Paid bills: every saved line must come back as it was but for its consultant and
 * department — except a fully paid bill's lab tests (ADR-224), whose difference is settled by
 * `settlementMethod`. No discount is taken here. */
export interface UpdateInvoiceRequest {
  patientId: string;
  visitId: string;
  patientName: string;
  patientUhid: string;
  items: UpdateInvoiceLineItemRequest[];
  /** ADR-224: how the difference is settled when a paid bill's lab tests change — added tests
   * are paid and removed ones refunded by this method, dated the edit. Cash when left out. */
  settlementMethod?: PaymentMethod | null;
  /** The UPI reference, card slip or transfer number for `settlementMethod`. */
  settlementReference?: string | null;
  /** ADR-238: a discount given in the edit — each row's `discount`, entered as this type and
   * value with this reason, as on a new bill. A paid line's discount is refunded by
   * `settlementMethod` when it is applied. */
  discountType?: InvoiceDiscountType;
  discountValue?: number;
  discountReason?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceEditStatusResponse (ADR-193). */
export interface InvoiceEditStatusResponse {
  canEdit: boolean;
  reason?: string | null;
  /** The only thing stopping the edit is a completed scan on the bill (ADR-212): keep the Edit
   * button and show `reason` in a popup. */
  lockedByCompletedScan?: boolean;
  /** The only thing stopping the edit is a lab test the lab has completed (ADR-250): as with a
   * completed scan, keep the Edit button and show `reason` in a popup. */
  lockedByCompletedLab?: boolean;
  /** Something on the bill is paid: only consultants and the patient can change — except as
   * `paidLabTestsEditable` says. */
  amountsLocked: boolean;
  /** ADR-224: the whole bill is paid, so its lab tests can still be changed, added and removed,
   * the difference collected or refunded on the spot. Missing from an older API: false. */
  paidLabTestsEditable?: boolean;
  /** Lines whose sample the lab has collected: they can't be changed or removed, and the bill
   * can't move to another patient. Their consultant can still change. */
  labStartedLineIds: string[];
  /** ADR-262: the caller edits any day's bill (an Admin or a Super Admin), so the lines in
   * `labStartedLineIds` can still be changed and removed — their tests come off the lab's list,
   * results and all. The bill still can't move to another patient. Missing from an older API: false. */
  startedLabLinesEditable?: boolean;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceLineItemResponse. */
export interface InvoiceLineItemResponse {
  id: string;
  billingType: BillingType;
  departmentId?: string | null;
  consultantId?: string | null;
  /** Same value as `consultantId` at creation, but survives payment (unlike `consultantId`,
   * which the backend clears once paid) — for per-consultant revenue reporting. */
  billedConsultantId?: string | null;
  serviceId?: string | null;
  packageId?: string | null;
  rateOptionId?: string | null;
  rateOptionName?: string | null;
  isBedside?: boolean;
  /** ADR-144: the bedside add-on charged and the consultant's part of it — null unless isBedside;
   * bedsideDoctorCharge is also null on bedside lines billed before ADR-144. */
  bedsideAmount?: number | null;
  bedsideDoctorCharge?: number | null;
  /** ADR-153: one unit's cost as Masters had it when billed (the consultant's share for a
   * consultation), and for a scan the doctor's share inside it. Null when Masters had no cost
   * then, or on an older line the fill couldn't cost — reports read Masters for those. */
  unitCost?: number | null;
  /** The doctor's share inside unitCost: a scan's, or a procedure's doctor's charge (ADR-161). */
  unitDoctorShare?: number | null;
  /** ADR-286: a lab line's fixed split when billed — the hospital's percentage of the charge, and
   * the outside lab that gets the rest (null for our own lab). Both null when Masters had no
   * percentage then: the Lab Collection report reads Masters instead. */
  hospitalSharePercent?: number | null;
  outsideLabId?: string | null;
  /** ADR-161: a procedure's doctor's charge entered at billing (or an "Others" scan's,
   * ADR-162), already inside unitPrice. */
  doctorCharge?: number | null;
  /** ADR-162: an "Others - Specify" line's typed name; such a line has no serviceId. */
  customServiceName?: string | null;
  quantity: number;
  unitPrice: number;
  discount: number;
  discountApproved: boolean;
  discountApprovedBy?: string | null;
  paymentStatus: InvoicePaymentStatus;
  total: number;
  /** ADR-200: a Consultation line's OPD token ("R-3" / "P-1", ADR-199), from the visit's line
   * for the consultant billed. Null on other lines, and until the consultation fee is paid. */
  tokenLabel?: string | null;
  tokenQueue?: OpdTokenQueue | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceResponse. */
export interface InvoiceResponse {
  id: string;
  invoiceNumber: string;
  patientId: string;
  visitId: string;
  patientName: string;
  patientUhid: string;
  createdAt: string;
  items: InvoiceLineItemResponse[];
  grossAmount: number;
  totalDiscount: number;
  netAmount: number;
  paymentStatus: InvoicePaymentStatus;
  isVoided: boolean;
  voidedAt?: string | null;
  voidReason?: string | null;
  /** True when the void came from an approved OP bill revert request (ADR-106). */
  isReverted: boolean;
  /** The state of the bill's latest discount request (ADR-109); null when none was ever raised.
   * While Pending the bill can't be paid. */
  discountStatus?: InvoiceDiscountRequestStatus | null;
  /** The visit's OP No — set only on the create/record-payment response once the visit's
   * consultation fee is paid, which is when an OP visit gets its number (ADR-103). */
  opNumber?: string | null;
  /** The visit's OPD tokens ("R-3" / "P-1", ADR-199) — set only on the create/record-payment/
   * edit response once a consultation fee is paid, one per paid consultant; a token already
   * given comes back unchanged. */
  tokens?: OpdToken[] | null;
  /** The visit's encounter type, so the OP Report can keep only OP visits' bills (ADR-121).
   * Saved on the bill when it is made (ADR-134; IP for an IPD final bill); null when unknown. */
  encounterType?: VisitType | null;
  /** Name of the staff member who made the bill (ADR-264). Set on every response for a single
   * bill; null on lists, and when the bill has no recorded maker. */
  billedByName?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.CollectionPaymentResponse — one payment as money
 * actually received (ADR-125), with the bill line it paid for. */
export interface CollectionPaymentResponse {
  paymentId: string;
  /** When the payment was recorded (UTC ISO). */
  paidAt: string;
  amount: number;
  method: PaymentMethod;
  referenceNumber?: string | null;
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  encounterType?: VisitType | null;
  lineItem: InvoiceLineItemResponse;
  source: CollectionSource;
}

/** Mirrors HMS.Modules.Billing.Contracts.CollectionSource (ADR-257) — where a collection row's
 * money came from: taken at the counter; taken as an IP advance, on its own day, before any
 * bill (no invoiceId; invoiceNumber is the admission number); or a final-bill line paid from an
 * IP advance, already counted on the advance's day, so totals of money taken skip it. */
export type CollectionSource = 'Counter' | 'IpAdvance' | 'FromIpAdvance';

/** Mirrors HMS.Modules.Billing.Contracts.AccountCategory — the Accounts and Finance category a
 * bill is listed under (ADR-134). OP and IP split bills by encounter type; Lab is every bill with
 * a Laboratory line. */
export type AccountCategory = 'Op' | 'Ip' | 'Lab';

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceLabReportTimeResponse (ADR-270): a bill's lab
 * report time — when results were last saved on its lab order. */
export interface InvoiceLabReportTimeResponse {
  invoiceId: string;
  reportGeneratedAt: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceListQuery. */
export interface InvoiceListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  paymentStatus?: InvoicePaymentStatus;
  category?: AccountCategory;
  /** Only bills made at or after this instant (ISO), e.g. midnight IST of a report's From date (ADR-268). */
  createdFrom?: string;
  /** Only bills made before this instant (ISO), exclusive: midnight IST after a report's To date (ADR-268). */
  createdTo?: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.RecentBillConsultationResponse. */
export interface RecentBillConsultation {
  departmentId: string;
  consultantId: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.RecentPatientBillResponse — one row of the Patient
 * Billing page's "Recent Patient Bills" table. Age/gender/contact/registrationType/consultants
 * come back null/empty (never an error) when the source patient or visit record can't be
 * resolved — see the backend contract's own doc comment. */
export interface RecentPatientBill {
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  age?: number | null;
  gender?: Gender | null;
  contactNumber?: string | null;
  registrationType?: VisitType | null;
  consultants: RecentBillConsultation[];
  appointmentDateTime: string;
  totalDiscount: number;
  netAmount: number;
  paymentStatus: InvoicePaymentStatus;
  isVoided: boolean;
  isReverted: boolean;
  discountStatus?: InvoiceDiscountRequestStatus | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.ProcedureListItem — one row of the OPD Procedures
 * List tab. `serviceId`/`consultantId`/`departmentId` are typed as free-text strings (matching
 * InvoiceLineItem's own storage — not Guids/lookup ids) but hold Masters Guids in practice
 * (ServiceBillingCard.tsx's Procedure Billing form picks a real DiagnosticService/Consultant).
 * The ids are returned as-is; `serviceName`/`consultantName`/`departmentName` are resolved
 * alongside them by the backend for display — same id-plus-name shape as every other list item
 * in this codebase (e.g. OpdPatientListItem's departmentId/departmentName), so use the *Name
 * fields to render and the plain ids for anything that needs the real id (filtering, linking). */
export interface ProcedureListItem {
  invoiceId: string;
  invoiceLineItemId: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  serviceId?: string | null;
  serviceName?: string | null;
  consultantId?: string | null;
  consultantName?: string | null;
  /** Only set when this procedure had a department — Procedure Billing doesn't currently
   * collect one. */
  departmentId?: string | null;
  departmentName?: string | null;
  createdAt: string;
  paymentStatus: InvoicePaymentStatus;
  total: number;
}

/** Mirrors HMS.Modules.Billing.Contracts.ProcedureListQuery. `departmentId`/`consultantId`
 * filter against the same free-text strings ProcedureListItem carries, not Guids. */
export interface ProcedureListQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  from?: string;
  to?: string;
  departmentId?: string;
  consultantId?: string;
  paymentStatus?: InvoicePaymentStatus;
}

/** Mirrors HMS.Modules.Billing.Contracts.RadiologyBillingStatus — where a billed scan's bill
 * stands on the Radiology list (ADR-210): OnHold while a discount on it awaits approval,
 * Cancelled once the bill is voided or reverted. */
export type RadiologyBillingStatus = 'NotPaid' | 'Paid' | 'OnHold' | 'Cancelled';

/** Mirrors HMS.Modules.Billing.Contracts.RadiologyListItem — one billed scan (a Radiology bill
 * line) on the Radiology page's list (ADR-210). The patient's title/name/age/gender/phone come
 * from the patient's record and are unset when it couldn't be read (`patientName`, the name on
 * the bill, stands in). `serviceName` is the scan as billed (rate option and "bedside" in
 * brackets, or "Others - …"). No amounts: the list is for the scan room. */
export interface RadiologyListItem {
  invoiceId: string;
  invoiceLineItemId: string;
  invoiceNumber: string;
  /** The visit the scan was billed on: its label prints that visit's OP No, token and date (ADR-273). */
  visitId: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  patientTitle?: Title | null;
  patientFirstName?: string | null;
  patientLastName?: string | null;
  patientAge?: number | null;
  patientGender?: Gender | null;
  patientPhone?: string | null;
  serviceId?: string | null;
  serviceName?: string | null;
  /** The scan's Diagnostic Category; unset for an "Others" scan or a package. */
  categoryId?: string | null;
  consultantId?: string | null;
  consultantName?: string | null;
  departmentId?: string | null;
  departmentName?: string | null;
  /** When the scan was billed. */
  createdAt: string;
  billingStatus: RadiologyBillingStatus;
  /** ADR-211: when the scan was marked done (its label printed); unset while pending. */
  scanCompletedAt?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.RadiologyListQuery (ADR-210). `search` matches the
 * patient's name, UHID or phone, the bill number or the scan's name; `categoryId` is a
 * Diagnostic Category id; `consultantId` the billed (referring) consultant. */
export interface RadiologyListQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  categoryId?: string;
  consultantId?: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceRevertRequestStatus. */
export type InvoiceRevertRequestStatus = 'Pending' | 'Approved' | 'Rejected';

/** Mirrors HMS.Modules.Billing.Contracts.CreateInvoiceRevertRequest — the reason is required. */
export interface CreateInvoiceRevertRequest {
  reason: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.ApproveInvoiceRevertRequest. */
export interface ApproveInvoiceRevertRequest {
  notes?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.RejectInvoiceRevertRequest — notes are required. */
export interface RejectInvoiceRevertRequest {
  notes: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceRevertRequestResponse — an OP bill revert
 * request (ADR-106). Invoice number, patient and amounts are snapshotted when it was raised. */
export interface InvoiceRevertRequestResponse {
  id: string;
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  netAmount: number;
  /** What had been collected when the request was raised — the amount to refund on approval. */
  paidAmount: number;
  reason: string;
  status: InvoiceRevertRequestStatus;
  requestedBy?: string | null;
  requestedByName?: string | null;
  requestedAt: string;
  decidedBy?: string | null;
  decidedByName?: string | null;
  decidedAt?: string | null;
  decisionNotes?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceRevertStatusResponse — one invoice's revert state. */
export interface InvoiceRevertStatusResponse {
  canRequest: boolean;
  ineligibleReason?: string | null;
  /** The only thing stopping a request is a completed scan on the bill (ADR-212): keep the
   * Cancel button and show `ineligibleReason` in a popup. */
  lockedByCompletedScan?: boolean;
  /** The only thing stopping a request is a lab test the lab has completed (ADR-250): as with a
   * completed scan, keep the Cancel button and show `ineligibleReason` in a popup. */
  lockedByCompletedLab?: boolean;
  /** The caller is an Admin or a Super Admin (ADR-228): their cancellation applies at once, with
   * no approval asked for, whatever Settings → Billing Approvals says. */
  cancelsWithoutApproval?: boolean;
  /** Newest first. */
  requests: InvoiceRevertRequestResponse[];
}

/** Mirrors HMS.Modules.Billing.Contracts.CancelledBillResponse — one cancelled OP bill for the
 * Cancelled Bills report (ADR-188): an approved cancellation request with the bill it cancelled. */
export interface CancelledBillResponse {
  revertRequestId: string;
  invoiceId: string;
  invoiceNumber: string;
  /** When the bill was made; null only if the bill can no longer be found. */
  billedAt?: string | null;
  patientId: string;
  patientName: string;
  patientUhid: string;
  /** The bill's net amount when cancellation was asked for. */
  netAmount: number;
  /** What had been collected on the bill when it was cancelled — the refund owed. */
  refundedAmount: number;
  reason: string;
  requestedByName?: string | null;
  requestedAt: string;
  /** Who approved it — the requester themself when cancellation approval is off (autoApproved). */
  cancelledByName?: string | null;
  cancelledAt: string;
  decisionNotes?: string | null;
  /** Cancelled at once because cancellation approval is switched off (ADR-136). */
  autoApproved: boolean;
  /** The consultants the bill's lines were billed to, each once. */
  consultantIds: string[];
  /** The kinds of charge on the bill, each once. */
  billingTypes: BillingType[];
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceRevertRequestListQuery. */
export interface InvoiceRevertRequestListQuery {
  page?: number;
  pageSize?: number;
  status?: InvoiceRevertRequestStatus;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountRequestStatus — a request's, an approval
 * part's (never PartlyApproved), and an invoice's own `discountStatus` (its latest request).
 * Pending while any part waits; PartlyApproved when the parts were decided both ways (ADR-111).
 * Cancelled when the bill was voided while waiting. */
export type InvoiceDiscountRequestStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'PartlyApproved';

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountApproverType (ADR-111) — a consultation
 * fee's discount is decided by that consultant, every other line by the Super Admin. */
export type InvoiceDiscountApproverType = 'SuperAdmin' | 'Consultant';

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountType — how the counter entered it. */
export type InvoiceDiscountType = 'Amount' | 'Percent';

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountLineRequest. */
export interface InvoiceDiscountLineRequest {
  lineItemId: string;
  discount: number;
}

/** Mirrors HMS.Modules.Billing.Contracts.CreateInvoiceDiscountRequest — a discount on lines of an
 * existing unpaid bill (ADR-109). The reason is required. */
export interface CreateInvoiceDiscountRequest {
  discountType: InvoiceDiscountType;
  discountValue: number;
  reason: string;
  lines: InvoiceDiscountLineRequest[];
}

/** Mirrors HMS.Modules.Billing.Contracts.ApproveInvoiceDiscountRequest. */
export interface ApproveInvoiceDiscountRequest {
  notes?: string | null;
}

/** Mirrors HMS.Modules.Billing.Contracts.RejectInvoiceDiscountRequest — notes are required. */
export interface RejectInvoiceDiscountRequest {
  notes: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountRequestLineResponse — one discounted line,
 * snapshotted from the bill line when the request was raised. */
export interface InvoiceDiscountRequestLineResponse {
  lineItemId: string;
  billingType: BillingType;
  departmentId?: string | null;
  consultantId?: string | null;
  serviceId?: string | null;
  packageId?: string | null;
  quantity: number;
  unitPrice: number;
  /** quantity × unitPrice — the line's charge before this discount. */
  lineAmount: number;
  discount: number;
  /** The approval part (`InvoiceDiscountRequestResponse.approvals`) that decides this line. */
  approvalId: string;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountApprovalResponse — one approver's part of a
 * discount request and their decision (ADR-111). */
export interface InvoiceDiscountApprovalResponse {
  id: string;
  approverType: InvoiceDiscountApproverType;
  /** The consultant who decides this part; null for the Super Admin's part. */
  consultantId?: string | null;
  /** Pending, Approved, Rejected or Cancelled. */
  status: InvoiceDiscountRequestStatus;
  totalDiscount: number;
  decidedBy?: string | null;
  decidedByName?: string | null;
  decidedAt?: string | null;
  decisionNotes?: string | null;
  /** True when a Super Admin decided a consultant's part for them. */
  decidedOnBehalf: boolean;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountRequestResponse (ADR-109). */
export interface InvoiceDiscountRequestResponse {
  id: string;
  invoiceId: string;
  invoiceNumber: string;
  patientId: string;
  patientName: string;
  patientUhid: string;
  /** The whole bill's gross amount when the request was raised. */
  grossAmount: number;
  discountType: InvoiceDiscountType;
  discountValue: number;
  totalDiscount: number;
  /** Sum of the discounts in approved parts — what actually came off the bill. */
  approvedDiscount: number;
  reason: string;
  status: InvoiceDiscountRequestStatus;
  requestedBy?: string | null;
  requestedByName?: string | null;
  requestedAt: string;
  decidedBy?: string | null;
  decidedByName?: string | null;
  decidedAt?: string | null;
  decisionNotes?: string | null;
  /** ADR-238: set when the discount covers a paid line (given from Edit Bill) — the method that
   * line's discount is refunded by when it's approved. */
  refundMethod?: PaymentMethod | null;
  lines: InvoiceDiscountRequestLineResponse[];
  /** One part per approver — consultants' first, the Super Admin's last. */
  approvals: InvoiceDiscountApprovalResponse[];
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountStatusResponse — one invoice's discount state. */
export interface InvoiceDiscountStatusResponse {
  canRequest: boolean;
  ineligibleReason?: string | null;
  /** Newest first. */
  requests: InvoiceDiscountRequestResponse[];
}

/** Mirrors HMS.Modules.Billing.Contracts.ReasonSuggestionResponse — a reason this hospital has
 * given before (for a discount or a bill revert), offered as a suggestion; most-used first. */
export interface ReasonSuggestion {
  reason: string;
  timesUsed: number;
}

/** Mirrors HMS.Modules.Billing.Contracts.InvoiceDiscountRequestListQuery — `status` filters the
 * request for the Super Admin's list, the caller's own part for a consultant's list. */
export interface InvoiceDiscountRequestListQuery {
  page?: number;
  pageSize?: number;
  status?: InvoiceDiscountRequestStatus;
}
