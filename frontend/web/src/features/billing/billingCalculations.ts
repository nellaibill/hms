import {
  resolveDiagnosticPackageCostPrice,
  resolveDiagnosticPackageLabel,
  resolveDiagnosticRateOption,
  resolveDiagnosticServiceCost,
  resolveDiagnosticServiceCostPrice,
  resolveDiagnosticServiceLabel,
} from '@/features/diagnostics';
import { resolveConsultantCharge, resolveDiagnosticTestCost, resolveRecordCostPrice, resolveRecordLabel, resolveRecordShortLabel } from '@/features/masters';
import { isConsultationEntryActive, isLaboratoryEntryActive, isServiceEntryActive, isSimpleServiceEntryActive } from './billingActivity';
import { isOthersServiceId, othersServiceLabel } from './billingCatalog';
import { linesSignature, type DiscountableLine } from './billingDiscount';
import type {
  BillingFormValues,
  ConsultationBillingFormValues,
  LaboratoryBillingRowFormValues,
  ServiceBillingCategory,
  ServiceBillingRowFormValues,
  SimpleServiceBillingCategory,
  SimpleServiceBillingRowFormValues,
} from './billingValidation';
import type { BillingItem, BillingType, PaymentStatus } from './types';

export function formatCurrency(amount: number): string {
  // A refund (ADR-224) reads "-₹300", not "₹-300".
  const rounded = Math.round(amount);
  return `${rounded < 0 ? '-' : ''}₹${Math.abs(rounded).toLocaleString('en-IN')}`;
}

/** "INV-2026-255" → "255" for report tables and printouts (ADR-127). The number comes from one
 * sequence that never restarts, so it alone is unique. Bills made before ADR-173 had leading zeros
 * ("INV-2026-000255"); those are dropped too. Any other format is returned unchanged. */
export function formatShortInvoiceNumber(invoiceNumber: string): string {
  const match = /^INV-\d{4}-0*(\d+)$/.exec(invoiceNumber);
  return match ? match[1] : invoiceNumber;
}

/** A bill's place in the invoice sequence: "INV-2026-255" → 255. The sequence never restarts
 * (ADR-173), so the number alone puts bills in the order they were made. Null for any other
 * format. */
export function invoiceSequenceNumber(invoiceNumber: string | undefined): number | null {
  const match = invoiceNumber ? /^INV-\d{4}-0*(\d+)$/.exec(invoiceNumber) : null;
  return match ? Number(match[1]) : null;
}

/** An invoice with several line items has one status only once every item is Paid — any Pending item keeps the whole invoice Pending, matching how the Ledger and its filter should read it. */
export function getOverallPaymentStatus(items: BillingItem[]): PaymentStatus {
  return items.length > 0 && items.every((item) => item.paymentStatus === 'Paid') ? 'Paid' : 'Pending';
}

export interface BillingSummaryLine {
  billingType: BillingType;
  label: string;
  charge: number;
  discount: number;
  net: number;
  /** How many active (non-empty) entries make up this line. */
  count: number;
  active: boolean;
}

export interface BillingSummary {
  lines: BillingSummaryLine[];
  grossTotal: number;
  discountTotal: number;
  netTotal: number;
}

/** Radiology/Procedure only now — Laboratory forked to its own row shape/schema
 * (billingValidation.ts's laboratoryBillingSchema), handled explicitly below. */
const SERVICE_LABELS: Record<ServiceBillingCategory, string> = {
  radiology: 'Radiology',
  procedure: 'Procedure',
};

const SERVICE_BILLING_TYPES: Record<ServiceBillingCategory, BillingType> = {
  radiology: 'Radiology',
  procedure: 'Procedure',
};

/** Injection/File — same idea as SERVICE_LABELS/SERVICE_BILLING_TYPES above, for the two
 * no-consultant categories (simpleServiceBillingSchema). */
const SIMPLE_SERVICE_LABELS: Record<SimpleServiceBillingCategory, string> = {
  injection: 'Injection',
  file: 'File',
};

const SIMPLE_SERVICE_BILLING_TYPES: Record<SimpleServiceBillingCategory, BillingType> = {
  injection: 'Injection',
  file: 'File',
};

