import { ApiError, effectiveConsultationFee, NetworkError, type Consultant, type InvoiceEditStatusResponse, type Patient, type UpdateInvoiceLineItemRequest } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { ArrowLeft, BadgePercent, Loader2, Pencil, Plus, Trash2, Undo2, X } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { SearchableSelect } from '@/components/ui/searchable-select';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { useToast } from '@/components/ui/toast-context';
import { useAuth } from '@/features/auth/AuthContext';
import { BILLING_PERMISSIONS } from '@/features/auth/billingPermissions';
import { usePatientVisitsQuery } from '@/features/patients/hooks/usePatientVisitsQuery';
import { hospitalDateOf } from '@/lib/hospitalTime';
import { useDiagnosticPackagesQuery, useDiagnosticServices } from '@/features/diagnostics';
import { resolveRecordLabel } from '@/features/masters';
import { consultantsApi, consultationTypesApi } from '@/services/apiClient';
import { describeBillingItem, discountApproverFor, formatCurrency } from '../billingCalculations';
import type { DiscountableLine } from '../billingDiscount';
import { issuedTokensText } from '../billTokens';
import { useDiagnosticTestServices } from '../hooks/useDiagnosticTestServices';
import { useBillingApprovalRules } from '../hooks/useBillingSettings';
import { useInvoiceEditStatusQuery, useUpdateInvoiceMutation } from '../hooks/useInvoiceEdit';
import { labItemOptions, labItemPrice, parseLabOptionValue, toLabOptionValue } from '../labItemOptions';
import { PAYMENT_METHOD_LABELS, PAYMENT_METHODS, type Billing, type BillingItem, type PaymentMethod } from '../types';
import { DiscountDialog, type DiscountDialogResult } from './DiscountDialog';
import { PatientPicker } from './PatientPicker';
import { LabCompletedDialog } from './LabCompletedDialog';
import { ScanCompletedDialog } from './ScanCompletedDialog';

/** A bill line as the dialog holds it while it's being edited. */
interface EditableLine {
  /** The saved line's id, or a made-up key for a lab test or file added in this edit. */
  key: string;
  /** The saved line; null for a lab test (ADR-224) or a file (ADR-229) added in this edit. */
  item: BillingItem | null;
  billingType: BillingItem['billingType'];
  /** The test or package billed — a lab line can take another (ADR-224). */
  serviceId: string | null;
  packageId: string | null;
  departmentId: string;
  consultantId: string;
  quantity: number;
  /** As billed — except an unpaid consultation moved to another consultant, which takes that
   * consultant's fee for its type (ADR-201), as the server checks. */
  unitPrice: number;
  removed: boolean;
}

interface BillPatient {
  id: string;
  name: string;
  uhid: string;
}

/** File charges are billed under no consultant (ADR-191); every other OP line names one. */
const hasConsultant = (line: EditableLine) => line.billingType !== 'File';

/** A consultation is always one; other lines can be billed more than once. */
const hasQuantity = (line: EditableLine) => line.billingType !== 'Consultation';

/** A saved lab line now billing another test or package (ADR-224). */
const testChanged = (line: EditableLine) =>
  line.item !== null && (line.serviceId !== (line.item.serviceId ?? null) || line.packageId !== (line.item.packageId ?? null));

/** Lines a fully paid bill can still add or remove, the difference settled on the spot: lab
 * tests (ADR-224) and File charges (ADR-229), as InvoiceService.SettlesOnPaidBill. */
const settlesOnPaidBill = (line: EditableLine) => line.billingType === 'Laboratory' || line.billingType === 'File';

const lineAmount = (line: EditableLine) => Math.max(line.unitPrice * line.quantity - (line.item?.discount ?? 0), 0);

/** The OP lines a discount can go on (ADR-238), as the server's InvoiceDiscountRules. */
const DISCOUNTABLE_TYPES: ReadonlySet<EditableLine['billingType']> = new Set(['Consultation', 'Radiology', 'Laboratory', 'Procedure', 'Injection', 'File']);

function describeSaveError(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof NetworkError) return 'Could not reach the server — the bill was NOT changed. Check your connection and try again.';
  return 'Something went wrong while saving the bill. Please try again.';
}

function visitLabel(visit: { createdAt: string; visitType: string; visitNumber?: string | null; consultations: { consultantId: string }[] }): string {
  const date = new Date(visit.createdAt).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: 'numeric', minute: '2-digit', hour12: true });
  const doctors = visit.consultations.map((consultation) => resolveRecordLabel('consultant', consultation.consultantId)).join(', ');
  return [date, visit.visitType, visit.visitNumber, doctors].filter(Boolean).join(' · ');
}

/** The line as the server should save it: as billed, with the consultant, department,
 * quantity and (on a lab line) test the dialog now has; a lab test added in the edit has no id.
 * An "Others" line's running cost is its stored cost less the doctor's part (ADR-162). */
