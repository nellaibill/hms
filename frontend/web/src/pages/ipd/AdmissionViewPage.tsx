import { ApiError, type DischargeAdmissionFormValues, type TransferBedFormValues } from '@hms/shared';
import { ClipboardList, Loader2, Repeat, Tag } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { PageBanner } from '@/components/PageBanner';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useToast } from '@/components/ui/toast-context';
import {
  AdvancePanel,
  BedStayHistoryPanel,
  ChargesPanel,
  DischargeForm,
  DoctorOrdersPanel,
  FinalBillCard,
  IssueIpNumberDialog,
  LabOrdersPanel,
  MedicationAdministrationPanel,
  MedicationOrdersPanel,
  NursingAssessmentPanel,
  NursingNotesPanel,
  ProgressNotesPanel,
  TransferBedDialog,
  TransferHistoryPanel,
  VitalsPanel,
  useAdmissionQuery,
  useDischargeMutation,
  useIpLabelFields,
  useIssueIpNumberMutation,
  useTransferBedMutation,
} from '../../features/ipd/admissions';
import { useAuth } from '../../features/auth/AuthContext';
import { IpLabel, LabelPrint, useLabelPrint, type IpLabelFields } from '../../features/labels';
import { DischargeSummaryEntryCard, useCanViewDischargeSummary } from '../../features/dischargeSummary';
import { PatientNameLink } from '@/components/PatientNameLink';
import { fromHospitalDateTimeInput } from '@/lib/hospitalTime';

/** The page's tabs, each a part of IPD a Platform Admin can switch on or off for the hospital (ADR-287). */
const ADMISSION_TABS = [
  { value: 'overview', label: 'Overview', feature: 'ipd.admission-overview' },
  { value: 'clinical', label: 'Clinical', feature: 'ipd.admission-clinical' },
  { value: 'orders', label: 'Orders', feature: 'ipd.admission-orders' },
  { value: 'medication', label: 'Medication', feature: 'ipd.admission-medication' },
  { value: 'laboratory', label: 'Laboratory', feature: 'ipd.admission-laboratory' },
  { value: 'vitals', label: 'Vitals', feature: 'ipd.admission-vitals' },
  { value: 'nursing', label: 'Nursing', feature: 'ipd.admission-nursing' },
  { value: 'billing', label: 'Billing', feature: 'ipd.admission-billing' },
  { value: 'discharge', label: 'Discharge', feature: 'ipd.admission-discharge' },
] as const;

function Field({ label, value }: { label: string; value: React.ReactNode }) {
  return (
    <div>
      <p className="text-xs font-medium uppercase tracking-wide text-muted-foreground">{label}</p>
      <p className="mt-1 text-sm text-foreground">{value}</p>
    </div>
  );
}