/** Generic over any row shape carrying `charge`/`quantity`/`discount` — reused for both Consultation rows and the three Service-category row shapes, which otherwise differ (departmentId+consultationTypeId vs. serviceId). */
function summarizeRows<T extends { charge: number; quantity: number; discount: number }>(rows: T[], isActive: (row: T) => boolean) {
  const activeRows = rows.filter(isActive);
  const charge = activeRows.reduce((sum, row) => sum + row.charge * row.quantity, 0);
  const discount = activeRows.reduce((sum, row) => sum + row.discount, 0);
  return { charge, discount, count: activeRows.length };
}

/** Turns a {charge, discount, count} summary into a full BillingSummaryLine. */
function toSummaryLine(billingType: BillingType, label: string, summary: { charge: number; discount: number; count: number }): BillingSummaryLine {
  return {
    billingType,
    label,
    charge: summary.charge,
    discount: summary.discount,
    net: Math.max(summary.charge - summary.discount, 0),
    count: summary.count,
    active: summary.count > 0,
  };
}

/** Recomputed from current form values on every change — never cached, so it can't drift out of sync with the cards. */
export function summarizeBilling(values: BillingFormValues): BillingSummary {
  // Explicit Consultation/Radiology/Laboratory/Procedure order (matches the cards) — Laboratory
  // sits between Radiology and Procedure here even though it's summarized separately from the
  // SERVICE_LABELS-driven categories below, since its row shape (itemType/itemId) differs.
  const lines: BillingSummaryLine[] = [
    toSummaryLine('Consultation', 'Consultation', summarizeRows(values.consultation, isConsultationEntryActive)),
    toSummaryLine('Radiology', SERVICE_LABELS.radiology, summarizeRows(values.radiology, isServiceEntryActive)),
    toSummaryLine('Laboratory', 'Laboratory', summarizeRows(values.laboratory, isLaboratoryEntryActive)),
    toSummaryLine('Procedure', SERVICE_LABELS.procedure, summarizeRows(values.procedure, isServiceEntryActive)),
    toSummaryLine('Injection', SIMPLE_SERVICE_LABELS.injection, summarizeRows(values.injection, isSimpleServiceEntryActive)),
    toSummaryLine('File', SIMPLE_SERVICE_LABELS.file, summarizeRows(values.file, isSimpleServiceEntryActive)),
  ];

  // The bill discount (ADR-109) sits outside the rows — fold each line's share into its
  // category, so every total below includes it.
  const rowDiscountById = new Map(toUndiscountedBillingItems(values).map((item) => [item.id, item.discount]));
  for (const item of toBillingItems(values)) {
    const share = item.discount - (rowDiscountById.get(item.id) ?? 0);
    const line = lines.find((candidate) => candidate.billingType === item.billingType);
    if (line && share > 0) {
      line.discount += share;
      line.net = Math.max(line.charge - line.discount, 0);
    }
  }

  const activeLines = lines.filter((line) => line.active);
  const grossTotal = activeLines.reduce((sum, line) => sum + line.charge, 0);
  const discountTotal = activeLines.reduce((sum, line) => sum + line.discount, 0);
  const netTotal = Math.max(grossTotal - discountTotal, 0);

  return { lines, grossTotal, discountTotal, netTotal };
}

function consultationRowToBillingItem(entry: ConsultationBillingFormValues, index: number, paymentStatus: PaymentStatus): BillingItem {
  return {
    id: `consultation-${index}`,
    billingType: 'Consultation',
    departmentId: entry.departmentId,
    consultantId: entry.consultantId,
    serviceId: entry.consultationTypeId,
    quantity: entry.quantity,
    unitPrice: entry.charge,
    discount: entry.discount,
    discountApproved: entry.discountApproved,
    discountApprovedBy: entry.discountApprovedBy || undefined,
    paymentStatus,
    total: Math.max(entry.quantity * entry.charge - entry.discount, 0),
  };
}

