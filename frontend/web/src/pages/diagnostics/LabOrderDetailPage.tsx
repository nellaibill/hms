import { AlertTriangle, FileCheck2, FlaskConical, Loader2, PackageSearch, Printer, RotateCcw, SendToBack } from 'lucide-react';
import { type ReactNode, useMemo, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { useAuth } from '@/features/auth/AuthContext';
import {
  LabOrderAuditTrail,
  LabReportPrintTemplate,
  LabStatusBadge,
  ResultEntryForm,
  SampleCollectionDialog,
  LAB_RESULT_ENTRY_ONLY,
  SampleRejectionDialog,
  TemplateResultEntryForm,
  VerificationPanel,
  effectiveRange,
  hasResults,
  isLabResultItem,
  labAccess,
  matchResultTemplates,
  resolveRange,
  serviceRangeKey,
  toRangeLookup,
  useCollectSampleMutation,
  useGenerateReportMutation,
  useLabBackLink,
  useLabOrderQuery,
  useLabReferenceRangesQuery,
  useReceiveSampleMutation,
  useRejectForCorrectionMutation,
  useRejectSampleMutation,
  useReleaseReportMutation,
  useRequestRecollectionMutation,
  useSaveOrderResultsMutation,
  useSaveResultDraftMutation,
  useStartProcessingMutation,
  useSubmitForVerificationMutation,
  useVerifyMutation,
  type LabOrderItem,
  type SaveOrderResultsRequest,
} from '@/features/laboratory';
import { usePatientQuery } from '@/features/patients';
import { PatientNameLink } from '@/components/PatientNameLink';

function Field({ label, value }: { label: string; value: ReactNode }) {
  return (
    <div className="flex flex-col gap-0.5 py-0.5">
      <dt className="text-[11px] font-medium uppercase tracking-wide text-muted-foreground">{label}</dt>
      <dd className="text-sm text-foreground">{value}</dd>
    </div>
  );
}

function SectionCard({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1.5 rounded-lg border border-border bg-card p-3">
      <h2 className="text-sm font-semibold text-foreground">{title}</h2>
      {children}
    </div>
  );
}

export default function LabOrderDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasPermission } = useAuth();
  // ADR-215: Diagnostics Create / Edit, or the lab's own Laboratory Workflow Create / Edit.
  const { canEnterResults: canCreate, canVerify: canEdit } = labAccess(hasPermission);
  // Back to the page the order was opened from (the workflow, or the worklist with its filters).
  const back = useLabBackLink({ backTo: '/diagnostics/lab/worklist', backLabel: 'Back to Lab Worklist' });

  const { data: order, isPending, isError } = useLabOrderQuery(id);

  // ADR-206 / ADR-209: billed tests that have a result template (every in-house test and
  // package) are entered on one form per report section; any other test keeps the per-test
  // form below. ADR-207 (result entry only):
  // radiology lines billed with the tests aren't shown, and the patient is read (when the user
  // may view patients) for age / sex ranges and the printed report's Age / Sex.
  const resultItems = order ? (LAB_RESULT_ENTRY_ONLY ? order.items.filter(isLabResultItem) : order.items) : [];
  const templateMatches = matchResultTemplates(resultItems);
  const { data: patient, isLoading: patientLoading } = usePatientQuery(
    (LAB_RESULT_ENTRY_ONLY || templateMatches.matches.length > 0) && hasPermission('patient-management.view') ? order?.patientId : undefined,
  );
  const patientRangeContext = { ageYears: patient?.age ?? null, gender: patient?.gender ?? null };
  // ADR-208: the ranges saved on Reference Ranges. The forms wait for them (and the patient) so
  // a test's first row opens filled with the right unit and range; if they can't be read, the
  // forms open with the built-in ranges.
  const { data: savedRanges, isPending: rangesPending } = useLabReferenceRangesQuery();
  const rangeLookup = useMemo(() => toRangeLookup(savedRanges?.entries), [savedRanges]);
  const formsReady = !rangesPending && !patientLoading;
  const singleTestDefaults = (item: LabOrderItem) => {
    const { unit, range } = effectiveRange(rangeLookup.get(serviceRangeKey(item.serviceId)), { unit: null, range: null });
    return { unit, referenceRange: range ? resolveRange(range, patientRangeContext).text : null };
  };
  const enteredCount = resultItems.filter(hasResults).length;

  const [activeTab, setActiveTab] = useState(LAB_RESULT_ENTRY_ONLY ? 'results' : 'overview');
  const [collectingItem, setCollectingItem] = useState<LabOrderItem | null>(null);
  const [rejectingItem, setRejectingItem] = useState<LabOrderItem | null>(null);

  const collectSampleMutation = useCollectSampleMutation();
  const rejectSampleMutation = useRejectSampleMutation();
  const requestRecollectionMutation = useRequestRecollectionMutation();
  const receiveSampleMutation = useReceiveSampleMutation();
  const startProcessingMutation = useStartProcessingMutation();
  const saveResultDraftMutation = useSaveResultDraftMutation();
  const saveOrderResultsMutation = useSaveOrderResultsMutation();
  const submitForVerificationMutation = useSubmitForVerificationMutation();
  const verifyMutation = useVerifyMutation();
  const rejectForCorrectionMutation = useRejectForCorrectionMutation();
  const generateReportMutation = useGenerateReportMutation();
  const releaseReportMutation = useReleaseReportMutation();

  if (isPending) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading lab order…
      </div>
    );
  }

  if (isError || !order) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Lab order not found.
        </p>
      </div>
    );
  }

  function itemActions(item: LabOrderItem) {
    switch (item.status) {
      case 'PendingCollection':
      case 'RecollectionRequired':
        return (
          canCreate && (
            <Button size="sm" onClick={() => setCollectingItem(item)}>
              {item.status === 'RecollectionRequired' ? 'Recollect Sample' : 'Collect Sample'}
            </Button>
          )
        );
      case 'Collected':
        return (
          canCreate && (
            <div className="flex gap-2">
              <Button size="sm" variant="outline" onClick={() => setRejectingItem(item)}>
                Reject Sample
              </Button>
              <Button size="sm" onClick={() => receiveSampleMutation.mutate(item.id)} disabled={receiveSampleMutation.isPending}>
                Receive
              </Button>
            </div>
          )
        );
      case 'Rejected':
        return (
          canCreate && (
            <Button
              size="sm"
              variant="outline"
              className="gap-1.5"
              onClick={() => requestRecollectionMutation.mutate(item.id)}
              disabled={requestRecollectionMutation.isPending}
            >
              <RotateCcw className="h-3.5 w-3.5" />
              Request Recollection
            </Button>
          )
        );
      case 'Received':
      case 'CorrectionRequired':
        return (
          canCreate && (
            <Button size="sm" onClick={() => startProcessingMutation.mutate(item.id)} disabled={startProcessingMutation.isPending}>
              {item.status === 'CorrectionRequired' ? 'Resume Processing' : 'Start Processing'}
            </Button>
          )
        );
      case 'Processing':
      case 'ResultEntryInProgress':
        return (
          canCreate && (
            <Button size="sm" variant="outline" onClick={() => setActiveTab('results')}>
              Enter Results
            </Button>
          )
        );
      case 'PendingVerification':
        return (
          canEdit && (
            <Button size="sm" variant="outline" className="gap-1.5" onClick={() => setActiveTab('verification')}>
              <FileCheck2 className="h-3.5 w-3.5" />
              Review &amp; Verify
            </Button>
          )
        );
      default:
        return null;
    }
  }

  const everyItemVerified = order.items.length > 0 && order.items.every((item) => item.status === 'Verified');
  const pendingVerificationItems = order.items.filter((item) => item.status === 'PendingVerification');

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={FlaskConical}
        title={<span className="whitespace-nowrap font-mono">{order.labOrderNumber}</span>}
        titleExtra={
          LAB_RESULT_ENTRY_ONLY ? (
            <Badge variant={enteredCount === resultItems.length && enteredCount > 0 ? 'success' : 'secondary'} className="whitespace-nowrap">
              {enteredCount} of {resultItems.length} tests entered
            </Badge>
          ) : (
            <LabStatusBadge status={order.overallStatus} className="whitespace-nowrap" />
          )
        }
        subtitle={
          <>
            <PatientNameLink patientId={order.patientId} className="font-normal text-inherit hover:text-inherit">
              {order.patientName}
            </PatientNameLink>{' '}
            · <span className="font-mono">{order.patientUhid}</span>
          </>
        }
        backTo={back.backTo}
        backLabel={back.backLabel}
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">

        <Tabs value={activeTab} onValueChange={setActiveTab}>
          {LAB_RESULT_ENTRY_ONLY ? (
            <TabsList>
              <TabsTrigger value="results">Results</TabsTrigger>
              <TabsTrigger value="report">Report</TabsTrigger>
              <TabsTrigger value="overview">Overview</TabsTrigger>
            </TabsList>
          ) : (
            <TabsList>
              <TabsTrigger value="overview">Overview</TabsTrigger>
              <TabsTrigger value="tests">Tests</TabsTrigger>
              <TabsTrigger value="samples">Samples</TabsTrigger>
              <TabsTrigger value="results">Results</TabsTrigger>
              {canEdit && <TabsTrigger value="verification">Verification</TabsTrigger>}
              <TabsTrigger value="report">Report</TabsTrigger>
              <TabsTrigger value="audit">Audit History</TabsTrigger>
            </TabsList>
          )}

          <TabsContent value="overview" className="mt-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <SectionCard title="Patient">
                <dl className="grid grid-cols-1 gap-x-3">
                  <Field label="Name" value={<PatientNameLink patientId={order.patientId}>{order.patientName}</PatientNameLink>} />
                  <Field label="UHID" value={order.patientUhid} />
                </dl>
              </SectionCard>
              <SectionCard title="Billing">
                <dl className="grid grid-cols-1 gap-x-3">
                  <Field
                    label="Invoice"
                    value={
                      <Link to={`/finance/accounts/${order.invoiceId}`} className="text-primary hover:underline">
                        View Invoice
                      </Link>
                    }
                  />
                </dl>
              </SectionCard>
              <SectionCard title="Request">
                <dl className="grid grid-cols-1 gap-x-3">
                  <Field label="Order No." value={order.labOrderNumber} />
                  <Field label="Source" value={order.source ?? '—'} />
                  <Field label="Priority" value={order.priority} />
                  <Field label="Created" value={new Date(order.createdAt).toLocaleString('en-IN')} />
                  {LAB_RESULT_ENTRY_ONLY ? (
                    <Field label="Results" value={`${enteredCount} of ${resultItems.length} tests entered`} />
                  ) : (
                    <Field label="Overall Status" value={<LabStatusBadge status={order.overallStatus} />} />
                  )}
                </dl>
              </SectionCard>
            </div>
          </TabsContent>

          <TabsContent value="tests" className="mt-4">
            <div className="flex flex-col divide-y divide-border rounded-md border border-border">
              {order.items.map((item) => (
                <div key={item.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3">
                  <div className="flex flex-col gap-0.5">
                    <span className="inline-flex items-center gap-1.5 text-sm font-medium text-foreground">
                      {item.testName}
                      {item.packageId && (
                        <span title="Part of a package">
                          <PackageSearch className="h-3.5 w-3.5 text-muted-foreground" />
                        </span>
                      )}
                    </span>
                    {item.sampleType && <span className="text-xs text-muted-foreground">Sample: {item.sampleType}</span>}
                  </div>
                  <div className="flex items-center gap-3">
                    <LabStatusBadge status={item.status} />
                    {itemActions(item)}
                  </div>
                </div>
              ))}
            </div>
          </TabsContent>

          <TabsContent value="samples" className="mt-4">
            <div className="flex flex-col divide-y divide-border rounded-md border border-border">
              {order.items.map((item) => (
                <div key={item.id} className="flex flex-col gap-2 px-4 py-3">
                  <div className="flex items-center justify-between">
                    <span className="text-sm font-medium text-foreground">{item.testName}</span>
                    <LabStatusBadge status={item.status} />
                  </div>
                  <dl className="grid grid-cols-2 gap-x-3 sm:grid-cols-4">
                    <Field label="Sample Type" value={item.sampleType ?? '—'} />
                    <Field label="Collected At" value={item.collectedAt ? new Date(item.collectedAt).toLocaleString('en-IN') : '—'} />
                    <Field label="Location" value={item.collectionLocation ?? '—'} />
                    <Field label="Quantity" value={item.sampleQuantity ?? '—'} />
                  </dl>
                  {item.collectionRemarks && <p className="text-xs text-muted-foreground">Remarks: {item.collectionRemarks}</p>}
                  {item.rejectionReason && (
                    <div className="flex flex-col gap-1 rounded-md border border-destructive/30 bg-destructive/5 p-2">
                      <span className="inline-flex items-center gap-1.5 text-xs font-medium text-destructive">
                        <AlertTriangle className="h-3.5 w-3.5" />
                        Rejected — {item.rejectionReason}
                      </span>
                      {item.rejectionRemarks && <span className="text-xs text-muted-foreground">{item.rejectionRemarks}</span>}
                      <span className="text-xs text-muted-foreground">{item.rejectedAt ? new Date(item.rejectedAt).toLocaleString('en-IN') : ''}</span>
                    </div>
                  )}
                </div>
              ))}
            </div>
          </TabsContent>

          <TabsContent value="results" className="mt-4">
            {saveOrderResultsMutation.isError && (
              <p role="alert" className="mb-4 rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {saveOrderResultsMutation.error instanceof Error ? saveOrderResultsMutation.error.message : 'The results could not be saved.'}
              </p>
            )}
            {saveOrderResultsMutation.isSuccess && !saveOrderResultsMutation.isPending && (
              <p className="mb-4 rounded-md bg-success/10 px-3 py-2 text-sm text-success">Results saved.</p>
            )}
            {!formsReady && (
              <div className="flex items-center justify-center gap-2 py-10 text-sm text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" />
                Loading result forms…
              </div>
            )}
            {formsReady && templateMatches.matches.length > 0 && (
              <div className="mb-4 flex flex-col gap-4">
                {templateMatches.matches.map((match) => (
                  <TemplateResultEntryForm
                    key={match.template.code}
                    match={match}
                    patient={patientRangeContext}
                    ranges={rangeLookup}
                    canEnter={canCreate}
                    isSaving={saveOrderResultsMutation.isPending}
                    onSave={(request: SaveOrderResultsRequest) => saveOrderResultsMutation.mutate({ orderId: order.id, request })}
                  />
                ))}
              </div>
            )}
            {/* Mounted only once the ranges are in: each form reads its defaults when it opens. */}
            <div className={formsReady && templateMatches.unmatched.length > 0 ? 'flex flex-col divide-y divide-border rounded-md border border-border' : 'hidden'}>
              {formsReady && templateMatches.unmatched.map((item) => (
                <div key={item.id} className="flex flex-col gap-2 px-4 py-3">
                  <div className="flex items-center justify-between">
                    <span className="text-sm font-medium text-foreground">{item.testName}</span>
                    {LAB_RESULT_ENTRY_ONLY ? (
                      <Badge variant={hasResults(item) ? 'success' : 'secondary'}>{hasResults(item) ? 'Entered' : 'Not entered'}</Badge>
                    ) : (
                      <LabStatusBadge status={item.status} />
                    )}
                  </div>
                  {item.correctionReason && !LAB_RESULT_ENTRY_ONLY && (
                    <p className="rounded-md border border-warning/30 bg-warning/10 px-2 py-1.5 text-xs text-warning">
                      Sent back for correction: {item.correctionReason}
                    </p>
                  )}
                  {LAB_RESULT_ENTRY_ONLY ? (
                    <ResultEntryForm
                      item={item}
                      alwaysEditable={canCreate}
                      saveLabel="Save Results"
                      defaultParameterName={item.testName}
                      defaultUnit={singleTestDefaults(item).unit}
                      defaultReferenceRange={singleTestDefaults(item).referenceRange}
                      isSavingDraft={
                        saveOrderResultsMutation.isPending && saveOrderResultsMutation.variables?.request.items[0]?.itemId === item.id
                      }
                      isSubmitting={false}
                      onSaveDraft={(parameters) =>
                        saveOrderResultsMutation.mutate({ orderId: order.id, request: { items: [{ itemId: item.id, parameters }] } })
                      }
                    />
                  ) : (
                    <ResultEntryForm
                      item={item}
                      isSavingDraft={saveResultDraftMutation.isPending && saveResultDraftMutation.variables?.itemId === item.id}
                      isSubmitting={submitForVerificationMutation.isPending && submitForVerificationMutation.variables === item.id}
                      onSaveDraft={(parameters) => saveResultDraftMutation.mutate({ itemId: item.id, request: { parameters } })}
                      onSubmitForVerification={async (parameters) => {
                        await saveResultDraftMutation.mutateAsync({ itemId: item.id, request: { parameters } });
                        await submitForVerificationMutation.mutateAsync(item.id);
                      }}
                    />
                  )}
                </div>
              ))}
            </div>
          </TabsContent>

          {canEdit && (
            <TabsContent value="verification" className="mt-4">
              {pendingVerificationItems.length === 0 ? (
                <p className="rounded-lg border border-dashed border-border py-10 text-center text-sm text-muted-foreground">
                  No items awaiting verification.
                </p>
              ) : (
                <div className="flex flex-col gap-4">
                  {pendingVerificationItems.map((item) => (
                    <div key={item.id} className="flex flex-col gap-2 rounded-lg border border-border p-3">
                      <span className="text-sm font-medium text-foreground">{item.testName}</span>
                      <VerificationPanel
                        item={item}
                        isVerifying={verifyMutation.isPending && verifyMutation.variables === item.id}
                        isRejecting={rejectForCorrectionMutation.isPending && rejectForCorrectionMutation.variables?.itemId === item.id}
                        onVerify={() => verifyMutation.mutate(item.id)}
                        onRejectForCorrection={(reason) => rejectForCorrectionMutation.mutate({ itemId: item.id, request: { reason } })}
                      />
                    </div>
                  ))}
                </div>
              )}
            </TabsContent>
          )}

          <TabsContent value="report" className="mt-4">
            <div className="flex flex-col gap-4">
              <div className="flex flex-wrap items-center gap-2">
                <Button
                  variant={LAB_RESULT_ENTRY_ONLY ? 'default' : 'outline'}
                  className="gap-1.5"
                  disabled={LAB_RESULT_ENTRY_ONLY && enteredCount === 0}
                  onClick={() => window.print()}
                >
                  <Printer className="h-4 w-4" />
                  Print
                </Button>
                {LAB_RESULT_ENTRY_ONLY && (
                  <span className="text-xs text-muted-foreground">
                    {enteredCount === 0
                      ? 'Enter results on the Results tab to print the report.'
                      : `Prints the ${enteredCount} test${enteredCount === 1 ? '' : 's'} with results. Edit a result and print again to update the report.`}
                  </span>
                )}
                {canEdit && !LAB_RESULT_ENTRY_ONLY && (
                  <Button
                    className="gap-1.5"
                    disabled={!everyItemVerified || Boolean(order.reportGeneratedAt) || generateReportMutation.isPending}
                    onClick={() => generateReportMutation.mutate(order.id)}
                  >
                    <FileCheck2 className="h-4 w-4" />
                    {generateReportMutation.isPending ? 'Generating…' : 'Generate Report'}
                  </Button>
                )}
                {canEdit && !LAB_RESULT_ENTRY_ONLY && (
                  <Button
                    variant="success"
                    className="gap-1.5"
                    disabled={!order.reportGeneratedAt || Boolean(order.reportReleasedAt) || releaseReportMutation.isPending}
                    onClick={() => releaseReportMutation.mutate(order.id)}
                  >
                    <SendToBack className="h-4 w-4" />
                    {releaseReportMutation.isPending ? 'Releasing…' : 'Release Report'}
                  </Button>
                )}
                {!LAB_RESULT_ENTRY_ONLY && !everyItemVerified && !order.reportGeneratedAt && (
                  <span className="text-xs text-muted-foreground">Every test must be verified before a report can be generated.</span>
                )}
                {order.reportReleasedAt && <Badge variant="success">Released {new Date(order.reportReleasedAt).toLocaleString('en-IN')}</Badge>}
              </div>

              <div className="rounded-lg border border-border bg-muted/20 p-4">
                <p className="mb-3 text-xs text-muted-foreground">
                  {LAB_RESULT_ENTRY_ONLY ? 'Report preview: this is what prints.' : 'Print preview (visible on the printed page only):'}
                </p>
                <LabReportPrintTemplate order={order} entryOnly={LAB_RESULT_ENTRY_ONLY} patient={patient ? patientRangeContext : undefined} />
              </div>
            </div>
          </TabsContent>

          <TabsContent value="audit" className="mt-4">
            <LabOrderAuditTrail order={order} />
          </TabsContent>
        </Tabs>
      </div>

      {collectingItem && (
        <SampleCollectionDialog
          testName={collectingItem.testName}
          isRecollection={collectingItem.status === 'RecollectionRequired'}
          isSaving={collectSampleMutation.isPending}
          onConfirm={(request) =>
            collectSampleMutation.mutate({ itemId: collectingItem.id, request }, { onSuccess: () => setCollectingItem(null) })
          }
          onCancel={() => setCollectingItem(null)}
        />
      )}

      {rejectingItem && (
        <SampleRejectionDialog
          testName={rejectingItem.testName}
          isSaving={rejectSampleMutation.isPending}
          onConfirm={(request) => rejectSampleMutation.mutate({ itemId: rejectingItem.id, request }, { onSuccess: () => setRejectingItem(null) })}
          onCancel={() => setRejectingItem(null)}
        />
      )}
    </div>
  );
}
