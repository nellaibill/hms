import { ApiError, effectiveConsultationFee, NetworkError, type Consultant, type InvoiceEditStatusResponse, type Patient, type UpdateInvoiceLineItemRequest } from '@hms/shared';
import { useQuery } from '@tanstack/react-query';
import { ArrowLeft, Loader2, Pencil, Trash2, Undo2 } from 'lucide-react';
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
import { usePatientVisitsQuery } from '@/features/patients/hooks/usePatientVisitsQuery';
import { hospitalDateOf } from '@/lib/hospitalTime';
import { resolveRecordLabel } from '@/features/masters';
import { consultantsApi, consultationTypesApi } from '@/services/apiClient';
import { describeBillingItem, formatCurrency } from '../billingCalculations';
import { issuedTokensText } from '../billTokens';
import { useInvoiceEditStatusQuery, useUpdateInvoiceMutation } from '../hooks/useInvoiceEdit';
import type { Billing, BillingItem } from '../types';
import { PatientPicker } from './PatientPicker';
import { ScanCompletedDialog } from './ScanCompletedDialog';

/** A bill line as the dialog holds it while it's being edited. */
interface EditableLine {
  item: BillingItem;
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
const hasConsultant = (item: BillingItem) => item.billingType !== 'File';

/** A consultation is always one; other lines can be billed more than once. */
const hasQuantity = (item: BillingItem) => item.billingType !== 'Consultation';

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

/** The line as the server should save it: as billed, with the consultant, department and
 * quantity the dialog now has. An "Others" line's running cost is its stored cost less the
 * doctor's part (ADR-162). */
function toRequestLine(line: EditableLine): UpdateInvoiceLineItemRequest {
  const { item } = line;
  return {
    id: item.id,
    billingType: item.billingType,
    departmentId: line.departmentId || null,
    consultantId: line.consultantId || null,
    serviceId: item.serviceId ?? null,
    packageId: item.packageId ?? null,
    rateOptionId: item.rateOptionId ?? null,
    rateOptionName: item.rateOptionName ?? null,
    isBedside: item.isBedside ?? false,
    bedsideAmount: item.isBedside ? (item.bedsideAmount ?? null) : null,
    doctorCharge: item.doctorCharge ?? null,
    customServiceName: item.customServiceName ?? null,
    runningCost: item.customServiceName ? Math.max((item.unitCost ?? 0) - (item.unitDoctorShare ?? 0), 0) : null,
    quantity: line.quantity,
    unitPrice: line.unitPrice,
    discount: 0,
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
 * amounts are locked. A Laboratory/Radiology line whose sample is collected can't be changed or
 * removed, and keeps the bill on its patient.
 */
export function EditBillDialog({ billing, status, onClose, onSaved }: EditBillDialogProps) {
  const mutation = useUpdateInvoiceMutation();
  const consultants = useActiveConsultants();
  const typeAmounts = useConsultationTypeAmounts();
  const labStarted = useMemo(() => new Set(status.labStartedLineIds), [status.labStartedLineIds]);
  const amountsLocked = status.amountsLocked;

  const [lines, setLines] = useState<EditableLine[]>(() =>
    billing.items.map((item) => ({
      item,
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
  const netAmount = keptLines.reduce((sum, line) => sum + Math.max(line.unitPrice * line.quantity - line.item.discount, 0), 0);
  const patientChanged = patient.id !== billing.patientId;
  const changed =
    patientChanged ||
    visitId !== billing.visitId ||
    lines.some(
      (line) =>
        line.removed ||
        line.quantity !== line.item.quantity ||
        line.departmentId !== (line.item.departmentId ?? '') ||
        line.consultantId !== (line.item.consultantId ?? line.item.billedConsultantId ?? ''),
    );
  const missingConsultant = keptLines.some((line) => hasConsultant(line.item) && !line.consultantId);
  const badQuantity = keptLines.some((line) => !Number.isInteger(line.quantity) || line.quantity < 1);

  function updateLine(id: string, patch: Partial<EditableLine>) {
    setLines((previous) => previous.map((line) => (line.item.id === id ? { ...line, ...patch } : line)));
  }

  function consultantOptionsFor(line: EditableLine) {
    // A consultation's consultant must offer its consultation type (Masters → Consultants), as
    // the server checks; any active consultant for every other line.
    const typeId = line.item.billingType === 'Consultation' ? line.item.serviceId : undefined;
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
    const isConsultation = line.item.billingType === 'Consultation';
    const departmentId = isConsultation ? (consultant?.departmentId ?? line.departmentId) : line.departmentId;
    // ADR-201: an unpaid consultation takes the new consultant's fee for its type — their own
    // hospital charge, else the type's. A paid bill's amounts stay as billed; a type with no fee
    // (On-call) keeps the price entered at billing.
    const typeId = line.item.serviceId;
    const fee =
      isConsultation && !amountsLocked && typeId && typeAmounts.has(typeId)
        ? effectiveConsultationFee(
            consultant?.consultationTypeCharges.find((charge) => charge.consultationTypeId === typeId),
            typeAmounts.get(typeId),
          )
        : null;
    updateLine(line.item.id, { consultantId, departmentId, unitPrice: fee ?? line.unitPrice });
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
          items: keptLines.map(toRequestLine),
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
            {amountsLocked
              ? 'This bill is paid, so its amounts are locked — you can change the consultants and move it to another patient. To change what was billed, cancel the bill and bill again.'
              : 'Change the consultants or quantities, remove lines, or move the bill to another patient. Prices stay as billed. The bill number stays the same.'}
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
                    const started = labStarted.has(item.id);
                    const lineLocked = amountsLocked || started;
                    const canRemove = !lineLocked && (line.removed || keptLines.length > 1);
                    return (
                      <tr key={item.id} className={line.removed ? 'opacity-50' : undefined}>
                        <td className="px-3 py-2 align-middle">
                          <div className={line.removed ? 'line-through' : undefined}>
                            <span className="font-medium text-foreground">{item.billingType}</span> — {describeBillingItem(item).serviceLabel}
                          </div>
                          {started && <span className="text-xs text-muted-foreground">Sample collected — only the consultant can change</span>}
                          {item.paymentStatus === 'Paid' && <span className="text-xs text-muted-foreground">Paid</span>}
                        </td>
                        <td className="px-3 py-2 align-middle">
                          {hasConsultant(item) ? (
                            <SearchableSelect
                              id={`edit-bill-consultant-${item.id}`}
                              ariaLabel={`Consultant for ${item.billingType}`}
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
                          {hasQuantity(item) && !lineLocked ? (
                            <Input
                              type="number"
                              min={1}
                              step={1}
                              aria-label={`Quantity for ${item.billingType}`}
                              value={line.quantity}
                              disabled={line.removed}
                              onChange={(event) => updateLine(item.id, { quantity: Number(event.target.value) })}
                              className="h-9 w-16"
                            />
                          ) : (
                            <span>{line.quantity}</span>
                          )}
                        </td>
                        <td className="px-3 py-2 text-right align-middle font-medium">{formatCurrency(Math.max(line.unitPrice * line.quantity - item.discount, 0))}</td>
                        <td className="px-3 py-2 text-right align-middle">
                          {canRemove && (
                            <Button
                              variant="ghost"
                              size="icon"
                              aria-label={line.removed ? `Keep ${item.billingType} line` : `Remove ${item.billingType} line`}
                              title={line.removed ? 'Keep this line' : 'Remove this line'}
                              onClick={() => updateLine(item.id, { removed: !line.removed })}
                            >
                              {line.removed ? <Undo2 className="h-4 w-4" /> : <Trash2 className="h-4 w-4 text-destructive" />}
                            </Button>
                          )}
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

            {missingConsultant && <p className="text-sm text-destructive">Pick a consultant for every line.</p>}
            {badQuantity && <p className="text-sm text-destructive">Each quantity must be a whole number, 1 or more.</p>}
            {mutation.error && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {describeSaveError(mutation.error)}
              </p>
            )}
          </div>
        )}

        {!pickingPatient && (
          <DialogFooter>
            <Button variant="outline" onClick={onClose} disabled={mutation.isPending}>
              Cancel
            </Button>
            <Button onClick={handleSave} disabled={!changed || missingConsultant || badQuantity || mutation.isPending}>
              {mutation.isPending ? 'Saving…' : 'Save Changes'}
            </Button>
          </DialogFooter>
        )}
      </DialogContent>
    </Dialog>
  );
}

/** "Edit Bill" on a saved bill (ADR-193) — shown only when the server says it can be edited now
 * (a bill made today — any day for a Super Admin sign-in, ADR-223 — not cancelled, no discount or
 * cancellation waiting) and the user can make
 * bills, the same "finance-billing.create" the server checks. When the only thing in the way is
 * a completed scan (ADR-212) the button stays, and clicking it says why in a popup. */
export function EditBillButton({ billing, onEdited }: { billing: Billing; onEdited?: (updated: Billing) => void }) {
  const { hasPermission } = useAuth();
  const { toast } = useToast();
  const allowed = hasPermission('finance-billing.create') && !billing.isVoided;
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