function serviceRowToBillingItem(
  category: ServiceBillingCategory,
  entry: ServiceBillingRowFormValues,
  index: number,
  paymentStatus: PaymentStatus,
): BillingItem {
  return {
    id: `${category}-${index}`,
    billingType: SERVICE_BILLING_TYPES[category],
    consultantId: entry.consultantId,
    serviceId: entry.serviceId,
    // ADR-140: a radiology line keeps the rate option billed and whether it was at the bedside.
    ...(category === 'radiology'
      ? {
          rateOptionId: entry.rateOptionId || undefined,
          rateOptionName: entry.rateOptionId ? resolveDiagnosticRateOption(entry.serviceId, entry.rateOptionId)?.name : undefined,
          isBedside: entry.isBedside || undefined,
          // ADR-144: the add-on as charged, and the consultant's part of it (above the hospital's
          // share). The server works the split out again from Masters when the bill is saved.
          ...(entry.isBedside
            ? { bedsideAmount: entry.bedsideAmount, bedsideDoctorCharge: Math.max(entry.bedsideAmount - entry.bedsideHospitalShare, 0) }
            : {}),
        }
      : {}),
    // ADR-161: a procedure that takes a doctor's charge keeps it; `charge` already includes it.
    ...(category === 'procedure' && entry.takesDoctorCharge ? { doctorCharge: entry.doctorCharge ?? 0 } : {}),
    // ADR-162: an "Others - Specify" procedure or scan — its typed name, and the amounts entered.
    ...(isOthersServiceId(entry.serviceId)
      ? { serviceId: undefined, customServiceName: entry.customName.trim(), runningCost: entry.runningCost ?? 0, doctorCharge: entry.doctorCharge ?? 0 }
      : {}),
    quantity: entry.quantity,
    unitPrice: entry.charge,
    discount: entry.discount,
    discountApproved: entry.discountApproved,
    discountApprovedBy: entry.discountApprovedBy || undefined,
    paymentStatus,
    total: Math.max(entry.quantity * entry.charge - entry.discount, 0),
  };
}

function simpleServiceRowToBillingItem(
  category: SimpleServiceBillingCategory,
  entry: SimpleServiceBillingRowFormValues,
  index: number,
  paymentStatus: PaymentStatus,
): BillingItem {
  return {
    id: `${category}-${index}`,
    billingType: SIMPLE_SERVICE_BILLING_TYPES[category],
    // ADR-191: an injection is billed under a consultant, as a scan is; a file line has none.
    consultantId: entry.consultantId || undefined,
    serviceId: entry.serviceId,
    // ADR-162: an "Others - Specify" injection — its typed name and running cost (no doctor).
    ...(isOthersServiceId(entry.serviceId) ? { serviceId: undefined, customServiceName: entry.customName.trim(), runningCost: entry.runningCost ?? 0 } : {}),
    quantity: entry.quantity,
    unitPrice: entry.charge,
    discount: entry.discount,
    discountApproved: entry.discountApproved,
    discountApprovedBy: entry.discountApprovedBy || undefined,
    paymentStatus,
    total: Math.max(entry.quantity * entry.charge - entry.discount, 0),
  };
}

/**
 * Laboratory's own row -> BillingItem mapping — this is where a row's itemType/itemId splits
 * into serviceId/packageId for the API (see apiBillingRepository.ts's toCreateRequest, which
 * passes both straight through to CreateInvoiceLineItemRequest): a 'service' row sets serviceId
 * and leaves packageId undefined (unchanged from how Laboratory always worked); a 'package' row
 * sets packageId and leaves serviceId undefined — the two are never both set on one row, so
 * every other place that already reads BillingItem.serviceId (describeBillingItem's Pharmacy
 * case, PatientDetails, etc.) keeps working unmodified for plain-service Laboratory lines.
 */
function laboratoryRowToBillingItem(entry: LaboratoryBillingRowFormValues, index: number, paymentStatus: PaymentStatus): BillingItem {
  return {
    id: `laboratory-${index}`,
    billingType: 'Laboratory',
    consultantId: entry.consultantId,
    serviceId: entry.itemType === 'service' ? entry.itemId : undefined,
    packageId: entry.itemType === 'package' ? entry.itemId : undefined,
    quantity: entry.quantity,
    unitPrice: entry.charge,
    discount: entry.discount,
    discountApproved: entry.discountApproved,
    discountApprovedBy: entry.discountApprovedBy || undefined,
    paymentStatus,
    total: Math.max(entry.quantity * entry.charge - entry.discount, 0),
  };
}