export default function AdmissionViewPage() {
  const { id } = useParams<{ id: string }>();
  const { data: admission, isPending, isError } = useAdmissionQuery(id);
  const [isTransferOpen, setIsTransferOpen] = useState(false);
  const [selectedTab, setSelectedTab] = useState<string>('overview');
  const transferMutation = useTransferBedMutation();
  const dischargeMutation = useDischargeMutation();
  const issueIpNumberMutation = useIssueIpNumberMutation();
  const [isIssuingIpNumber, setIsIssuingIpNumber] = useState(false);
  const { hasPermission, hasFeature } = useAuth();
  const visibleTabs = ADMISSION_TABS.filter((tab) => hasFeature(tab.feature));
  // A tab switched off while the page is open (the feature list refreshes live) falls back to
  // the first one still shown.
  const activeTab = visibleTabs.some((tab) => tab.value === selectedTab) ? selectedTab : (visibleTabs[0]?.value ?? '');
  const canViewDischargeSummary = useCanViewDischargeSummary();
  const { toast } = useToast();
  // Print Label (ADR-273): the IP patient's label.
  const ipLabelFields = useIpLabelFields(admission);
  const { label, printLabel } = useLabelPrint<IpLabelFields>();

  if (isPending) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading admission…
      </div>
    );
  }

  if (isError || !admission) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Admission not found.
        </p>
      </div>
    );
  }

  function handleTransfer(values: TransferBedFormValues) {
    transferMutation.mutate(
      { id: id as string, request: values },
      {
        onSuccess: () => {
          setIsTransferOpen(false);
          toast({ title: 'Bed transferred', description: 'The patient has been moved to the new bed.' });
        },
      },
    );
  }

  function handleDischarge(values: DischargeAdmissionFormValues) {
    dischargeMutation.mutate({
      id: id as string,
      request: {
        dischargeDateTime: fromHospitalDateTimeInput(values.dischargeDateTime),
        dischargeType: values.dischargeType,
        finalDiagnosis: values.finalDiagnosis || undefined,
        dischargeNotes: values.dischargeNotes || undefined,
        followUpAdvice: values.followUpAdvice || undefined,
      },
    });
  }

  function handleIssueIpNumber() {
    issueIpNumberMutation.mutate(id as string, {
      onSuccess: (updated) => {
        setIsIssuingIpNumber(false);
        toast({ title: updated.ipNumber ? `IP No ${updated.ipNumber} issued` : 'IP No issued', variant: 'success' });
      },
    });
  }

  const isAdmitted = admission.status === 'Admitted';
  // ADR-104: a linked visit's IP No is issued by the first advance; a supervisor can issue it
  // without one (cashless insurance, a waived deposit) — the same permission as approving a discount.
  const canIssueIpNumberWithoutAdvance = Boolean(admission.visitId) && !admission.ipNumber && hasPermission('finance-billing.discount-approve');

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={ClipboardList}
        title={
          <PatientNameLink patientId={admission.patientId} className="font-[inherit] text-inherit hover:text-inherit">
            {admission.patientName}
          </PatientNameLink>
        }
        titleExtra={<Badge variant={isAdmitted ? 'success' : 'secondary'}>{admission.status}</Badge>}
        subtitle={<span className="font-mono">{admission.admissionNumber}</span>}
        backTo="/clinical/ipd/admissions"
        backLabel="Back to admissions"
      />

      <div className="flex flex-1 flex-col gap-6 p-6 lg:p-8">
        <Card>
          <CardHeader className="flex flex-row items-center justify-between">
            <CardTitle className="text-base">Patient Summary</CardTitle>
            {/* An admission that is only requested has no bed or admission date to print yet. */}
            {admission.status !== 'Requested' && (
              <Button
                variant="outline"
                size="sm"
                className="gap-1.5"
                disabled={!ipLabelFields}
                onClick={() => ipLabelFields && printLabel(ipLabelFields)}
              >
                <Tag className="h-4 w-4" />
                Print Label
              </Button>
            )}
          </CardHeader>
          <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <Field label="UHID" value={admission.uhid} />
            <Field label="Age / Gender" value={`${admission.age} / ${admission.gender}`} />
            <Field label="Consultant" value={admission.consultantName} />
            <Field label="Ward / Bed" value={`${admission.wardName} / ${admission.bedNumber}`} />
            {admission.visitId && (
              <Field
                label="IP No"
                value={
                  admission.ipNumber ? (
                    <span className="font-mono">{admission.ipNumber}</span>
                  ) : (
                    <span className="flex flex-wrap items-center gap-2">
                      <Badge variant="warning" className="text-[10px]">
                        Advance pending
                      </Badge>
                      {canIssueIpNumberWithoutAdvance && (
                        <Button variant="outline" size="sm" className="h-7" onClick={() => setIsIssuingIpNumber(true)}>
                          Issue IP No without advance
                        </Button>
                      )}
                    </span>
                  )
                }
              />
            )}
          </CardContent>
        </Card>

        {isIssuingIpNumber && (
          <IssueIpNumberDialog
            patientName={admission.patientName}
            isIssuing={issueIpNumberMutation.isPending}
            error={issueIpNumberMutation.error instanceof ApiError ? issueIpNumberMutation.error.message : null}
            onConfirm={handleIssueIpNumber}
            onCancel={() => {
              setIsIssuingIpNumber(false);
              issueIpNumberMutation.reset();
            }}
          />
        )}

        {/* Each tab mirrors one section of the IPD Patient Dashboard vision from the
            module-expansion proposal — every future IPD slice (Doctor Orders, Medication,
            Investigations, Procedures, Surgery, Diet, Blood Bank, Documents) adds one more
            ADMISSION_TABS entry and TabsContent here instead of another stacked Card on this page.
            Only the active tab's content is mounted, so a switched-off tab loads nothing. */}
        <Tabs value={activeTab} onValueChange={setSelectedTab}>
          {visibleTabs.length > 0 && (
            <TabsList>
              {visibleTabs.map((tab) => (
                <TabsTrigger key={tab.value} value={tab.value}>
                  {tab.label}
                </TabsTrigger>
              ))}
            </TabsList>
          )}

          <TabsContent value="overview" className="pt-4">
            <Card>
              <CardHeader className="flex flex-row items-center justify-between">
                <CardTitle className="text-base">Admission Summary</CardTitle>
                {isAdmitted && (
                  <Button variant="outline" size="sm" className="gap-1.5" onClick={() => setIsTransferOpen(true)}>
                    <Repeat className="h-4 w-4" />
                    Transfer Bed
                  </Button>
                )}
              </CardHeader>
              <CardContent className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
                <Field label="Admission type" value={admission.admissionType} />
                <Field label="Admission date/time" value={new Date(admission.admissionDateTime).toLocaleString('en-IN')} />
                <Field label="Reason for admission" value={admission.reasonForAdmission} />
                {!isAdmitted && (
                  <>
                    <Field
                      label="Discharge date/time"
                      value={admission.dischargeDateTime ? new Date(admission.dischargeDateTime).toLocaleString('en-IN') : '—'}
                    />
                    <Field label="Discharge type" value={admission.dischargeType ?? '—'} />
                    <Field label="Final diagnosis" value={admission.finalDiagnosis || '—'} />
                    <Field label="Discharge notes" value={admission.dischargeNotes || '—'} />
                    <Field label="Follow-up advice" value={admission.followUpAdvice || '—'} />
                  </>
                )}
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Transfer History</CardTitle>
              </CardHeader>
              <CardContent>
                <TransferHistoryPanel admissionId={admission.id} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Bed Stay History</CardTitle>
              </CardHeader>
              <CardContent>
                <BedStayHistoryPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="clinical" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Progress Notes</CardTitle>
              </CardHeader>
              <CardContent>
                <ProgressNotesPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="orders" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Doctor Orders</CardTitle>
              </CardHeader>
              <CardContent>
                <DoctorOrdersPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="medication" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Medication Orders</CardTitle>
              </CardHeader>
              <CardContent>
                <MedicationOrdersPanel admissionId={admission.id} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Medication Administration Record (MAR)</CardTitle>
              </CardHeader>
              <CardContent>
                <MedicationAdministrationPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="laboratory" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Lab Orders</CardTitle>
              </CardHeader>
              <CardContent>
                <LabOrdersPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="vitals" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Vitals</CardTitle>
              </CardHeader>
              <CardContent>
                <VitalsPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="nursing" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Nursing Assessment</CardTitle>
              </CardHeader>
              <CardContent>
                <NursingAssessmentPanel admissionId={admission.id} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Nursing Notes</CardTitle>
              </CardHeader>
              <CardContent>
                <NursingNotesPanel admissionId={admission.id} />
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="billing" className="pt-4">
            <Card>
              <CardHeader>
                <CardTitle className="text-base">Charges</CardTitle>
              </CardHeader>
              <CardContent>
                <ChargesPanel admissionId={admission.id} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Advance / Deposit</CardTitle>
              </CardHeader>
              <CardContent>
                <AdvancePanel admissionId={admission.id} />
              </CardContent>
            </Card>

            <Card>
              <CardHeader>
                <CardTitle className="text-base">Final Bill</CardTitle>
              </CardHeader>
              <CardContent>
                {isAdmitted ? (
                  <p className="text-sm text-muted-foreground">Available once the patient is discharged.</p>
                ) : (
                  <FinalBillCard admissionId={admission.id} finalInvoiceId={admission.finalInvoiceId} />
                )}
              </CardContent>
            </Card>
          </TabsContent>

          <TabsContent value="discharge" className="pt-4">
            {isAdmitted && (
              <Card>
                <CardHeader>
                  <CardTitle className="text-base">Discharge</CardTitle>
                </CardHeader>
                <CardContent>
                  <DischargeForm
                    isSubmitting={dischargeMutation.isPending}
                    apiError={dischargeMutation.error instanceof ApiError ? dischargeMutation.error : null}
                    onSubmit={handleDischarge}
                  />
                </CardContent>
              </Card>
            )}

            {/* Discharge Summary is only reachable once the admission itself has been closed
                out (Admission.Status === 'Discharged') — matches the backend's own creation
                gate (DischargeSummaryService.CreateDraftAsync rejects a non-Discharged
                admission). A role that can't read summaries (e.g. Receptionist) gets no card,
                rather than a card that loads only to show a 403. */}
            {!isAdmitted && canViewDischargeSummary && <DischargeSummaryEntryCard admissionId={admission.id} />}
          </TabsContent>
        </Tabs>

        {isTransferOpen && (
          <TransferBedDialog
            currentWardName={admission.wardName}
            currentBedNumber={admission.bedNumber}
            // bedId/wardId are only null for a Requested admission (see AdmissionResponse's own
            // doc comment) — this dialog only opens from the isAdmitted-gated Transfer Bed
            // button above, so a real bed is always assigned here; the fallback just satisfies
            // the now-nullable type without changing behavior.
            currentBedId={admission.bedId ?? ''}
            isSubmitting={transferMutation.isPending}
            apiError={transferMutation.error instanceof ApiError ? transferMutation.error : null}
            onSubmit={handleTransfer}
            onCancel={() => setIsTransferOpen(false)}
          />
        )}
      </div>

      {label && (
        <LabelPrint>
          <IpLabel fields={label} />
        </LabelPrint>
      )}
    </div>
  );
}
