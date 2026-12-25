import { ApiError, NetworkError, type RadiologyListItem, type VisitLabel } from '@hms/shared';
import { ArrowLeft, CheckCircle2, Loader2, Printer } from 'lucide-react';
import { useState } from 'react';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { useToast } from '@/components/ui/toast-context';
import { LABEL_SIZE, LabelPrint, OpTestLabel, useLabelPrint, useVisitLabelQuery, type OpTestLabelFields } from '@/features/labels';
import { useCompleteScanMutation } from '../hooks/useCompleteScanMutation';
import { formatScanTime, scanPatientInitials, scanPatientName } from '../scanRow';
import { BillingStatusBadge, ScanStatusBadge } from './ScanBadges';

/** Why a pending scan can't be completed yet, in the scan room's words — or null when it can. */
function completeBlockReason(scan: RadiologyListItem): string | null {
  switch (scan.billingStatus) {
    case 'Paid':
      return null;
    case 'OnHold':
      return 'A discount on this bill is waiting for approval. The scan can be completed once it is paid.';
    case 'Cancelled':
      return 'This bill was cancelled, so the scan can’t be completed.';
    default:
      return 'This scan isn’t paid for yet. Collect the payment at the counter first.';
  }
}

function describeError(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof NetworkError) return 'Could not reach the server — the scan was NOT completed. Check the connection and try again.';
  return 'Something went wrong — the scan was NOT completed. Please try again.';
}

/** The scan's OP test label (ADR-273). `visit` fills in the OP No, token, date of visit and case,
 * which print blank without it. `doneAt` stands in for the completion time in the preview. */
function scanLabelFields(scan: RadiologyListItem, visit: VisitLabel | undefined, doneAt?: string | null): OpTestLabelFields {
  return {
    uhid: scan.patientUhid,
    patientName: scan.patientFirstName ? [scan.patientFirstName, scan.patientLastName].filter(Boolean).join(' ') : scan.patientName,
    age: scan.patientAge,
    gender: scan.patientGender,
    isIpVisit: Boolean(visit?.visitType && visit.visitType !== 'OP'),
    visitNumber: visit?.visitNumber,
    tokenLabel: visit?.tokenLabel,
    caseText: visit?.case,
    visitedAt: visit?.visitedAt,
    consultantName: scan.consultantName ?? visit?.consultantName,
    testName: scan.serviceName ?? '',
    doneAt: doneAt ?? scan.scanCompletedAt,
  };
}

interface SelectedScanPanelProps {
  scan: RadiologyListItem;
  onScanChange: (scan: RadiologyListItem) => void;
  onBack: () => void;
}

/**
 * One picked scan on the Radiology page (ADR-211): the patient, the scan and where it stands,
 * and "Complete scan". Completing opens the label as it will print; "Complete & print label"
 * marks the scan done (the server stamps the time, which the label prints as Done On) and sends
 * the label to the printer. A scan is completed once — after that only "Reprint label" is
 * offered, for a label that jammed or tore. The visit's details are read again for each label, so
 * a reprint has a case the doctor entered after the scan.
 */