/**
 * Flattens the form's per-category shape into the normalized BillingItem[] model — only
 * entries actually in use produce a line, and every category (Consultation included) can
 * contribute more than one. Every produced line starts Pending here — the form itself requires
 * full payment before save (see billingValidation.ts's `payments`), but marking every item Paid
 * is something InvoiceService applies server-side once the save actually succeeds, not
 * something this pre-save preview does. Carries the bill discount (ADR-109) on each line it
 * covers, unless the bill has changed since it was applied (see isFormDiscountStale).
 */
export function toBillingItems(values: BillingFormValues): BillingItem[] {
  const items = toUndiscountedBillingItems(values);
  const discount = values.discount;
  if (!discount || discount.signature !== linesSignature(toDiscountableLines(items))) return items;

  const shareById = new Map(discount.allocations.map((allocation) => [allocation.lineId, allocation.amount]));
  return items.map((item) => {
    const share = shareById.get(item.id) ?? 0;
    if (share === 0) return item;
    const lineDiscount = item.discount + share;
    return { ...item, discount: lineDiscount, total: Math.max(item.quantity * item.unitPrice - lineDiscount, 0) };
  });
}

/** True when a bill discount was added but the bill has changed since (a line added, removed or
 * re-priced) — its per-line shares no longer fit, so it must be applied again before saving. */
export function isFormDiscountStale(values: BillingFormValues): boolean {
  if (!values.discount) return false;
  return values.discount.signature !== linesSignature(toDiscountableLines(toUndiscountedBillingItems(values)));
}

/** The form's bill lines as the discount dialog lists them — id, name and charge before discount. */
export function toDiscountableLines(items: BillingItem[]): DiscountableLine[] {
  return items.map((item) => ({
    id: item.id,
    label: `${item.billingType} — ${describeBillingItem(item).serviceLabel}`,
    amount: item.quantity * item.unitPrice,
    approver: discountApproverFor(item),
  }));
}

/** The consultant who decides a line's discount (ADR-111) — their name, for their consultation
 * fee; undefined for every other line, which the Super Admin decides. Mirrors the server's
 * InvoiceDiscountRequest.ApproverConsultantFor. */
export function discountApproverFor(item: Pick<BillingItem, 'billingType' | 'consultantId'>): string | undefined {
  return item.billingType === 'Consultation' && item.consultantId ? resolveRecordLabel('consultant', item.consultantId) : undefined;
}

/** toBillingItems without the bill discount — the lines exactly as the category cards hold them. */
export function toUndiscountedBillingItems(values: BillingFormValues): BillingItem[] {
  const items: BillingItem[] = [];

  values.consultation.forEach((entry, index) => {
    if (!isConsultationEntryActive(entry)) return;
    items.push(consultationRowToBillingItem(entry, index, 'Pending'));
  });

  (Object.keys(SERVICE_LABELS) as ServiceBillingCategory[]).forEach((category) => {
    values[category].forEach((row, index) => {
      if (!isServiceEntryActive(row)) return;
      items.push(serviceRowToBillingItem(category, row, index, 'Pending'));
    });
  });

  values.laboratory.forEach((row, index) => {
    if (!isLaboratoryEntryActive(row)) return;
    items.push(laboratoryRowToBillingItem(row, index, 'Pending'));
  });

  (Object.keys(SIMPLE_SERVICE_LABELS) as SimpleServiceBillingCategory[]).forEach((category) => {
    values[category].forEach((row, index) => {
      if (!isSimpleServiceEntryActive(row)) return;
      items.push(simpleServiceRowToBillingItem(category, row, index, 'Pending'));
    });
  });

  return items;
}

export interface BillingItemDescription {
  serviceLabel: string;
  consultantName: string;
}

