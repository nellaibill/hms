import type {
  AccountCategory,
  CreateInvoicePaymentRequest,
  CreateInvoiceRequest as CreateInvoiceRequestDto,
  InvoiceDiscountLineRequest,
  InvoiceDiscountType,
  InvoiceListQuery as InvoiceListQueryDto,
  InvoiceResponse as InvoiceResponseDto,
  PaginationMeta,
  RecentPatientBill as RecentPatientBillDto,
  UpdateInvoiceRequest,
} from '@hms/shared';
import { billingApi } from '@/services/apiClient';
import type { BillingFormValues } from './billingValidation';
import { isFormDiscountStale, toBillingItems } from './billingCalculations';
import type { Billing, BillingItem, CollectionPayment, PaymentStatus, RecentBill } from './types';

/** Real, database-backed repository (HMS.Modules.Billing). */

export interface PatientDisplaySnapshot {
  name: string;
  uhid: string;
}

export interface BillingListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  paymentStatus?: PaymentStatus;
  /** Only this Accounts and Finance category's bills (ADR-134). */
  category?: AccountCategory;
}

export interface PagedBillings {
  items: Billing[];
  meta: PaginationMeta;
}

function fromItemDto(item: InvoiceResponseDto['items'][number]): BillingItem {
  return {
    id: item.id,
    billingType: item.billingType,
    departmentId: item.departmentId ?? undefined,
    consultantId: item.consultantId ?? undefined,
    billedConsultantId: item.billedConsultantId ?? undefined,
    serviceId: item.serviceId ?? undefined,
    packageId: item.packageId ?? undefined,
    rateOptionId: item.rateOptionId ?? undefined,
    rateOptionName: item.rateOptionName ?? undefined,
    isBedside: item.isBedside ?? false,
    bedsideAmount: item.bedsideAmount ?? undefined,
    bedsideDoctorCharge: item.bedsideDoctorCharge ?? undefined,
    unitCost: item.unitCost ?? undefined,
    unitDoctorShare: item.unitDoctorShare ?? undefined,
    hospitalSharePercent: item.hospitalSharePercent ?? undefined,
    outsideLabId: item.outsideLabId ?? undefined,
    doctorCharge: item.doctorCharge ?? undefined,
    customServiceName: item.customServiceName ?? undefined,
    quantity: item.quantity,
    unitPrice: item.unitPrice,
    discount: item.discount,
    discountApproved: item.discountApproved,
    discountApprovedBy: item.discountApprovedBy ?? undefined,
    paymentStatus: item.paymentStatus,
    total: item.total,
    tokenLabel: item.tokenLabel ?? undefined,
    tokenQueue: item.tokenQueue ?? undefined,
  };
}

function fromDto(dto: InvoiceResponseDto): Billing {
  return {
    id: dto.id,
    invoiceNumber: dto.invoiceNumber,
    patientId: dto.patientId,
    visitId: dto.visitId,
    patientName: dto.patientName,
    patientUhid: dto.patientUhid,
    createdAt: dto.createdAt,
    items: dto.items.map(fromItemDto),
    grossAmount: dto.grossAmount,
    totalDiscount: dto.totalDiscount,
    netAmount: dto.netAmount,
    isVoided: dto.isVoided,
    voidedAt: dto.voidedAt ?? undefined,
    voidReason: dto.voidReason ?? undefined,
    isReverted: dto.isReverted ?? false,
    discountStatus: dto.discountStatus ?? undefined,
    opNumber: dto.opNumber ?? undefined,
    tokens: dto.tokens ?? undefined,
    encounterType: dto.encounterType ?? undefined,
    billedByName: dto.billedByName ?? undefined,
  };
}