export function SelectedScanPanel({ scan, onScanChange, onBack }: SelectedScanPanelProps) {
  const { toast } = useToast();
  const completeScan = useCompleteScanMutation();
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [previewAt, setPreviewAt] = useState<string | null>(null);
  const { label, printLabel } = useLabelPrint<OpTestLabelFields>();
  const visit = useVisitLabelQuery({ patientId: scan.patientId, visitId: scan.visitId, consultantId: scan.consultantId });

  const isCompleted = Boolean(scan.scanCompletedAt);
  const blockReason = isCompleted ? null : completeBlockReason(scan);

  function openConfirm() {
    completeScan.reset();
    void visit.refetch();
    setPreviewAt(new Date().toISOString());
    setConfirmOpen(true);
  }

  function handleComplete() {
    completeScan.mutate(scan, {
      onSuccess: (updated) => {
        setConfirmOpen(false);
        onScanChange(updated);
        toast({ title: 'Scan completed', description: `${updated.serviceName ?? 'Scan'} — label sent to the printer.`, variant: 'success' });
        printLabel(scanLabelFields(updated, visit.data));
      },
    });
  }

  async function handleReprint() {
    const { data, isError } = await visit.refetch();
    if (isError) {
      toast({ title: 'Label not printed', description: 'The visit details could not be loaded. Please try again.', variant: 'error' });
      return;
    }
    printLabel(scanLabelFields(scan, data));
  }

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card px-4 py-3">
        <div className="flex items-center gap-3">
          <div
            className="flex h-10 w-10 items-center justify-center rounded-full bg-fuchsia-100 text-sm font-semibold text-fuchsia-700 dark:bg-fuchsia-500/20 dark:text-fuchsia-300"
            aria-hidden
          >
            {scanPatientInitials(scan)}
          </div>
          <div>
            <PatientNameLink patientId={scan.patientId}>{scanPatientName(scan)}</PatientNameLink>
            <p className="text-xs text-muted-foreground">
              UHID {scan.patientUhid}
              {scan.patientAge != null && ` · ${scan.patientAge} Yrs`}
              {scan.patientGender && ` · ${scan.patientGender}`}
            </p>
          </div>
        </div>
        <Button variant="outline" size="sm" onClick={onBack}>
          <ArrowLeft className="mr-2 h-4 w-4" />
          Back to scans
        </Button>
      </div>

      <div className="flex flex-wrap items-start justify-between gap-4 rounded-lg border border-border bg-card px-4 py-4">
        <div className="flex min-w-0 flex-col gap-2">
          <p className="text-base font-semibold text-foreground">{scan.serviceName ?? 'Scan'}</p>
          <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
            <dt className="text-muted-foreground">Bill No</dt>
            <dd className="text-foreground">{scan.invoiceNumber}</dd>
            <dt className="text-muted-foreground">Billed at</dt>
            <dd className="text-foreground">{formatScanTime(scan.createdAt)}</dd>
            <dt className="text-muted-foreground">Ref. by</dt>
            <dd className="text-foreground">{scan.consultantName ?? '—'}</dd>
            <dt className="text-muted-foreground">Status</dt>
            <dd className="flex flex-wrap items-center gap-2">
              <ScanStatusBadge scan={scan} />
              <BillingStatusBadge status={scan.billingStatus} />
            </dd>
          </dl>
        </div>

        <div className="flex flex-col items-end gap-2">
          {isCompleted ? (
            <>
              <p className="flex items-center gap-1.5 text-sm font-medium text-success">
                <CheckCircle2 className="h-4 w-4" />
                Completed {formatScanTime(scan.scanCompletedAt!)}
              </p>
              <Button variant="outline" onClick={() => void handleReprint()} disabled={visit.isFetching}>
                {visit.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Printer className="mr-2 h-4 w-4" />}
                Reprint label
              </Button>
            </>
          ) : (
            <>
              <Button onClick={openConfirm} disabled={blockReason !== null}>
                <CheckCircle2 className="mr-2 h-4 w-4" />
                Complete scan
              </Button>
              {blockReason && <p className="max-w-xs text-right text-xs text-muted-foreground">{blockReason}</p>}
            </>
          )}
        </div>
      </div>

      <Dialog open={confirmOpen} onOpenChange={(open) => !completeScan.isPending && setConfirmOpen(open)}>
        <DialogContent className="max-w-[min(42rem,calc(100vw-2rem))]">
          <DialogHeader>
            <DialogTitle>Complete scan</DialogTitle>
            <DialogDescription>
              This label prints on the label printer, and the scan is marked completed. A completed scan can’t be completed again — only its label reprinted.
            </DialogDescription>
          </DialogHeader>

          <div className="flex justify-center overflow-x-auto rounded-md border border-dashed border-border bg-muted/40 p-4">
            <div className="shadow-md">
              <OpTestLabel fields={scanLabelFields(scan, visit.data, previewAt)} />
            </div>
          </div>
          <p className="text-xs text-muted-foreground">
            Label {LABEL_SIZE.widthMm} × {LABEL_SIZE.heightMm} mm. Done On is stamped when you complete the scan.
          </p>

          {visit.isError && !visit.data && !visit.isFetching && (
            <div role="alert" className="flex flex-wrap items-center justify-between gap-2 rounded-md bg-warning/10 px-3 py-2 text-sm text-warning">
              <span>The visit details could not be loaded: OP No, Token No, DOV and Case will print blank.</span>
              <Button variant="outline" size="sm" onClick={() => void visit.refetch()}>
                Try again
              </Button>
            </div>
          )}

          {completeScan.isError && (
            <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {describeError(completeScan.error)}
            </p>
          )}

          <DialogFooter>
            <Button variant="outline" onClick={() => setConfirmOpen(false)} disabled={completeScan.isPending}>
              Cancel
            </Button>
            <Button onClick={handleComplete} disabled={completeScan.isPending || visit.isFetching}>
              {completeScan.isPending || visit.isFetching ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Printer className="mr-2 h-4 w-4" />}
              Complete &amp; print label
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {label && (
        <LabelPrint>
          <OpTestLabel fields={label} />
        </LabelPrint>
      )}
    </>
  );
}
