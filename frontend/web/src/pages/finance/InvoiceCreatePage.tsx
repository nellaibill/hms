import { ApiError, NetworkError, type Patient } from '@hms/shared';
import { FilePlus2, Loader2 } from 'lucide-react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useBlocker, useLocation, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { PageBanner } from '@/components/PageBanner';
import { RECEPTION_BILLING_PATH } from '@/config/navigation';
import {
  BillingStep,
  BillingVisitCard,
  chooseBillingVisit,
  consultationsAlreadyBilled,
  consultationVisitId,
  InvoiceDetailCard,
  isConsultationEntryActive,
  LabDetailsCard,
  PatientPicker,
  PatientTodaysBillsCard,
  RecordPaymentDialog,
  VoidInvoiceDialog,
  defaultBillingFormValues,
  describeBillingItem,
  emptyConsultation,
  emptyLaboratoryRow,
  emptyServiceRow,
  useBillableInvestigationsQuery,
  useBillingQuery,
  useCreateInvoiceMutation,
  usePatientInvoicesQuery,
  useRecordPaymentMutation,
  useVoidInvoiceMutation,
  visitBillingStatus,
  billTokens,
  formatBillTokens,
  withIssuedNumbers,
  type Billing,
  type BillingFormValues,
  type BillingItem,
  type BillingStepHandle,
  type BilledConsultation,
  type ConsultationBillingFormValues,
  type PaymentMethod,
} from '../../features/billing';
import { CONSULT_AFTER_BILLING_PARAM, OpdConsultAfterBillingBanner } from '../../features/opd';
import { usePatientQuery, usePatientVisitsQuery, VerifyPatientDialog } from '../../features/patients';
import { PatientNameLink } from '@/components/PatientNameLink';
import { ConsultantName } from '@/components/ConsultantName';
import { todayDateInputValue } from '@/lib/reportDateRange';

/**
 * Turns a thrown createInvoiceMutation error into what a receptionist actually needs to see —
 * the real server message (e.g. a specific validation failure) rather than a generic "please
 * try again" that gives no clue what went wrong or how to fix it. Mirrors the
 * ApiError/NetworkError pattern PatientRegistrationForm already uses (see
 * features/patients/apiErrorDisplay.ts) rather than a patients-specific import, since this is
 * unrelated to that feature.
 */
function describeSaveError(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof NetworkError) {
    return 'Could not reach the server — this invoice was NOT saved. Check your connection and try again.';
  }
  return 'Something went wrong while saving this invoice. Please try again.';
}

/**
 * OPD Billing Entry — the "Manual Invoice Entry" screen from the Finance & Billing domain
 * (docs/ScreenInventory.md), scoped to OPD (Consultation/Radiology/Laboratory/Procedure —
 * there's no IPD billing type yet). Closes the gap where only a patient's very first visit
 * (billed inline during New Patient Registration) could be billed at all — this lets
 * reception bill any *existing* patient's later visit (a follow-up lab test, a repeat
 * X-ray, a walk-in consultation) the same way. Reuses BillingStep unchanged rather than
 * forking it, so the two entry points can never drift out of sync.
 */