function toCreateRequest(patientId: string, visitId: string, values: BillingFormValues, patient: PatientDisplaySnapshot): CreateInvoiceRequestDto {
  // A stale discount never gets here (BillingSummaryCard won't save until it's redone), but if
  // one did, toBillingItems already leaves it off every line — so drop its details too.
  const discount = values.discount && !isFormDiscountStale(values) ? values.discount : null;
  return {
    patientId,
    visitId,
    patientName: patient.name,
    patientUhid: patient.uhid,
    items: toBillingItems(values).map((item) => ({
      billingType: item.billingType,
      departmentId: item.departmentId ?? null,
      consultantId: item.consultantId ?? null,
      serviceId: item.serviceId ?? null,
      packageId: item.packageId ?? null,
      rateOptionId: item.rateOptionId ?? null,
      rateOptionName: item.rateOptionName ?? null,
      isBedside: item.isBedside ?? false,
      // ADR-144: the server splits it into the hospital's and the consultant's share.
      bedsideAmount: item.isBedside ? (item.bedsideAmount ?? null) : null,
      // ADR-161: already inside unitPrice; the server checks the procedure takes one. An "Others"
      // scan has one too (ADR-162).
      doctorCharge: item.billingType === 'Procedure' || (item.billingType === 'Radiology' && item.customServiceName) ? (item.doctorCharge ?? null) : null,
      // ADR-162: an "Others - Specify" line's typed name and running cost.
      customServiceName: item.customServiceName ?? null,
      runningCost: item.customServiceName ? (item.runningCost ?? 0) : null,
      quantity: item.quantity,
      unitPrice: item.unitPrice,
      // Includes this line's share of a bill discount (ADR-109) — the server decides whether it
      // applies now (Super Admin) or waits for approval.
      discount: item.discount,
    })),
    // billingValidation.ts's superRefine already guarantees every row has a method and the
    // rows add up to at least the net total whenever anything's billed (with any non-Cash
    // excess rejected, since only Cash can realistically hand back change) — non-null
    // assertion on method mirrors that same established guarantee already relied on elsewhere
    // in this file. None while a discount waits for approval: the bill is saved unpaid. Rows of
    // ₹0 carry nothing and the API refuses them, so they're dropped — a bill that comes to ₹0
    // (a free consultation, a 100% discount) is sent with an empty list, which the API settles.
    payments: discount?.needsApproval
      ? null
      : values.payments
          .filter((row) => row.amount > 0)
          .map((row) => ({ method: row.method!, amount: row.amount, referenceNumber: row.referenceNumber || null })),
    discountType: discount?.type,
    discountValue: discount?.value,
    discountReason: discount?.reason ?? null,
  };
}

function toListQueryDto(query: BillingListQuery): InvoiceListQueryDto {
  return {
    page: query.page,
    pageSize: query.pageSize,
    sort: query.sort,
    search: query.search,
    paymentStatus: query.paymentStatus,
    category: query.category,
  };
}

export async function listInvoices(query: BillingListQuery): Promise<PagedBillings> {
  const paged = await billingApi.getInvoices(toListQueryDto(query));
  return { items: paged.items.map(fromDto), meta: paged.meta };
}

function fromRecentBillDto(dto: RecentPatientBillDto): RecentBill {
  return {
    invoiceId: dto.invoiceId,
    invoiceNumber: dto.invoiceNumber,
    patientId: dto.patientId,
    patientName: dto.patientName,
    patientUhid: dto.patientUhid,
    age: dto.age ?? undefined,
    gender: dto.gender ?? undefined,
    contactNumber: dto.contactNumber ?? undefined,
    registrationType: dto.registrationType ?? undefined,
    consultants: dto.consultants.map((c) => ({ departmentId: c.departmentId, consultantId: c.consultantId })),
    appointmentDateTime: dto.appointmentDateTime,
    totalDiscount: dto.totalDiscount,
    netAmount: dto.netAmount,
    paymentStatus: dto.paymentStatus,
    isVoided: dto.isVoided,
    isReverted: dto.isReverted ?? false,
    discountStatus: dto.discountStatus ?? undefined,
  };
}

/** The latest `count` bills across every patient — fetched pre-limited from the server, not
 * paged/filtered client-side. Backs the Patient Billing page's "Recent Patient Bills" table. */
export async function getRecentBills(count = 10, category?: AccountCategory): Promise<RecentBill[]> {
  const dtos = await billingApi.getRecentBills(count, category);
  return dtos.map(fromRecentBillDto);
}

/** Under the API's limit of 200 bills a request, and short enough for a web address. */
const LAB_REPORT_TIMES_PER_REQUEST = 150;

/** ADR-270: each listed bill's lab report time, by bill id. A long list is asked for in parts. */
export async function getLabReportTimes(invoiceIds: string[]): Promise<Map<string, string>> {
  const requests: ReturnType<typeof billingApi.getLabReportTimes>[] = [];
  for (let start = 0; start < invoiceIds.length; start += LAB_REPORT_TIMES_PER_REQUEST) {
    requests.push(billingApi.getLabReportTimes(invoiceIds.slice(start, start + LAB_REPORT_TIMES_PER_REQUEST)));
  }
  const times = (await Promise.all(requests)).flat();
  return new Map(times.map((time) => [time.invoiceId, time.reportGeneratedAt]));
}

export async function getInvoiceById(id: string): Promise<Billing> {
  const dto = await billingApi.getInvoiceById(id);
  return fromDto(dto);
}

/** Returns null when every billing category was left blank — an empty bill isn't a record worth keeping (matches CreateInvoiceRequestValidator's server-side rejection of the same case). */
export async function createInvoice(
  patientId: string,
  visitId: string,
  values: BillingFormValues,
  patient: PatientDisplaySnapshot,
): Promise<Billing | null> {
  if (toBillingItems(values).length === 0) return null;

  const created = await billingApi.createInvoice(toCreateRequest(patientId, visitId, values, patient));
  return fromDto(created);
}

