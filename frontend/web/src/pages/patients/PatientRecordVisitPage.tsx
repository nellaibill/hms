import { ClipboardList, Loader2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useToast } from '@/components/ui/toast-context';
import { PageBanner } from '@/components/PageBanner';
import { UnsavedChangesDialog } from '@/components/UnsavedChangesDialog';
import { useUnsavedChangesGuard } from '@/hooks/useUnsavedChangesGuard';
import { useAuth } from '@/features/auth/AuthContext';
import { RequirePermission } from '../../features/auth/RequirePermission';
import {
  billingPathAfterVisit,
  RecordVisitForm,
  useCreatePatientVisitMutation,
  usePatientQuery,
  VISIT_BILLING_PERMISSION,
  VISIT_TO_BILLING_TOAST_MS,
} from '../../features/patients';
import { toDisplayError } from '../../features/patients/apiErrorDisplay';
import { toRecordVisitRequest } from '../../features/patients/bridging';
import type { RecordVisitFormValues } from '../../features/patients/recordVisitFormSchema';

/** "Add Visit" — records a new registration/encounter for an existing, already-registered
 * patient (reached from the Old Patient Registration search list). Distinct from the New
 * Patient Registration wizard's own Registration Details tab: there is no patient to create
 * here, so this page is just that one tab's fields on their own, submitting straight to
 * POST /api/v1/patients/{id}/visits for the patient already loaded by :id. An OP visit then
 * opens billing for this patient with the new visit chosen (ADR-189); any other encounter type
 * ("Proceed with admission") continues to IPD's New Admission screen with this patient and the
 * visit's department/consultant pre-filled. An Emergency visit that isn't admitted is billed too;
 * without billing rights, or for an IP/Day Care/Observation visit that isn't admitted here, the
 * page returns to the patient. */
export default function PatientRecordVisitPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const { toast } = useToast();
  const { data: patient, isPending, isError } = usePatientQuery(id);
  const mutation = useCreatePatientVisitMutation();
  const [isDirty, setIsDirty] = useState(false);
  const { showUnsavedDialog, confirmDiscard, cancelDiscard, markSaved } = useUnsavedChangesGuard(isDirty);
  const { hasPermission, hasFeature } = useAuth();
  // Mirrors the New Admission route's own guards (ipd feature, clinical-care view + create). Without
  // them a non-OP visit is still saved, just not followed by the admission screen.
  const canAdmit = hasFeature('ipd') && hasPermission('clinical-care.view') && hasPermission('clinical-care.create');
  const canBill = hasPermission(VISIT_BILLING_PERMISSION);

  // Reached by typing/bookmarking this URL directly for a patient still flagged
  // Patient.requiresDataVerification — PatientSummaryCard's Add Visit button already blocks
  // this case with VerifyPatientDialog, but this page must refuse the flow too rather than
  // trust that every entry point stayed gated. Bounces back to the patient page immediately.
  useEffect(() => {
    if (patient?.requiresDataVerification) {
      toast({
        title: 'Verify patient details first',
        description: `${patient.firstName} ${patient.lastName} (UHID ${patient.uhid}) still has placeholder data — edit and verify before adding a visit.`,
        variant: 'warning',
      });
      navigate(`/patients/registration/${id}`, { replace: true });
    }
  }, [patient, id, navigate, toast]);

  if (isPending || patient?.requiresDataVerification) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading patient…
      </div>
    );
  }

  if (isError || !patient) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Patient not found.
        </p>
      </div>
    );
  }

  // Captured here (not read inside handleSubmit directly) so TypeScript's narrowing of
  // `patient` from the isError/!patient guard above — which doesn't extend into a nested
  // function's closure — still applies. Same pattern as PatientEditPage.tsx.
  const uhid = patient.uhid;

  function handleSubmit(values: RecordVisitFormValues) {
    mutation.mutate(
      { id: id as string, request: toRecordVisitRequest(values) },
      {
        onSuccess: (visit) => {
          const isOp = visit.visitType === 'OP';
          const proceedToAdmission = !isOp && canAdmit;
          // Straight to billing the visit just added (ADR-189), else back to the patient.
          const billingPath = !proceedToAdmission && canBill ? billingPathAfterVisit(id as string, visit) : null;
          // Only an Emergency visit is numbered as it's saved — this toast is where reception
          // first sees its IP No. An OP visit gets its OP No once the consultation fee is paid
          // (ADR-103); an IP/Day Care/Observation visit its IP No once the advance on its
          // admission is paid (ADR-104).
          const numberNote = visit.visitNumber
            ? ''
            : isOp
              ? ' The OP No will be issued once the consultation fee is paid.'
              : ' The IP No will be issued once the advance is paid.';
          toast({
            title: visit.visitNumber ? `Visit recorded — IP No ${visit.visitNumber}` : 'Visit recorded',
            description:
              isOp || proceedToAdmission
                ? `A new visit was added to UHID ${uhid}.${numberNote}`
                : `A new visit was added to UHID ${uhid}.${numberNote} Your account can't create IPD admissions — the IPD desk can admit the patient.`,
            variant: 'success',
            // Shorter when billing opens: it would otherwise sit over Collect Payment.
            ...(billingPath ? { durationMs: VISIT_TO_BILLING_TOAST_MS } : {}),
          });
          markSaved();
          if (proceedToAdmission) {
            const primary = visit.consultations[0];
            // visitId links the admission to this visit, whose IP No its first advance issues (ADR-104).
            const params = new URLSearchParams({ patientId: id as string, visitId: visit.visitId });
            if (primary) {
              params.set('departmentId', primary.departmentId);
              params.set('consultantId', primary.consultantId);
            }
            if (visit.visitType === 'Emergency') params.set('admissionType', 'Emergency');
            navigate(`/clinical/ipd/admissions/new?${params.toString()}`);
          } else {
            navigate(billingPath ?? `/patients/registration/${id}`);
          }
        },
      },
    );
  }

  return (
    <div className="flex flex-1 flex-col">
      {/* The UHID is shown here, not buried in the form, since confirming which patient this
          visit is for is the whole point of reaching this page from the search list rather
          than New Patient Registration. */}
      <PageBanner
        icon={ClipboardList}
        title={`Add Visit — ${patient.title} ${patient.firstName} ${patient.lastName}`}
        subtitle={`UHID: ${patient.uhid}`}
        backTo={`/patients/registration/${id}`}
        backLabel="Back to patient"
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        <RequirePermission permission="patient-management.edit">
          <RecordVisitForm
            isSubmitting={mutation.isPending}
            apiError={toDisplayError(mutation.error)}
            onSubmit={handleSubmit}
            onCancel={() => navigate(`/patients/registration/${id}`)}
            onDirtyChange={setIsDirty}
          />
        </RequirePermission>
      </div>

      <UnsavedChangesDialog open={showUnsavedDialog} onConfirmDiscard={confirmDiscard} onCancel={cancelDiscard} />
    </div>
  );
}