export default function InvoiceCreatePage() {
  // Opened from Reception & Registration's Billing card (ADR-180): the way back is Reception.
  const openedFromReception = useLocation().pathname === RECEPTION_BILLING_PATH;
  const [patient, setPatient] = useState<Patient | null>(null);
  // A patient still flagged requiresDataVerification (placeholder data from bulk import) is
  // never allowed to become `patient` — billing would carry that bad data into the invoice.
  // The picker selection is parked here instead and VerifyPatientDialog sends the receptionist
  // to Edit Patient; saveInvoice re-checks the flag too as a backstop.
  const [unverifiedPatient, setUnverifiedPatient] = useState<Patient | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saveErrorDetails, setSaveErrorDetails] = useState<string[]>([]);
  const billingRef = useRef<BillingStepHandle>(null);
  const createInvoiceMutation = useCreateInvoiceMutation();

  // Set once Save succeeds — swaps the editable billing form for the real invoice view
  // (InvoiceDetailCard, same component the standalone Invoice Detail page uses) rendered
  // right here, so billing a patient never has to leave this page. Kept in local state
  // rather than a query subscription: this page doesn't otherwise know the invoice's id
  // until the create call returns, and Record Payment/Void below update it directly from
  // their own mutation results rather than refetching.
  const [savedInvoice, setSavedInvoice] = useState<Billing | null>(null);
  const [itemPendingPayment, setItemPendingPayment] = useState<BillingItem | null>(null);
  const [isVoiding, setIsVoiding] = useState(false);
  const recordPaymentMutation = useRecordPaymentMutation();
  const voidInvoiceMutation = useVoidInvoiceMutation();
  // The saved invoice as the server has it now — a discount sent for approval (ADR-109) is
  // decided on another screen, and this query checks back while it waits, so the counter sees
  // the decision (and Collect Payment) here without reloading. Keeps the OP No from the save or
  // payment result, which a plain read never carries.
  const { data: liveInvoice } = useBillingQuery(savedInvoice?.id);
  const shownInvoice: Billing | null =
    savedInvoice && liveInvoice ? withIssuedNumbers(liveInvoice, savedInvoice) : savedInvoice;

  // Registration Details already captured Department/Consultant/Consultation Type for this
  // patient's visit — re-asking for the same three fields here would just be redundant data
  // entry for the common case (billing the visit that was just registered), so the bill is
  // prefilled from the visit it's for. A patient with no visit (never went through
  // Registration Details, or created before the visit feature existed) falls back to one blank
  // row, and the bill isn't linked to a visit.
  //
  // Which visit (ADR-117): the one picked under "Billing visit" (BillingVisitCard), else
  // ?visitId= (OPD "Consult" on an unpaid visit), else today's only unpaid visit, else the
  // newest — see chooseBillingVisit. With more than one unpaid visit today nothing is billed
  // until the counter picks one: silently taking the newest put one doctor's fee on another
  // doctor's visit. The card always says which visit it is.
  const [searchParams] = useSearchParams();
  const { data: visits, isPending: visitsPending, isError: visitsFailed, refetch: refetchVisits } = usePatientVisitsQuery(patient?.id);
  const { data: patientInvoices, isPending: invoicesPending, isError: invoicesFailed, refetch: refetchInvoices } = usePatientInvoicesQuery(patient?.id);
  const requestedVisitId = searchParams.get('visitId');
  const [chosenVisitId, setChosenVisitId] = useState<string | null>(null);
  const today = todayDateInputValue();
  const { visit: billingVisit, needsChoice: visitChoiceNeeded } = chooseBillingVisit(
    visits ?? [],
    patientInvoices ?? [],
    chosenVisitId ?? requestedVisitId,
    today,
  );
  const consultAfterBillingId = searchParams.get(CONSULT_AFTER_BILLING_PARAM);
  // The saved bill's OPD tokens (ADR-199): from its payment result, else the visit's lines.
  const shownTokens = shownInvoice ? billTokens(shownInvoice, visits?.find((candidate) => candidate.visitId === shownInvoice.visitId)) : [];

  // Guards against double-billing a consultation this specific visit already had billed —
  // without this, re-opening OPD Billing Entry for the same visit (e.g. to add a Laboratory
  // charge, or any time after the day it was originally billed) would still prefill
  // Consultation Billing with the visit's doctor rows, inviting reception to save them again
  // as a second, duplicate consultation charge. Keyed to the visit's own id (Invoice.VisitId),
  // not "any invoice for this patient today" — a patient can have more than one visit, and a
  // consultation billed yesterday (or any earlier day) needs the same guard a same-day one
  // does. Deliberately whole-visit, not per-consultant: InvoiceLineItem.MarkPaid() clears
  // ConsultantId once a line item is paid (see docs/DecisionLog.md's Billing ADR on that fix),
  // so a paid item's consultant can no longer be matched individually — but billing every
  // consultant on a visit together in one invoice is the realistic common case anyway, so this
  // is the meaningful guard rather than a needless simplification. A voided invoice doesn't
  // count — that consultation was never actually billed.
  const consultationAlreadyBilledForVisit = useMemo(() => {
    if (!billingVisit) return false;
    return (patientInvoices ?? []).some(
      (invoice) =>
        !invoice.isVoided &&
        invoice.visitId === billingVisit.visitId &&
        invoice.items.some((item) => item.billingType === 'Consultation'),
    );
  }, [patientInvoices, billingVisit]);

  // OPD-01: tests the doctor picked from the Laboratory/Radiology catalog on this visit's
  // consultation are pre-added as bill lines (billing them is what creates the lab order), each
  // with the ordering doctor as the referring consultant. Anything already billed on this visit
  // (a non-voided invoice line for the same service) is left out, so re-opening the page after
  // billing the tests never suggests billing them twice.
  const { data: billableInvestigations, isPending: billableInvestigationsPending } = useBillableInvestigationsQuery(billingVisit?.visitId);
  const investigationRows = useMemo(() => {
    if (!billingVisit || !billableInvestigations) return { laboratory: [], radiology: [] };
    const alreadyBilled = new Set(
      (patientInvoices ?? [])
        .filter((invoice) => !invoice.isVoided && invoice.visitId === billingVisit.visitId)
        .flatMap((invoice) => invoice.items)
        .filter((item) => item.billingType === 'Laboratory' || item.billingType === 'Radiology')
        .map((item) => item.serviceId)
        .filter(Boolean),
    );
    const pending = billableInvestigations.filter((investigation) => !alreadyBilled.has(investigation.serviceId));
    return {
      laboratory: pending
        .filter((investigation) => investigation.department === 'Laboratory')
        .map((investigation) => ({ ...emptyLaboratoryRow, itemType: 'service' as const, itemId: investigation.serviceId, consultantId: investigation.consultantId })),
      radiology: pending
        .filter((investigation) => investigation.department === 'Radiology')
        .map((investigation) => ({ ...emptyServiceRow, serviceId: investigation.serviceId, consultantId: investigation.consultantId })),
    };
  }, [billingVisit, billableInvestigations, patientInvoices]);

  const billingDefaultValues = useMemo<BillingFormValues>(() => {
    const withInvestigations = (values: BillingFormValues): BillingFormValues => ({
      ...values,
      // Under Laboratory Billing's empty top row, where tests are picked (ADR-230).
      laboratory: investigationRows.laboratory.length > 0 ? [{ ...emptyLaboratoryRow }, ...investigationRows.laboratory] : values.laboratory,
      radiology: investigationRows.radiology.length > 0 ? investigationRows.radiology : values.radiology,
    });
    if (consultationAlreadyBilledForVisit || !billingVisit || billingVisit.consultations.length === 0) {
      return withInvestigations(defaultBillingFormValues);
    }
    const consultation: ConsultationBillingFormValues[] = billingVisit.consultations.map((c) => ({
      ...emptyConsultation,
      departmentId: c.departmentId,
      consultantId: c.consultantId,
      // Left blank (not required at Registration Details) rather than guessed — the charge
      // effect in ConsultationBillingCard only fires once a real type is selected, and forcing
      // one here could bill the wrong category.
      consultationTypeId: c.consultationTypeId ?? '',
      // Locks Department/Consultant in ConsultationBillingCard — see fromVisit's own comment
      // in billingValidation.ts for why Consultation Type isn't included in that lock.
      fromVisit: true,
    }));
    return withInvestigations({ ...defaultBillingFormValues, consultation });
  }, [billingVisit, consultationAlreadyBilledForVisit, investigationRows]);

  // Guards against losing an in-progress, unsaved invoice — a receptionist part-way through
  // billing several items who accidentally hits back/closes the tab previously lost
  // everything with no warning. isDirtyRef mirrors isDirty for the blocker's shouldBlock
  // function (refs read synchronously, so handleSave can clear it immediately before its own
  // navigate() call — a plain state read there could still see the stale `true` from before
  // this render committed).
  const [isDirty, setIsDirty] = useState(false);
  const isDirtyRef = useRef(false);
  useEffect(() => {
    isDirtyRef.current = isDirty;
  }, [isDirty]);

  // In-app navigation (sidebar links, "Back to Accounts and Finance") — react-router's own
  // blocker, only reachable via the RouterProvider/data-router setup this app uses.
  const blocker = useBlocker(() => isDirtyRef.current);

  // Actual tab close/refresh/URL-bar navigation — react-router's blocker can't see these,
  // only the browser's native beforeunload prompt can.
  useEffect(() => {
    if (!isDirty) return;
    function handleBeforeUnload(event: BeforeUnloadEvent) {
      event.preventDefault();
      event.returnValue = '';
    }
    window.addEventListener('beforeunload', handleBeforeUnload);
    return () => window.removeEventListener('beforeunload', handleBeforeUnload);
  }, [isDirty]);

  // "Change patient" resets local state rather than navigating, so the router blocker above
  // never sees it — a separate, lighter-weight confirmation for this one case.
  const [confirmChangePatient, setConfirmChangePatient] = useState(false);
  // Switching the billing visit starts the bill again from that visit's prefill, so entries
  // already made ask first, the same way.
  const [pendingVisitId, setPendingVisitId] = useState<string | null>(null);

  function handleVisitChange(visitId: string) {
    if (visitId === billingVisit?.visitId) return;
    if (isDirty) {
      setPendingVisitId(visitId);
    } else {
      setChosenVisitId(visitId);
    }
  }

  function handleChangePatientClick() {
    if (isDirty) {
      setConfirmChangePatient(true);
    } else {
      setPatient(null);
    }
  }

  const showUnsavedDialog = blocker.state === 'blocked' || confirmChangePatient || pendingVisitId !== null;

  function handleConfirmDiscard() {
    if (blocker.state === 'blocked') {
      blocker.proceed();
    }
    if (confirmChangePatient) {
      setPatient(null);
      setConfirmChangePatient(false);
      setIsDirty(false);
      isDirtyRef.current = false;
    }
    if (pendingVisitId) {
      setChosenVisitId(pendingVisitId);
      setPendingVisitId(null);
      setIsDirty(false);
      isDirtyRef.current = false;
    }
  }

  function handleCancelDiscard() {
    if (blocker.state === 'blocked') {
      blocker.reset();
    }
    setConfirmChangePatient(false);
    setPendingVisitId(null);
  }

  // ADR-229: a consultant's consultation is billed once per visit. Save stops when the bill
  // carries a consultation whose doctor is already on a live bill for this visit — the prefill
  // guard above only leaves such a row out, and reception filled it in again to add a forgotten
  // File (INV-2026-582/583). ADR-068 only warned here and its "Continue and Save" was clicked
  // through. The visit's bills are read again first, so a screen opened before another desk
  // billed the visit stops too; the server refuses it either way
  // (InvoiceService.EnsureConsultationsNotBilledAsync). A different doctor on the same visit is
  // still billed as before. ADR-252: the check looks at the visit the server saves the
  // consultation on (consultationVisitId) — for a patient back on a later day that's today's
  // visit, not the old one, so a doctor billed days ago is billed again without a stop.
  const [alreadyBilled, setAlreadyBilled] = useState<BilledConsultation[] | null>(null);
  // One save at a time: the bills are read again before saving, and a second click meanwhile
  // must not start a second save.
  const savingRef = useRef(false);

  async function handleSave() {
    if (!patient || !billingRef.current || savingRef.current) return;
    savingRef.current = true;
    try {
      await validateAndSave();
    } finally {
      savingRef.current = false;
    }
  }

  async function validateAndSave() {
    if (!billingRef.current) return;
    setSaveError(null);
    setSaveErrorDetails([]);

    const valid = await billingRef.current.validate();
    if (!valid) {
      // The Collect Payment button sits at the very bottom, so a required-field error on a
      // Consultation/Lab row further up is otherwise off-screen and the click looks like a no-op.
      window.setTimeout(() => {
        document.querySelector('main p.text-destructive')?.scrollIntoView({ behavior: 'smooth', block: 'center' });
      }, 50);
      return;
    }

    const values = billingRef.current.getValues();
    const consultantIds = (values.consultation ?? [])
      .filter(isConsultationEntryActive)
      .map((entry) => entry.consultantId)
      .filter(Boolean);
    if (billingVisit && consultantIds.length > 0) {
      // Keep billing this visit while its bills are read again — the default choice can move on
      // once they show it paid, and that would start the form again.
      setChosenVisitId(billingVisit.visitId);
      const [{ data: freshInvoices }, { data: freshVisits }] = await Promise.all([refetchInvoices(), refetchVisits()]);
      const checkedVisitId = consultationVisitId(freshVisits ?? visits ?? [], billingVisit, consultantIds, today);
      const billed = checkedVisitId ? consultationsAlreadyBilled(freshInvoices ?? patientInvoices ?? [], checkedVisitId, consultantIds) : [];
      if (billed.length > 0) {
        setAlreadyBilled(billed);
        return;
      }
    }

    await saveInvoice(values);
  }

  // ?patientId= (Patient Details → Billing → New Bill) preselects that patient once, through the
  // same path as the picker so an unverified patient still gets VerifyPatientDialog.
  const { data: preselectedPatient } = usePatientQuery(searchParams.get('patientId') ?? undefined);
  const preselectAppliedRef = useRef(false);
  useEffect(() => {
    if (!preselectedPatient || preselectAppliedRef.current) return;
    preselectAppliedRef.current = true;
    handleSelectPatient(preselectedPatient);
  }, [preselectedPatient]);

  function handleSelectPatient(selected: Patient) {
    if (selected.requiresDataVerification) {
      setUnverifiedPatient(selected);
      return;
    }
    setChosenVisitId(null);
    setPatient(selected);
  }

  async function saveInvoice(values: BillingFormValues) {
    if (!patient) return;
    if (patient.requiresDataVerification) {
      setSaveError('This patient must be verified before billing — edit and verify the patient details first.');
      return;
    }
    if (visitChoiceNeeded) {
      setSaveError("Choose the visit you're billing first.");
      return;
    }
    // Keep billing this visit once it's saved: the default choice can move on as soon as this
    // visit reads Paid.
    if (billingVisit) setChosenVisitId(billingVisit.visitId);
    try {
      // Use the patient's actual visit (populates Registration Type/Department/Consultant(s)
      // on the Recent Patient Bills ledger via the Billing↔Patients join in
      // InvoiceService.GetRecentAsync) when Registration Details captured one; a returning
      // patient billed with no registration on record has no visit to attach, so this falls
      // back to the patient id itself — mirrors CreateInvoiceRequest.VisitId's own doc comment.
      const billing = await createInvoiceMutation.mutateAsync({
        patientId: patient.id,
        visitId: billingVisit?.visitId ?? patient.id,
        values,
        patient: { name: `${patient.firstName} ${patient.lastName}`, uhid: patient.uhid },
      });

      if (!billing) {
        setSaveError('Add at least one billing item before saving.');
        return;
      }
      // Clear the dirty flag so the unsaved-changes blocker doesn't fire once the form below
      // is replaced by the read-only invoice view — there's nothing left to lose.
      setIsDirty(false);
      isDirtyRef.current = false;
      setSavedInvoice(billing);
    } catch (error) {
      setSaveError(describeSaveError(error));
      setSaveErrorDetails(error instanceof ApiError ? (error.validationErrors?.map((issue) => issue.message) ?? []) : []);
    }
  }

  /** ADR-229: takes the already-billed consultations off this bill, so the rest of it — a File,
   * a lab test — is billed on its own. Reception checks the new total and collects again. */
  function handleRemoveBilledConsultations() {
    if (alreadyBilled) billingRef.current?.removeConsultations(alreadyBilled.map((billed) => billed.consultantId));
    setAlreadyBilled(null);
  }

  function handleConfirmPayment(method: PaymentMethod) {
    if (!savedInvoice || !itemPendingPayment) return;
    recordPaymentMutation.mutate(
      { billingId: savedInvoice.id, itemId: itemPendingPayment.id, method },
      {
        onSuccess: (updated) => {
          // Keep an OP No issued when the invoice was saved — a later payment's result only
          // carries one if that payment is what paid the consultation.
          setSavedInvoice((previous) => withIssuedNumbers(updated, previous));
          setItemPendingPayment(null);
        },
      },
    );
  }

  // Collect Payment on the saved bill (e.g. once its discount is decided) — keep its OP No.
  function handlePaid(updated: Billing) {
    setSavedInvoice((previous) => withIssuedNumbers(updated, previous));
  }

  // Edit Bill on the bill just saved (ADR-193). A bill moved to another patient takes the page
  // with it, so "Billing for" names who the bill is now for.
  const [movedToPatientId, setMovedToPatientId] = useState<string | undefined>();
  const { data: movedToPatient } = usePatientQuery(movedToPatientId);
  useEffect(() => {
    if (!movedToPatient || movedToPatient.id !== movedToPatientId) return;
    setPatient(movedToPatient);
    setChosenVisitId(null);
    setMovedToPatientId(undefined);
  }, [movedToPatient, movedToPatientId]);

  function handleEdited(updated: Billing) {
    setSavedInvoice((previous) => withIssuedNumbers(updated, previous));
    if (patient && updated.patientId !== patient.id) setMovedToPatientId(updated.patientId);
  }

  function handleConfirmVoid(reason: string) {
    if (!savedInvoice) return;
    voidInvoiceMutation.mutate(
      { billingId: savedInvoice.id, reason },
      { onSuccess: (updated) => { setSavedInvoice(updated); setIsVoiding(false); } },
    );
  }

  // Resets the page for the next patient without leaving it — same reasoning as saving
  // itself staying on this page: a receptionist billing several walk-ins in a row shouldn't
  // have to navigate back to Accounts and Finance and re-open OPD Billing Entry each time.
  function handleBillAnotherPatient() {
    setPatient(null);
    setSavedInvoice(null);
    setSaveError(null);
    setSaveErrorDetails([]);
  }

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={FilePlus2}
        title="OPD Billing Entry"
        subtitle="Bill an existing patient's visit — Consultation, Radiology, Laboratory, or Procedure."
        backTo={openedFromReception ? '/patients/registration' : '/finance/accounts'}
        backLabel={openedFromReception ? 'Back to Reception & Registration' : 'Back to Accounts and Finance'}
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        {/* Full width, not centered — matches PatientRegistrationForm, which renders
            this same BillingStep component in the registration wizard. */}
        <div className="flex w-full flex-col gap-4">
          {!patient ? (
            <PatientPicker onSelect={handleSelectPatient} />
          ) : (
            <>
              <Card>
                <CardContent className="flex items-center justify-between gap-3 py-4">
                  <div className="flex flex-col gap-0.5">
                    <span className="text-xs text-muted-foreground">Billing for</span>
                    <span className="text-base font-semibold text-foreground">
                      <PatientNameLink patientId={patient.id} newTab className="font-semibold">
                        {patient.title} {patient.firstName} {patient.lastName}
                      </PatientNameLink>{' '}
                      <span className="font-normal text-muted-foreground">· {patient.uhid}</span>
                    </span>
                  </div>
                  <Button variant="outline" size="sm" onClick={handleChangePatientClick}>
                    Change patient
                  </Button>
                </CardContent>
              </Card>

              {consultAfterBillingId && billingVisit && billingVisit.visitId === requestedVisitId && (
                <OpdConsultAfterBillingBanner
                  consultationId={consultAfterBillingId}
                  patientId={patient.id}
                  visitId={billingVisit.visitId}
                  currentInvoiceId={savedInvoice?.id}
                />
              )}

              {/* ADR-193: a bill saved earlier today with the wrong consultant or patient is put
                  right from here, through its Edit Bill button. */}
              {!shownInvoice && !invoicesPending && !invoicesFailed && <PatientTodaysBillsCard invoices={patientInvoices ?? []} />}

              {!shownInvoice && !visitsPending && !invoicesPending && !visitsFailed && !invoicesFailed && (
                <BillingVisitCard
                  patientId={patient.id}
                  visits={visits ?? []}
                  visit={billingVisit}
                  needsChoice={visitChoiceNeeded}
                  statusOf={(visitId) => visitBillingStatus(patientInvoices ?? [], visitId)}
                  today={today}
                  onChange={handleVisitChange}
                />
              )}

              {shownInvoice ? (
                // Saved — shows the real invoice view right here (same InvoiceDetailCard the
                // standalone Invoice Detail page renders) instead of navigating there, so
                // billing this patient never leaves this page. Record Payment/Void still work,
                // same as on that page.
                <>
                  <p role="status" className="rounded-md bg-success/10 px-3 py-2 text-sm text-success">
                    Invoice {shownInvoice.invoiceNumber ?? shownInvoice.id} saved.
                    {/* ADR-111: the consultant approves their fee's discount, the Super Admin the rest — the banner below names each. */}
                    {shownInvoice.discountStatus === 'Pending' && <> The bill is on hold: its discount was sent for approval — collect payment here once it’s decided.</>}
                    {/* An OP visit gets its OP No once its consultation fee is paid (ADR-103) —
                        this is where reception first sees it. */}
                    {shownInvoice.opNumber && <> OP No: <span className="font-semibold">{shownInvoice.opNumber}</span></>}
                    {/* ADR-199: the token comes with the OP No — what reception calls the patient by. */}
                    {shownTokens.length > 0 && (
                      <>
                        {' '}
                        {shownTokens.length === 1 ? 'Token' : 'Tokens'}: <span className="font-semibold">{formatBillTokens(shownTokens)}</span>
                      </>
                    )}
                  </p>
                  {shownInvoice.items.some((item) => item.billingType === 'Laboratory') ? (
                    <Tabs defaultValue="summary">
                      <TabsList>
                        <TabsTrigger value="summary">Summary</TabsTrigger>
                        <TabsTrigger value="lab-details">Lab Details</TabsTrigger>
                      </TabsList>
                      <TabsContent value="summary" className="mt-4">
                        <InvoiceDetailCard
                          billing={shownInvoice}
                          onRecordPayment={setItemPendingPayment}
                          onVoidInvoice={() => setIsVoiding(true)}
                          onPaid={handlePaid}
                          onEdited={handleEdited}
                        />
                      </TabsContent>
                      <TabsContent value="lab-details" className="mt-4">
                        <LabDetailsCard billing={shownInvoice} />
                      </TabsContent>
                    </Tabs>
                  ) : (
                    <InvoiceDetailCard
                          billing={shownInvoice}
                          onRecordPayment={setItemPendingPayment}
                          onVoidInvoice={() => setIsVoiding(true)}
                          onPaid={handlePaid}
                          onEdited={handleEdited}
                        />
                  )}
                  <div className="flex justify-end">
                    <Button onClick={handleBillAnotherPatient}>Bill Another Patient</Button>
                  </div>
                </>
              ) : (
                <>
                  {visitsFailed || invoicesFailed ? (
                    // Billing without them could save the bill against the wrong visit (or none)
                    // and miss a consultation already billed on it — so don't offer the form.
                    <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                      Couldn't load this patient's visits and bills, so this bill can't be linked to the right visit. Reload the page and try
                      again.
                    </p>
                  ) : visitsPending || invoicesPending || (Boolean(billingVisit) && billableInvestigationsPending) ? (
                    <div className="flex items-center justify-center gap-2 py-10 text-sm text-muted-foreground">
                      <Loader2 className="h-4 w-4 animate-spin" />
                      Loading this patient's visit details…
                    </div>
                  ) : visitChoiceNeeded ? null : (
                    // key forces a fresh BillingStep (and a fresh RHF form) per patient -
                    // defaultValues is only ever read once by useForm, so without this, picking
                    // a different patient after the form already mounted would keep showing the
                    // first patient's prefill.
                    // onSave/isSaving/saveError render inside BillingSummaryCard's sticky
                    // sidebar (not below the two-column grid) — that grid's overall height
                    // follows whichever billing category card is currently expanded, so a
                    // button placed below it would visibly jump down the page every time a
                    // section opened. The summary sidebar doesn't grow that way, so the action
                    // that actually depends on it stays anchored there instead.
                    <BillingStep
                      key={`${patient.id}:${billingVisit?.visitId ?? 'no-visit'}`}
                      ref={billingRef}
                      defaultValues={billingDefaultValues}
                      onDirtyChange={setIsDirty}
                      onSave={handleSave}
                      isSaving={createInvoiceMutation.isPending}
                      saveError={saveError}
                      saveErrorDetails={saveErrorDetails}
                    />
                  )}
                </>
              )}
            </>
          )}
        </div>
      </div>

      {unverifiedPatient && (
        <VerifyPatientDialog patient={unverifiedPatient} action="billing" onCancel={() => setUnverifiedPatient(null)} />
      )}

      <Dialog open={showUnsavedDialog} onOpenChange={(open) => !open && handleCancelDiscard()}>
        <DialogContent aria-labelledby="discard-invoice-title">
          <DialogHeader>
            <DialogTitle id="discard-invoice-title">Discard this invoice?</DialogTitle>
            <DialogDescription>
              {pendingVisitId
                ? "You've entered billing details that haven't been saved yet. Switching to another visit starts the bill again from that visit, so they'll be lost."
                : "You've entered billing details that haven't been saved yet. Leaving now will lose everything entered for this invoice."}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" onClick={handleCancelDiscard}>
              Keep editing
            </Button>
            <Button variant="destructive" onClick={handleConfirmDiscard}>
              {pendingVisitId ? 'Discard and switch' : 'Discard and leave'}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={alreadyBilled !== null} onOpenChange={(open) => !open && setAlreadyBilled(null)}>
        <DialogContent aria-labelledby="consultation-billed-title">
          <DialogHeader>
            <DialogTitle id="consultation-billed-title">Consultation already billed</DialogTitle>
            <DialogDescription asChild>
              <div className="flex flex-col gap-2">
                {alreadyBilled?.map((billed) => (
                  <p key={billed.consultantId}>
                    <span className="font-semibold text-foreground">
                      <ConsultantName consultantId={billed.consultantId} />
                    </span>
                    's consultation for this visit is already billed on <span className="font-semibold text-foreground">{billed.invoiceNumber}</span>.
                  </p>
                ))}
                <p>
                  A consultation can't be billed twice for the same visit. Remove it from this bill to bill the other charges (such as a File) on their own. To
                  correct the consultation itself, use Edit Bill or Cancel Bill on the bill above.
                </p>
              </div>
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" onClick={() => setAlreadyBilled(null)}>
              Go back
            </Button>
            <Button onClick={handleRemoveBilledConsultations}>Remove the consultation</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {itemPendingPayment && (
        <RecordPaymentDialog
          serviceLabel={`${itemPendingPayment.billingType} — ${describeBillingItem(itemPendingPayment).serviceLabel}`}
          amount={itemPendingPayment.total}
          isSaving={recordPaymentMutation.isPending}
          onConfirm={handleConfirmPayment}
          onCancel={() => setItemPendingPayment(null)}
        />
      )}

      {isVoiding && savedInvoice && (
        <VoidInvoiceDialog
          invoiceLabel={`Invoice ${savedInvoice.invoiceNumber ?? savedInvoice.id}`}
          isSaving={voidInvoiceMutation.isPending}
          onConfirm={handleConfirmVoid}
          onCancel={() => setIsVoiding(false)}
        />
      )}
    </div>
  );
}