export async function recordPayment(billingId: string, itemId: string, method: 'Cash' | 'Card' | 'Upi' | 'BankTransfer'): Promise<Billing> {
  const updated = await billingApi.recordPayment(billingId, itemId, { method });
  return fromDto(updated);
}

/** Collects everything still owed on the bill in one go (ADR-109). `payments` may be empty only
 * when nothing is owed (a fully discounted bill). */
export async function payInvoice(billingId: string, payments: CreateInvoicePaymentRequest[]): Promise<Billing> {
  const updated = await billingApi.payInvoice(billingId, { payments });
  return fromDto(updated);
}

/** Asks for a discount on lines of a saved, unpaid bill — approved at once for a Super Admin. */
export async function requestInvoiceDiscount(
  billingId: string,
  request: { type: InvoiceDiscountType; value: number; reason: string; lines: InvoiceDiscountLineRequest[] },
) {
  return billingApi.requestInvoiceDiscount(billingId, {
    discountType: request.type,
    discountValue: request.value,
    reason: request.reason,
    lines: request.lines,
  });
}

/** Saves an edit of a saved bill (ADR-193); the result carries the visit's OP No when the edit
 * put the bill on a visit whose consultation is paid. */
export async function updateInvoice(billingId: string, request: UpdateInvoiceRequest): Promise<Billing> {
  const updated = await billingApi.updateInvoice(billingId, request);
  return fromDto(updated);
}

export async function voidInvoice(billingId: string, reason: string): Promise<Billing> {
  const updated = await billingApi.voidInvoice(billingId, { reason });
  return fromDto(updated);
}

export async function getInvoicesByPatientId(patientId: string): Promise<Billing[]> {
  const invoices = await billingApi.getInvoicesByPatientId(patientId);
  return invoices.map(fromDto);
}

/** Unpaginated, unfiltered — for report aggregation (features/reports). Walks every page at
 * the server's maximum page size (PagedRequest.MaxPageSize = 100) rather than fetching just
 * the first one, so a hospital with more than 100 invoices in a report's date range still
 * sees all of them — same "MaxPageSize silently truncates a single big-page request" fix
 * already applied elsewhere (masterStoreFactory.ts's getAll()). */
/** Payments taken in [from, to) — ISO instants (ADR-125). Each keeps its bill line in the same
 * BillingItem shape every other report uses, so cost lookups work unchanged. */
export async function getCollections(from: string, to: string): Promise<CollectionPayment[]> {
  const rows = await billingApi.getCollections(from, to);
  return rows.map((row) => ({
    paymentId: row.paymentId,
    paidAt: row.paidAt,
    amount: row.amount,
    method: row.method,
    referenceNumber: row.referenceNumber ?? undefined,
    invoiceId: row.invoiceId,
    invoiceNumber: row.invoiceNumber,
    patientId: row.patientId,
    patientName: row.patientName,
    patientUhid: row.patientUhid,
    encounterType: row.encounterType ?? undefined,
    item: fromItemDto(row.lineItem),
    source: row.source ?? 'Counter',
  }));
}

/** Every bill made from `createdFrom` (inclusive) to `createdTo` (exclusive), both ISO instants —
 * the profit reports' date range (ADR-268), fetched 100 at a time. It used to fetch every bill
 * the hospital had, whatever the dates. */
export async function getInvoicesForReport(createdFrom: string, createdTo: string): Promise<Billing[]> {
  const all: Billing[] = [];
  let page = 1;
  let totalPages = 1;
  do {
    const paged = await billingApi.getInvoices({ page, pageSize: 100, createdFrom, createdTo });
    all.push(...paged.items.map(fromDto));
    totalPages = paged.meta.totalPages;
    page++;
  } while (page <= totalPages);
  return all;
}

/**
 * Bills created at or after `fromIso` — paged newest first (the API's default order) and stopped
 * at the first page that reaches older bills, so a dashboard card for today fetches only today's
 * bills instead of every invoice.
 */
export async function getInvoicesSince(fromIso: string): Promise<Billing[]> {
  const from = Date.parse(fromIso);
  const recent: Billing[] = [];
  let page = 1;
  let totalPages = 1;
  do {
    const paged = await billingApi.getInvoices({ page, pageSize: 100 });
    const bills = paged.items.map(fromDto);
    recent.push(...bills.filter((bill) => Date.parse(bill.createdAt) >= from));
    if (bills.some((bill) => Date.parse(bill.createdAt) < from)) break;
    totalPages = paged.meta.totalPages;
    page++;
  } while (page <= totalPages);
  return recent;
}