function toRequestLine(line: EditableLine, discount: number): UpdateInvoiceLineItemRequest {
  const { item } = line;
  return {
    id: item?.id ?? null,
    billingType: line.billingType as UpdateInvoiceLineItemRequest['billingType'],
    departmentId: line.departmentId || null,
    consultantId: line.consultantId || null,
    serviceId: line.serviceId,
    packageId: line.packageId,
    rateOptionId: item?.rateOptionId ?? null,
    rateOptionName: item?.rateOptionName ?? null,
    isBedside: item?.isBedside ?? false,
    bedsideAmount: item?.isBedside ? (item.bedsideAmount ?? null) : null,
    doctorCharge: item?.doctorCharge ?? null,
    customServiceName: item?.customServiceName ?? null,
    runningCost: item?.customServiceName ? Math.max((item.unitCost ?? 0) - (item.unitDoctorShare ?? 0), 0) : null,
    quantity: line.quantity,
    unitPrice: line.unitPrice,
    discount,
  };
}

/** The full active consultant list — the same query (and cache) as useAllActiveConsultants, kept
 * whole here for each consultant's department and consultation types. */
function useActiveConsultants(): Consultant[] {
  const { data } = useQuery({
    queryKey: ['consultants', 'select-list', undefined],
    queryFn: () => consultantsApi.getConsultants({ pageSize: 100, isActive: true }),
  });
  return data?.items ?? [];
}

/** The active consultation types — the same query (and cache) as ConsultationTypeSelect — for a
 * type's fee when a consultation moves to a consultant without a fee of their own. */
function useConsultationTypeAmounts(): Map<string, number | null> {
  const { data } = useQuery({
    queryKey: ['consultationTypes', 'select-list'],
    queryFn: () => consultationTypesApi.getConsultationTypes({ pageSize: 100, isActive: true }),
  });
  return useMemo(() => new Map((data?.items ?? []).map((type) => [type.id, type.amount ?? null])), [data]);
}

interface EditBillDialogProps {
  billing: Billing;
  status: InvoiceEditStatusResponse;
  onClose: () => void;
  onSaved: (updated: Billing) => void;
}

/**
 * Edit Bill (ADR-193) — corrects a bill made today (any day for a Super Admin, ADR-223) in place,
 * keeping its number. Each line's
 * consultant can change, and the bill can move to another patient or visit. While nothing on
 * the bill is paid, a line's quantity can change and lines can be removed too; prices stay as
 * billed, from the Price List, so an edit is never a way round discount approval. A paid bill's
 * amounts are locked — except its lab tests on a fully paid bill (ADR-224): a test can be
 * swapped for another, added or removed, and the difference is collected or refunded on the
 * spot, by the method picked here. A File charge can be added or removed the same way (ADR-229),
 * so a File forgotten on a paid consultation bill goes on that bill — not on a second bill that
 * bills the consultation again. A Laboratory/Radiology line whose sample is collected can't be
 * changed or removed, and keeps the bill on its patient.
 */