/**
 * A saved BillingItem only stores Masters/diagnostics ids (department/service/package/
 * consultant) — this resolves them back to display names for read-only views like the patient
 * detail page, via one of two synchronous id->label caches: the Masters engine's
 * (registry.ts's resolveRecordLabel, for Consultation/Procedure, which still read the old
 * DiagnosticTest catalog) or the standalone diagnostics one (referenceCache.ts's
 * resolveDiagnosticServiceLabel/resolveDiagnosticPackageLabel, for Radiology/Laboratory, which
 * now read the new typed DiagnosticService/DiagnosticPackage catalogs). Both are populated by a
 * priming query call somewhere in the calling page (see LaboratoryBillingCard/
 * RadiologyBillingCard/ConsultationBillingCard/InvoiceDetailCard/BillingSummaryCard/
 * PatientDetails) — falls back to the raw id until that query resolves, then self-corrects on
 * the next render.
 */
export function describeBillingItem(item: BillingItem): BillingItemDescription {
  // consultantId is cleared once a line is paid; billedConsultantId keeps the doctor (ADR-146),
  // so paid bills and receipts still name who was seen.
  const consultantId = item.consultantId ?? item.billedConsultantId;
  const consultantName = consultantId ? resolveRecordLabel('consultant', consultantId) : '—';

  // ADR-162: an "Others - Specify" procedure, injection or scan, named at the counter.
  if (item.customServiceName) {
    return { serviceLabel: othersServiceLabel(item.customServiceName), consultantName };
  }

  if (item.billingType === 'Consultation') {
    const departmentLabel = item.departmentId ? resolveRecordLabel('department', item.departmentId) : undefined;
    const typeLabel = item.serviceId ? resolveRecordLabel('consultationType', item.serviceId) : undefined;
    return {
      serviceLabel: [departmentLabel, typeLabel].filter(Boolean).join(' — ') || 'Consultation',
      consultantName,
    };
  }

  if (item.billingType === 'Pharmacy') {
    // Generated server-side only (DispenseService's best-effort billing step, ADR-028) — its
    // serviceId is already the full human-readable description ("Paracetamol 500mg (Batch
    // B-2026-001) × 4"), not a catalog id to resolve, and there's no consultant on a dispense.
    return { serviceLabel: item.serviceId ?? 'Pharmacy', consultantName: '—' };
  }

  if (item.billingType === 'InpatientCharge') {
    // Generated server-side only (IPDBillingService.GenerateFinalBillAsync, at discharge) —
    // same "serviceId is already the description" shape as Pharmacy above, no consultant.
    return { serviceLabel: item.serviceId ?? 'Inpatient Charge', consultantName: '—' };
  }

  if (item.billingType === 'Radiology' || item.billingType === 'Laboratory') {
    // Both now read the new typed DiagnosticService catalog (Radiology's data source swapped
    // from the old DiagnosticTest master — see hooks/useDiagnosticServices.ts). Laboratory can
    // additionally be a package line (packageId set, serviceId unset — see
    // laboratoryRowToBillingItem above).
    if (item.billingType === 'Laboratory' && item.packageId) {
      return { serviceLabel: resolveDiagnosticPackageLabel(item.packageId), consultantName };
    }
    const serviceLabel = item.serviceId ? resolveDiagnosticServiceLabel(item.serviceId) : item.billingType;
    return { serviceLabel: item.billingType === 'Radiology' ? withRateDetails(serviceLabel, item) : serviceLabel, consultantName };
  }

  // Procedure/Injection/File: serviceId is a DiagnosticTest id. A file line has no consultantId,
  // nor does an injection billed before ADR-191, so consultantName above is '—' for those.
  return {
    serviceLabel: item.serviceId ? resolveRecordLabel('diagnosticTest', item.serviceId) : item.billingType,
    consultantName,
  };
}

/** " × 2" after a bill line's service when more than one was billed (ADR-196, e.g. Digital X-ray
 * films), so a bill that shows only the line's amount still says how many it covers. Empty for
 * a single one. */
export function quantitySuffix(item: Pick<BillingItem, 'quantity'>): string {
  return item.quantity > 1 ? ` × ${item.quantity}` : '';
}

/**
 * The Service text in reports (ADR-127). A consultation shows its type's short name (e.g.
 * "Regular") without the department, which reports show in their own column or heading; every
 * other line reads as describeBillingItem has it.
 */