export function EditBillDialog({ billing, status, onClose, onSaved }: EditBillDialogProps) {
  const mutation = useUpdateInvoiceMutation();
  const consultants = useActiveConsultants();
  const typeAmounts = useConsultationTypeAmounts();
  const labStarted = useMemo(() => new Set(status.labStartedLineIds), [status.labStartedLineIds]);
  // ADR-262: an Admin or a Super Admin can still change and remove a lab test whose sample is collected.
  const startedLinesEditable = status.startedLabLinesEditable === true;
  const amountsLocked = status.amountsLocked;
  // ADR-224: lab tests can change on an unpaid bill, and on a fully paid one with the difference settled.
  const labTestsEditable = !amountsLocked || status.paidLabTestsEditable === true;
  const { services: labServices } = useDiagnosticServices('Laboratory');
  const labPackagesQuery = useDiagnosticPackagesQuery({ isActive: true, pageSize: 200, sort: 'name' });
  const labPackages = useMemo(() => labPackagesQuery.data?.items ?? [], [labPackagesQuery.data]);
  const labOptions = useMemo(() => labItemOptions(labServices, labPackages), [labServices, labPackages]);
  const { services: fileServices } = useDiagnosticTestServices('File');
  const fileOptions = useMemo(
    () => fileServices.map((service) => ({ value: service.id, label: `${service.name} — ${formatCurrency(service.price)}`, keywords: service.name })),
    [fileServices],
  );
  const [addedCount, setAddedCount] = useState(0);
  const [settlementMethod, setSettlementMethod] = useState<PaymentMethod>('Cash');
  const [settlementReference, setSettlementReference] = useState('');
  // ADR-238: a discount given in the edit, each line's share keyed by the line's key.
  const { discountsDisabled, discountAppliesAtOnce } = useBillingApprovalRules();
  const [discount, setDiscount] = useState<DiscountDialogResult | null>(null);
  const [discountOpen, setDiscountOpen] = useState(false);

  const [lines, setLines] = useState<EditableLine[]>(() =>
    billing.items.map((item) => ({
      key: item.id,
      item,
      billingType: item.billingType,
      serviceId: item.serviceId ?? null,
      packageId: item.packageId ?? null,
      departmentId: item.departmentId ?? '',
      consultantId: item.consultantId ?? item.billedConsultantId ?? '',
      quantity: item.quantity,
      unitPrice: item.unitPrice,
      removed: false,
    })),
  );
  const [patient, setPatient] = useState<BillPatient>({ id: billing.patientId, name: billing.patientName, uhid: billing.patientUhid });
  // The visit picked for the bill; null lets the newest of the new patient's visits stand in
  // until one is picked (see `visitId` below).
  const [chosenVisitId, setChosenVisitId] = useState<string | null>(billing.visitId);
  const [pickingPatient, setPickingPatient] = useState(false);
  const [pickError, setPickError] = useState<string | null>(null);

  const { data: visits, isPending: visitsPending } = usePatientVisitsQuery(patient.id);
  const visitOptions = useMemo(
    () =>
      [...(visits ?? [])]
        .filter((visit) => visit.visitType === 'OP' || visit.visitType === 'Emergency')
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt)),
    [visits],
  );
  // A bill moved to another patient goes on that patient's visit from the bill's own day — today,
  // except when a Super Admin edits an older bill (ADR-223) — else their newest one.
  const billDay = hospitalDateOf(billing.createdAt);
  const defaultVisitId = (visitOptions.find((visit) => hospitalDateOf(visit.createdAt) === billDay) ?? visitOptions[0])?.visitId ?? patient.id;
  const visitId = chosenVisitId ?? defaultVisitId;
  // A bill with no registered visit carries the patient's own id (CreateInvoiceRequest.VisitId).
  const noVisitValue = patient.id;

  const keptLines = lines.filter((line) => !line.removed);
  /** The line's discount from the discount dialog — none once the line is removed, and never more
   * than its charge if the line changed since. */
  const discountOf = (line: EditableLine) => {
    const allocation = line.removed ? undefined : discount?.allocations.find((candidate) => candidate.lineId === line.key);
    return allocation ? Math.min(allocation.amount, line.unitPrice * line.quantity) : 0;
  };
  const discountTotal = keptLines.reduce((sum, line) => sum + discountOf(line), 0);
  // A line that is paid once saved: a paid line, or on a paid bill a lab test or file added or changed.
  const paidOnSave = (line: EditableLine) => amountsLocked && (line.item === null || testChanged(line) || line.item.paymentStatus === 'Paid');
  // A paid line's discount is refunded — now when it applies at once, else once it's approved.
  const refundDiscount = keptLines.filter(paidOnSave).reduce((sum, line) => sum + discountOf(line), 0);
  const pendingRefund = discountAppliesAtOnce ? 0 : refundDiscount;
  const netAmount = keptLines.reduce((sum, line) => sum + lineAmount(line) - (discountAppliesAtOnce ? discountOf(line) : 0), 0);
  const discountableLines: DiscountableLine[] = keptLines
    .filter((line) => DISCOUNTABLE_TYPES.has(line.billingType) && line.unitPrice * line.quantity > 0 && (line.item !== null || line.serviceId || line.packageId))
    .map((line) => ({
      id: line.key,
      label: lineLabel(line),
      amount: line.unitPrice * line.quantity,
      approver: discountApproverFor({ billingType: line.billingType, consultantId: line.consultantId }),
    }));
  const canDiscount = !discountsDisabled && discountableLines.length > 0;
  const patientChanged = patient.id !== billing.patientId;
  const testsChanged = lines.some((line) => line.item === null || testChanged(line) || (line.removed && settlesOnPaidBill(line)));
  const changed =
    discountTotal > 0 ||
    patientChanged ||
    visitId !== billing.visitId ||
    testsChanged ||
    lines.some(
      (line) =>
        line.item !== null &&
        (line.removed ||
          line.quantity !== line.item.quantity ||
          line.departmentId !== (line.item.departmentId ?? '') ||
          line.consultantId !== (line.item.consultantId ?? line.item.billedConsultantId ?? '')),
    );
  const missingConsultant = keptLines.some((line) => hasConsultant(line) && !line.consultantId);
  const missingTest = keptLines.some((line) => line.billingType === 'Laboratory' && !line.serviceId && !line.packageId);
  const missingFile = keptLines.some((line) => line.billingType === 'File' && line.item === null && !line.serviceId);
  const badQuantity = keptLines.some((line) => !Number.isInteger(line.quantity) || line.quantity < 1);
  // ADR-224/229: a paid bill whose lab tests or files change settles the difference now, and a
  // paid line's discount is refunded (ADR-238).
  const settles = amountsLocked && (testsChanged || refundDiscount > 0);
  const difference = netAmount - billing.netAmount;

  /** "Laboratory — HbA1C" — the line as the discount dialog lists it. */
  function lineLabel(line: EditableLine): string {
    if (line.billingType === 'Laboratory' && (line.serviceId || line.packageId)) {
      const value = line.serviceId ? toLabOptionValue('service', line.serviceId) : toLabOptionValue('package', line.packageId!);
      const option = labOptions.find((candidate) => candidate.value === value);
      if (option) return `Laboratory — ${option.label.split(' — ')[0]}`;
    }
    if (line.billingType === 'File' && line.item === null && line.serviceId) {
      const file = fileServices.find((service) => service.id === line.serviceId);
      if (file) return `File — ${file.name}`;
    }
    return line.item ? `${line.billingType} — ${describeBillingItem(line.item).serviceLabel}` : line.billingType;
  }

  function updateLine(key: string, patch: Partial<EditableLine>) {
    setLines((previous) => previous.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  }

  /** A lab line whose test can be swapped or removed now (ADR-224). */
  function testEditable(line: EditableLine) {
    return labTestsEditable && line.billingType === 'Laboratory' && !(line.item && labStarted.has(line.item.id) && !startedLinesEditable);
  }

  /** A File line that can be removed now, or was added in this edit (ADR-229). */
  function fileEditable(line: EditableLine) {
    return labTestsEditable && line.billingType === 'File';
  }

  function handleTestPicked(line: EditableLine, value: string) {
    const parsed = parseLabOptionValue(value);
    if (!parsed) return;
    const serviceId = parsed.itemType === 'service' ? parsed.itemId : null;
    const packageId = parsed.itemType === 'package' ? parsed.itemId : null;
    // Picking the billed test again puts it back as billed, at the price it was billed at.
    const asBilled = line.item !== null && serviceId === (line.item.serviceId ?? null) && packageId === (line.item.packageId ?? null);
    updateLine(line.key, {
      serviceId,
      packageId,
      unitPrice: asBilled && line.item ? line.item.unitPrice : labItemPrice(labServices, labPackages, parsed.itemType, parsed.itemId),
    });
  }

  function addLabTest() {
    // The new test goes to the bill's lab consultant, as the lab tests already on it.
    const consultantId = keptLines.find((line) => line.billingType === 'Laboratory')?.consultantId ?? '';
    setLines((previous) => [
      ...previous,
      { key: `new-${addedCount}`, item: null, billingType: 'Laboratory', serviceId: null, packageId: null, departmentId: '', consultantId, quantity: 1, unitPrice: 0, removed: false },
    ]);
    setAddedCount((count) => count + 1);
  }

  /** ADR-229: a File forgotten on the bill, at its Price List charge, under no consultant. */
  function addFile() {
    setLines((previous) => [
      ...previous,
      { key: `new-${addedCount}`, item: null, billingType: 'File', serviceId: null, packageId: null, departmentId: '', consultantId: '', quantity: 1, unitPrice: 0, removed: false },
    ]);
    setAddedCount((count) => count + 1);
  }

  function handleFilePicked(line: EditableLine, serviceId: string) {
    updateLine(line.key, { serviceId, unitPrice: fileServices.find((service) => service.id === serviceId)?.price ?? 0 });
  }

  function consultantOptionsFor(line: EditableLine) {
    // A consultation's consultant must offer its consultation type (Masters → Consultants), as
    // the server checks; any active consultant for every other line.
    const typeId = line.billingType === 'Consultation' ? (line.serviceId ?? undefined) : undefined;
    const offering = typeId ? consultants.filter((consultant) => consultant.consultationTypeCharges.some((charge) => charge.consultationTypeId === typeId)) : consultants;
    const options = offering.map((consultant) => ({ value: consultant.id, label: consultant.name }));
    // Keep the line's current consultant listed even if inactive now, so the field never blanks.
    if (line.consultantId && !options.some((option) => option.value === line.consultantId)) {
      options.unshift({ value: line.consultantId, label: resolveRecordLabel('consultant', line.consultantId) });
    }
    return options;
  }

  function handleConsultantChange(line: EditableLine, consultantId: string) {
    // A consultation is billed under its consultant's department.
    const consultant = consultants.find((candidate) => candidate.id === consultantId);
    const isConsultation = line.billingType === 'Consultation';
    const departmentId = isConsultation ? (consultant?.departmentId ?? line.departmentId) : line.departmentId;
    // ADR-201: an unpaid consultation takes the new consultant's fee for its type — their own
    // hospital charge, else the type's. A paid bill's amounts stay as billed; a type with no fee
    // (On-call) keeps the price entered at billing.
    const typeId = line.serviceId;
    const fee =
      isConsultation && !amountsLocked && typeId && typeAmounts.has(typeId)
        ? effectiveConsultationFee(
            consultant?.consultationTypeCharges.find((charge) => charge.consultationTypeId === typeId),
            typeAmounts.get(typeId),
          )
        : null;
    updateLine(line.key, { consultantId, departmentId, unitPrice: fee ?? line.unitPrice });
  }

  function handlePatientPicked(selected: Patient) {
    if (selected.requiresDataVerification) {
      setPickError(`${selected.firstName} ${selected.lastName} must be verified first — edit and verify the patient's details, then move the bill.`);
      return;
    }
    setPickError(null);
    setPatient({ id: selected.id, name: `${selected.firstName} ${selected.lastName}`.trim(), uhid: selected.uhid });
    setChosenVisitId(selected.id === billing.patientId ? billing.visitId : null);
    setPickingPatient(false);
  }

  function handleSave() {
    mutation.mutate(
      {
        invoiceId: billing.id,
        request: {
          patientId: patient.id,
          visitId,
          patientName: patient.name,
          patientUhid: patient.uhid,
          items: keptLines.map((line) => toRequestLine(line, discountOf(line))),
          ...(settles ? { settlementMethod, settlementReference: settlementMethod === 'Cash' ? null : settlementReference.trim() || null } : {}),
          ...(discount && discountTotal > 0
            ? { discountType: discount.type, discountValue: discount.type === 'Amount' ? discountTotal : discount.value, discountReason: discount.reason }
            : {}),
        },
      },
      { onSuccess: onSaved },
    );
  }

  const invoiceLabel = `Invoice ${billing.invoiceNumber ?? billing.id}`;

  return (
    <Dialog open onOpenChange={(open) => !open && !mutation.isPending && onClose()}>
      <DialogContent aria-labelledby="edit-bill-title" className="max-h-[90vh] max-w-4xl overflow-y-auto">
        <DialogHeader>
          <DialogTitle id="edit-bill-title">Edit {invoiceLabel}</DialogTitle>
          <DialogDescription>
            {!amountsLocked
              ? 'Change the consultants or quantities, change, add or remove lab tests, add files, remove lines, or move the bill to another patient. Prices come from the Price List. The bill number stays the same.'
              : labTestsEditable
                ? 'This bill is paid. You can change, add or remove its lab tests, add or remove a file — the difference is collected or refunded now — change the consultants, or move it to another patient. To change anything else, cancel the bill and bill again.'
                : 'This bill is paid, so its amounts are locked — you can change the consultants and move it to another patient. To change what was billed, cancel the bill and bill again.'}
          </DialogDescription>
        </DialogHeader>

        {pickingPatient ? (
          <div className="flex flex-col gap-3">
            <div>
              <Button variant="ghost" size="sm" className="gap-1.5" onClick={() => setPickingPatient(false)}>
                <ArrowLeft className="h-4 w-4" />
                Back to the bill
              </Button>
            </div>
            {pickError && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {pickError}
              </p>
            )}
            <PatientPicker onSelect={handlePatientPicked} />
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            <div className="flex flex-col gap-3 rounded-md border border-border p-3">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex flex-col gap-0.5">
                  <span className="text-xs text-muted-foreground">Billed to</span>
                  <span className="text-sm font-semibold text-foreground">
                    {patient.name} <span className="font-normal text-muted-foreground">· {patient.uhid}</span>
                    {patientChanged && (
                      <Badge variant="warning" className="ml-2">
                        Moved from {billing.patientName}
                      </Badge>
                    )}
                  </span>
                </div>
                <div className="flex items-center gap-2">
                  {patientChanged && (
                    <Button
                      variant="ghost"
                      size="sm"
                      className="gap-1.5"
                      onClick={() => {
                        setPatient({ id: billing.patientId, name: billing.patientName, uhid: billing.patientUhid });
                        setChosenVisitId(billing.visitId);
                      }}
                    >
                      <Undo2 className="h-4 w-4" />
                      Keep {billing.patientName}
                    </Button>
                  )}
                  <Button variant="outline" size="sm" onClick={() => setPickingPatient(true)} disabled={labStarted.size > 0}>
                    Change patient
                  </Button>
                </div>
              </div>
              {labStarted.size > 0 && (
                <p className="text-xs text-muted-foreground">The lab has collected a sample for this bill, so it stays with this patient.</p>
              )}
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="edit-bill-visit">Visit</Label>
                {visitsPending ? (
                  <span className="flex items-center gap-2 text-sm text-muted-foreground">
                    <Loader2 className="h-4 w-4 animate-spin" />
                    Loading visits…
                  </span>
                ) : (
                  <Select value={visitId} onValueChange={setChosenVisitId}>
                    <SelectTrigger id="edit-bill-visit">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {visitOptions.map((visit) => (
                        <SelectItem key={visit.visitId} value={visit.visitId}>
                          {visitLabel(visit)}
                        </SelectItem>
                      ))}
                      {/* The bill's own visit, even if it's no longer an OP/Emergency one. */}
                      {visitId !== noVisitValue && !visitOptions.some((visit) => visit.visitId === visitId) && (
                        <SelectItem value={visitId}>The bill's current visit</SelectItem>
                      )}
                      <SelectItem value={noVisitValue}>Not linked to a visit</SelectItem>
                    </SelectContent>
                  </Select>
                )}
              </div>
            </div>

            <div className="overflow-x-auto rounded-md border border-border">
              <table className="w-full text-sm">
                <thead className="bg-muted/50 text-left text-xs text-muted-foreground">
                  <tr>
                    <th className="px-3 py-2 font-medium">Service</th>
                    <th className="min-w-[14rem] px-3 py-2 font-medium">Consultant</th>
                    <th className="w-20 px-3 py-2 font-medium">Qty</th>
                    <th className="px-3 py-2 text-right font-medium">Amount</th>
                    <th className="w-12 px-3 py-2" />
                  </tr>
                </thead>
                <tbody className="divide-y divide-border">
                  {lines.map((line) => {
                    const { item } = line;
                    const started = item !== null && labStarted.has(item.id);
                    const lineLocked = amountsLocked || (started && !startedLinesEditable);
                    const editableTest = testEditable(line);
                    const canRemove = item === null || ((!lineLocked || editableTest || fileEditable(line)) && (line.removed || keptLines.length > 1));
                    const typeLabel = line.billingType;
                    return (
                      <tr key={line.key} className={line.removed ? 'opacity-50' : undefined}>
                        <td className="px-3 py-2 align-middle">
                          {editableTest && !line.removed ? (
                            <div className="flex min-w-[16rem] flex-col gap-1">
                              <span className="text-xs font-medium text-foreground">Laboratory</span>
                              <SearchableSelect
                                id={`edit-bill-test-${line.key}`}
                                ariaLabel="Lab test or package"
                                value={line.serviceId ? toLabOptionValue('service', line.serviceId) : line.packageId ? toLabOptionValue('package', line.packageId) : ''}
                                onValueChange={(value) => handleTestPicked(line, value)}
                                options={labOptions}
                                placeholder="Select a test or package"
                                searchPlaceholder="Search tests and packages…"
                              />
                              {item && testChanged(line) && (
                                <span className="text-xs text-muted-foreground">
                                  Was {describeBillingItem(item).serviceLabel} · {formatCurrency(item.unitPrice * item.quantity)}
                                </span>
                              )}
                              {item === null && <span className="text-xs text-muted-foreground">Added</span>}
                            </div>
                          ) : item === null && line.billingType === 'File' ? (
                            <div className="flex min-w-[16rem] flex-col gap-1">
                              <span className="text-xs font-medium text-foreground">File</span>
                              <SearchableSelect
                                id={`edit-bill-file-${line.key}`}
                                ariaLabel="File type"
                                value={line.serviceId ?? ''}
                                onValueChange={(value) => handleFilePicked(line, value)}
                                options={fileOptions}
                                placeholder="Select a file"
                                searchPlaceholder="Search files…"
                              />
                              <span className="text-xs text-muted-foreground">Added</span>
                            </div>
                          ) : (
                            <div className={line.removed ? 'line-through' : undefined}>
                              <span className="font-medium text-foreground">{typeLabel}</span> — {item ? describeBillingItem(item).serviceLabel : ''}
                            </div>
                          )}
                          {started && !startedLinesEditable && <span className="text-xs text-muted-foreground">Sample collected — only the consultant can change</span>}
                          {started && startedLinesEditable && (
                            <span className="text-xs text-muted-foreground">
                              {line.removed || testChanged(line) ? "Sample collected — taken off the lab's list, with any results, when saved" : 'Sample collected'}
                            </span>
                          )}
                          {item?.paymentStatus === 'Paid' && !testChanged(line) && <span className="text-xs text-muted-foreground">{line.removed && amountsLocked ? 'Paid — refunded when saved' : 'Paid'}</span>}
                        </td>
                        <td className="px-3 py-2 align-middle">
                          {hasConsultant(line) ? (
                            <SearchableSelect
                              id={`edit-bill-consultant-${line.key}`}
                              ariaLabel={`Consultant for ${typeLabel}`}
                              value={line.consultantId}
                              onValueChange={(value) => handleConsultantChange(line, value)}
                              options={consultantOptionsFor(line)}
                              placeholder="Select consultant"
                              searchPlaceholder="Search consultants…"
                              disabled={line.removed}
                            />
                          ) : (
                            <span className="text-muted-foreground">—</span>
                          )}
                        </td>
                        <td className="px-3 py-2 align-middle">
                          {hasQuantity(line) && !lineLocked && item !== null ? (
                            <Input
                              type="number"
                              min={1}
                              step={1}
                              aria-label={`Quantity for ${typeLabel}`}
                              value={line.quantity}
                              disabled={line.removed}
                              onChange={(event) => updateLine(line.key, { quantity: Number(event.target.value) })}
                              className="h-9 w-16"
                            />
                          ) : (
                            <span>{line.quantity}</span>
                          )}
                        </td>
                        <td className="px-3 py-2 text-right align-middle font-medium">
                          {formatCurrency(lineAmount(line) - (discountAppliesAtOnce ? discountOf(line) : 0))}
                          {discountOf(line) > 0 && (
                            <div className="text-xs font-normal text-muted-foreground">
                              {discountAppliesAtOnce ? `−${formatCurrency(discountOf(line))} discount` : `${formatCurrency(discountOf(line))} discount for approval`}
                            </div>
                          )}
                        </td>
                        <td className="px-3 py-2 text-right align-middle">
                          {canRemove &&
                            (item === null ? (
                              <Button
                                variant="ghost"
                                size="icon"
                                aria-label={line.billingType === 'File' ? 'Remove the added file' : 'Remove the added lab test'}
                                title={line.billingType === 'File' ? 'Remove this file' : 'Remove this test'}
                                onClick={() => setLines((previous) => previous.filter((candidate) => candidate.key !== line.key))}
                              >
                                <X className="h-4 w-4" />
                              </Button>
                            ) : (
                              <Button
                                variant="ghost"
                                size="icon"
                                aria-label={line.removed ? `Keep ${typeLabel} line` : `Remove ${typeLabel} line`}
                                title={line.removed ? 'Keep this line' : 'Remove this line'}
                                onClick={() => updateLine(line.key, { removed: !line.removed })}
                              >
                                {line.removed ? <Undo2 className="h-4 w-4" /> : <Trash2 className="h-4 w-4 text-destructive" />}
                              </Button>
                            ))}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
                <tfoot>
                  <tr className="border-t border-border">
                    <td colSpan={3} className="px-3 py-2 text-right font-semibold">
                      Net amount
                      {netAmount !== billing.netAmount && <span className="ml-2 font-normal text-muted-foreground">(was {formatCurrency(billing.netAmount)})</span>}
                    </td>
                    <td className="px-3 py-2 text-right text-base font-bold text-primary">{formatCurrency(netAmount)}</td>
                    <td />
                  </tr>
                </tfoot>
              </table>
            </div>

            {(labTestsEditable || canDiscount) && (
              <div className="flex flex-wrap gap-2">
                {labTestsEditable && (
                  <>
                    <Button variant="outline" size="sm" className="gap-1.5" onClick={addLabTest}>
                      <Plus className="h-4 w-4" />
                      Add lab test
                    </Button>
                    <Button variant="outline" size="sm" className="gap-1.5" onClick={addFile}>
                      <Plus className="h-4 w-4" />
                      Add file
                    </Button>
                  </>
                )}
                {canDiscount && (
                  <Button variant="outline" size="sm" className="gap-1.5" onClick={() => setDiscountOpen(true)}>
                    <BadgePercent className="h-4 w-4" />
                    {discountTotal > 0 ? `Discount ${formatCurrency(discountTotal)}` : 'Add discount'}
                  </Button>
                )}
              </div>
            )}

            {discountTotal > 0 && !discountAppliesAtOnce && (
              <p className="rounded-md border border-warning/40 bg-warning/10 px-3 py-2 text-sm text-foreground">
                The {formatCurrency(discountTotal)} discount is sent for approval when you save
                {pendingRefund > 0 ? ` — ${formatCurrency(pendingRefund)} is refunded by the method below once it's approved.` : '.'}
              </p>
            )}

            {settles && (
              <div className="flex flex-col gap-3 rounded-md border border-border p-3">
                <div className="flex flex-wrap items-baseline justify-between gap-2">
                  <span className="text-sm font-semibold text-foreground">Settle the change</span>
                  <span className="text-sm text-muted-foreground">
                    Paid {formatCurrency(billing.netAmount)} · New total {formatCurrency(netAmount)}
                  </span>
                </div>
                <p className={difference === 0 ? 'text-sm text-muted-foreground' : 'text-base font-semibold text-foreground'}>
                  {difference > 0
                    ? `Collect ${formatCurrency(difference)} from the patient`
                    : difference < 0
                      ? `Refund ${formatCurrency(-difference)} to the patient`
                      : 'Nothing to collect or refund — the new total is the same.'}
                </p>
                {(difference !== 0 || pendingRefund > 0) && (
                  <div className="flex flex-wrap items-end gap-3">
                    <div className="flex flex-col gap-1.5">
                      <Label htmlFor="edit-bill-settlement-method">{difference > 0 ? 'Paid by' : 'Refunded by'}</Label>
                      <Select value={settlementMethod} onValueChange={(value) => setSettlementMethod(value as PaymentMethod)}>
                        <SelectTrigger id="edit-bill-settlement-method" className="w-44">
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {PAYMENT_METHODS.map((method) => (
                            <SelectItem key={method} value={method}>
                              {PAYMENT_METHOD_LABELS[method]}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </div>
                    {settlementMethod !== 'Cash' && (
                      <div className="flex flex-col gap-1.5">
                        <Label htmlFor="edit-bill-settlement-reference">Reference no. (optional)</Label>
                        <Input
                          id="edit-bill-settlement-reference"
                          value={settlementReference}
                          maxLength={100}
                          onChange={(event) => setSettlementReference(event.target.value)}
                          className="w-56"
                        />
                      </div>
                    )}
                  </div>
                )}
                <p className="text-xs text-muted-foreground">Recorded in today's collection; the day the bill was paid keeps its own.</p>
              </div>
            )}

            {missingTest && <p className="text-sm text-destructive">Pick a test for every lab line.</p>}
            {missingFile && <p className="text-sm text-destructive">Pick a file for every file added.</p>}
            {missingConsultant && <p className="text-sm text-destructive">Pick a consultant for every line.</p>}
            {badQuantity && <p className="text-sm text-destructive">Each quantity must be a whole number, 1 or more.</p>}
            {mutation.error && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {describeSaveError(mutation.error)}
              </p>
            )}
          </div>
        )}

        {discountOpen && (
          <DiscountDialog
            lines={discountableLines}
            billTotal={keptLines.reduce((sum, line) => sum + lineAmount(line), 0)}
            initial={discount ?? undefined}
            needsApproval={!discountAppliesAtOnce}
            approvalNote={
              amountsLocked
                ? 'It is sent for approval when you save the bill; a paid line\'s discount is refunded once it is approved.'
                : 'It is sent for approval when you save the bill; collect payment once every part is approved or rejected.'
            }
            confirmLabel={discountAppliesAtOnce ? 'Apply discount' : 'Add discount'}
            onConfirm={(result) => {
              setDiscount(result);
              setDiscountOpen(false);
            }}
            onRemove={
              discount
                ? () => {
                    setDiscount(null);
                    setDiscountOpen(false);
                  }
                : undefined
            }
            onCancel={() => setDiscountOpen(false)}
          />
        )}

        {!pickingPatient && (
          <DialogFooter>
            <Button variant="outline" onClick={onClose} disabled={mutation.isPending}>
              Cancel
            </Button>
            <Button onClick={handleSave} disabled={!changed || missingConsultant || missingTest || missingFile || badQuantity || mutation.isPending}>
              {mutation.isPending ? 'Saving…' : 'Save Changes'}
            </Button>
          </DialogFooter>
        )}
      </DialogContent>
    </Dialog>
  );
}

/** "Edit Bill" on a saved bill (ADR-193) — shown only when the server says it can be edited now
 * (a bill made today — any day for an Admin or a Super Admin sign-in, ADR-223/ADR-228 — not
 * cancelled, no discount or cancellation waiting) and the user can make bills, the same
 * "finance-billing.create" the server checks. When the only thing in the way is
 * a completed scan (ADR-212) the button stays, and clicking it says why in a popup. */
export function EditBillButton({ billing, onEdited }: { billing: Billing; onEdited?: (updated: Billing) => void }) {
  const { hasPermission } = useAuth();
  const { toast } = useToast();
  // ADR-232: Edit Bill is its own switch on the Roles page (today's or any day's bills).
  const allowed =
    hasPermission('finance-billing.create') && (hasPermission(BILLING_PERMISSIONS.edit) || hasPermission(BILLING_PERMISSIONS.editAnyDay)) && !billing.isVoided;
  const { data: status } = useInvoiceEditStatusQuery(billing.id, allowed);
  const [isOpen, setIsOpen] = useState(false);
  const [scanNoticeOpen, setScanNoticeOpen] = useState(false);

  if (allowed && status?.lockedByCompletedScan) {
    return (
      <>
        <Button size="sm" variant="outline" className="gap-1.5" onClick={() => setScanNoticeOpen(true)}>
          <Pencil className="h-4 w-4" />
          Edit Bill
        </Button>
        <ScanCompletedDialog open={scanNoticeOpen} message={status.reason} onClose={() => setScanNoticeOpen(false)} />
      </>
    );
  }

  // ADR-250: likewise a bill whose lab tests the lab has completed, for a receptionist.
  if (allowed && status?.lockedByCompletedLab) {
    return (
      <>
        <Button size="sm" variant="outline" className="gap-1.5" onClick={() => setScanNoticeOpen(true)}>
          <Pencil className="h-4 w-4" />
          Edit Bill
        </Button>
        <LabCompletedDialog open={scanNoticeOpen} message={status.reason} onClose={() => setScanNoticeOpen(false)} />
      </>
    );
  }

  if (!allowed || !status?.canEdit) return null;

  function handleSaved(updated: Billing) {
    setIsOpen(false);
    toast({
      title: `Invoice ${updated.invoiceNumber ?? updated.id} updated`,
      description: [updated.opNumber && `OP No: ${updated.opNumber}`, issuedTokensText(updated)].filter(Boolean).join(' · ') || undefined,
      variant: 'success',
    });
    onEdited?.(updated);
  }

  return (
    <>
      <Button size="sm" variant="outline" className="gap-1.5" onClick={() => setIsOpen(true)}>
        <Pencil className="h-4 w-4" />
        Edit Bill
      </Button>
      {isOpen && <EditBillDialog billing={billing} status={status} onClose={() => setIsOpen(false)} onSaved={handleSaved} />}
    </>
  );
}