export function describeReportService(item: BillingItem): string {
  if (item.billingType === 'Consultation') {
    if (!item.serviceId) return 'Consultation';
    return consultationTypeReportLabel(item.serviceId);
  }
  return describeBillingItem(item).serviceLabel;
}

/** A consultation type as reports name it (ADR-127/194): its short name, or else the part of its
 * name after the last " - " ("Regular", "Priority"). The Consultation OP Report's Service filter
 * (ADR-242) lists its choices by the same name. */
export function consultationTypeReportLabel(consultationTypeId: string): string {
  const name = resolveRecordLabel('consultationType', consultationTypeId);
  const shortName = resolveRecordShortLabel('consultationType', consultationTypeId);
  return shortName !== name ? shortName : shortConsultationTypeLabel(name);
}

/**
 * A consultation type's name as reports show it when the type has no short name of its own
 * (ADR-194): only what follows its last " - ", so "Doctor's Consultation (In-house) - Regular"
 * reads "Regular" and "Doctor's Consultation (Visiting) - Priority" reads "Priority". A name with
 * no " - " shows as it is. A short name set in Masters is shown as it is, never cut.
 */
export function shortConsultationTypeLabel(name: string): string {
  const separator = name.lastIndexOf(' - ');
  const tail = separator < 0 ? '' : name.slice(separator + 3).trim();
  return tail || name;
}

/**
 * Resolves a BillingItem's per-unit CostPrice for profit reporting (features/reports/
 * profitReport.ts). A line that kept its cost from billing time (ADR-153, `unitCost`) uses that,
 * so editing Masters later doesn't change the reports of days already billed. Otherwise — a line
 * Masters had no cost for when billed — the same billingType branching as describeBillingItem
 * above, reading the same reference caches, but returning the numeric CostPrice instead of a
 * display label. The server works the stored cost out by the same rules (LineCostRules.cs).
 * Returns null (never a fabricated 0) whenever cost genuinely can't be attributed to this
 * line, so a report can distinguish "no cost data" from "confirmed zero cost" rather than
 * silently understating cost or overstating margin:
 *   - Pharmacy: no cost concept in this system yet (a dispense's cost lives in Products/
 *     batch data, a different domain) — always null.
 *   - Consultation: cost is what the *billed consultant* charges for that specific
 *     consultation type (Consultant.consultationTypeCharges, set on the Consultant Edit page)
 *     — genuinely different consultant to consultant for the same type, unlike every other
 *     billing type's cost, which lives on the service/type itself. Reads `billedConsultantId`
 *     (not `consultantId`) for the same reason the Consultant report groups by it — it survives
 *     payment. An explicit charge of 0 is real (a consultant who takes none of the fee), so
 *     resolveConsultantCharge returns it as-is rather than folding it into "unknown."
 *   - Laboratory package lines (packageId set): the package's own Running Cost, or else the
 *     total of its tests' running costs when every test has one — see
 *     resolveDiagnosticPackageCostPrice.
 *   - Everything else: null if serviceId is unset, the referenced record hasn't resolved
 *     into the cache yet, or its CostPrice is 0 ("not yet costed").
 */
export function resolveItemCostPrice(item: BillingItem): number | null {
  if (item.billingType === 'Pharmacy' || item.billingType === 'InpatientCharge') return null;
  if (typeof item.unitCost === 'number') return item.unitCost;

  // ADR-162: an "Others" item costs what was entered with it (a saved one keeps it in unitCost).
  if (item.customServiceName) {
    return typeof item.runningCost === 'number' ? item.runningCost + (item.billingType === 'Injection' ? 0 : (item.doctorCharge ?? 0)) : null;
  }

  if (item.billingType === 'Consultation') {
    return resolveConsultantCharge(item.billedConsultantId, item.serviceId);
  }

  if (item.billingType === 'Radiology') {
    // ADR-140: doctor's share + running cost of the rate billed, plus the bedside doctor's share
    // (ADR-144: the line's own, when it was billed with one).
    const cost = resolveDiagnosticServiceCost(item.serviceId, item.rateOptionId, item.isBedside, item.bedsideDoctorCharge);
    return cost === null ? null : cost.doctorShare + cost.runningCost;
  }

  if (item.billingType === 'Laboratory') {
    if (item.packageId) return resolveDiagnosticPackageCostPrice(item.packageId);
    return item.serviceId ? resolveDiagnosticServiceCostPrice(item.serviceId) : null;
  }

  // Procedure/Injection/File: serviceId is a DiagnosticTest id.
  const costPrice = item.serviceId ? resolveRecordCostPrice('diagnosticTest', item.serviceId) : null;
  if (item.billingType === 'Procedure') {
    // ADR-161: a procedure billed with a doctor's charge — its cost price is the running cost, and
    // the doctor's charge (added on top of the price) is the doctor's share of the cost.
    if (typeof item.doctorCharge === 'number') return costPrice === null ? null : costPrice + item.doctorCharge;
    // ADR-169: the procedure's doctor's share plus its running cost.
    const cost = resolveDiagnosticTestCost(item.serviceId);
    return cost === null ? null : cost.doctorShare + cost.runningCost;
  }
  if (item.billingType === 'Injection') {
    // ADR-172: an injection's doctor's share (most have none) plus its running cost.
    const cost = resolveDiagnosticTestCost(item.serviceId);
    return cost === null ? null : cost.doctorShare + cost.runningCost;
  }
  return costPrice;
}

/** "ANC - Growth Scan" -> "ANC - Growth Scan (LH, bedside)" for a radiology line billed at a rate
 * option and/or at the bedside (ADR-140). The option's name as billed wins over its current one. */
function withRateDetails(serviceLabel: string, item: Pick<BillingItem, 'serviceId' | 'rateOptionId' | 'rateOptionName' | 'isBedside'>): string {
  const optionName = item.rateOptionName || (item.rateOptionId ? resolveDiagnosticRateOption(item.serviceId, item.rateOptionId)?.name : undefined);
  const details = [optionName, item.isBedside ? 'bedside' : undefined].filter(Boolean);
  return details.length > 0 ? `${serviceLabel} (${details.join(', ')})` : serviceLabel;
}

/**
 * A line's per-unit cost split into the doctor's share and the hospital's running cost — what
 * resolveItemCostPrice adds together — for a scan (ADR-140), a procedure billed with a doctor's
 * charge (ADR-161), a procedure with a doctor's share (ADR-169) or an injection (ADR-172). As
 * billed when the line kept its cost (ADR-153), else from today's Masters. Null for every other
 * line, and when the cost isn't known. A procedure line billed before ADR-169 kept its cost
 * without a doctor's share: it has no split, so its whole cost stays the consultant's share, as
 * it was reported then (ADR-124). An injection line billed before ADR-172, or an "Others"
 * injection, has no doctor's share: all of its cost is the running cost (ADR-166).
 */
export function resolveItemCostSplit(item: BillingItem): { doctorShare: number; runningCost: number } | null {
  if (item.billingType === 'Procedure' && typeof item.doctorCharge === 'number') {
    const cost = resolveItemCostPrice(item);
    return cost === null ? null : { doctorShare: item.doctorCharge, runningCost: cost - item.doctorCharge };
  }
  if (item.billingType === 'Procedure') {
    if (typeof item.unitCost === 'number') {
      return typeof item.unitDoctorShare === 'number' ? { doctorShare: item.unitDoctorShare, runningCost: item.unitCost - item.unitDoctorShare } : null;
    }
    return resolveDiagnosticTestCost(item.serviceId);
  }
  if (item.billingType === 'Injection') {
    if (typeof item.unitCost === 'number') {
      const doctorShare = item.unitDoctorShare ?? 0;
      return { doctorShare, runningCost: item.unitCost - doctorShare };
    }
    if (item.customServiceName) return typeof item.runningCost === 'number' ? { doctorShare: 0, runningCost: item.runningCost } : null;
    return resolveDiagnosticTestCost(item.serviceId);
  }
  if (item.billingType !== 'Radiology') return null;
  if (typeof item.unitCost === 'number') {
    const doctorShare = item.unitDoctorShare ?? 0;
    return { doctorShare, runningCost: item.unitCost - doctorShare };
  }
  return resolveDiagnosticServiceCost(item.serviceId, item.rateOptionId, item.isBedside, item.bedsideDoctorCharge);
}
