import { ApiError, NetworkError, type RadiologyListItem } from '@hms/shared';
import { ArrowLeft, CheckCircle2, Loader2, Printer } from 'lucide-react';
import { useState } from 'react';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { useToast } from '@/components/ui/toast-context';
import { useCompleteScanMutation } from '../hooks/useCompleteScanMutation';
import { SCAN_LABEL_SIZE, scanLabelFields, type ScanLabelFields } from '../scanLabel';
import { formatScanTime, scanPatientInitials, scanPatientName } from '../scanRow';
import { BillingStatusBadge, ScanStatusBadge } from './ScanBadges';
import { ScanLabel } from './ScanLabel';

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

interface SelectedScanPanelProps {
  scan: RadiologyListItem;
  onScanChange: (scan: RadiologyListItem) => void;
  onBack: () => void;
}

/**
 * One picked scan on the Radiology page (ADR-211): the patient, the scan and where it stands,
 * and "Complete scan". Completing opens the label as it will print; "Complete & print label"
 * marks the scan done (the server stamps the time, which the label prints as SCDate) and sends
 * the label to the printer. A scan is completed once — after that only "Reprint label" is
 * offered, for a label that jammed or tore, and it prints the same times.
 */
export function SelectedScanPanel({ scan, onScanChange, onBack }: SelectedScanPanelProps) {
  const { toast } = useToast();
  const completeScan = useCompleteScanMutation();
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [previewAt, setPreviewAt] = useState<string | null>(null);
  const [printFields, setPrintFields] = useState<ScanLabelFields | null>(null);

  const isCompleted = Boolean(scan.scanCompletedAt);
  const blockReason = isCompleted ? null : completeBlockReason(scan);

  function printLabel(fields: ScanLabelFields) {
    setPrintFields(fields);
    // Let the label render into the print target before the print dialog reads the page.
    setTimeout(() => window.print(), 100);
  }

  function openConfirm() {
    completeScan.reset();
    setPreviewAt(new Date().toISOString());
    setConfirmOpen(true);
  }

  function handleComplete() {
    completeScan.mutate(scan, {
      onSuccess: (updated) => {
        setConfirmOpen(false);
        onScanChange(updated);
        toast({ title: 'Scan completed', description: `${updated.serviceName ?? 'Scan'} — label sent to the printer.`, variant: 'success' });
        printLabel(scanLabelFields(updated));
      },
    });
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
              <Button variant="outline" onClick={() => printLabel(scanLabelFields(scan))}>
                <Printer className="mr-2 h-4 w-4" />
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
              <ScanLabel fields={scanLabelFields(scan, previewAt)} />
            </div>
          </div>
          <p className="text-xs text-muted-foreground">
            Label {SCAN_LABEL_SIZE.widthMm} × {SCAN_LABEL_SIZE.heightMm} mm. SCDate is stamped when you complete the scan.
          </p>

          {completeScan.isError && (
            <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {describeError(completeScan.error)}
            </p>
          )}

          <DialogFooter>
            <Button variant="outline" onClick={() => setConfirmOpen(false)} disabled={completeScan.isPending}>
              Cancel
            </Button>
            <Button onClick={handleComplete} disabled={completeScan.isPending}>
              {completeScan.isPending ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Printer className="mr-2 h-4 w-4" />}
              Complete &amp; print label
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {printFields && (
        <div className="print-target hidden print:block">
          <style>{`@media print { @page { size: ${SCAN_LABEL_SIZE.widthMm}mm ${SCAN_LABEL_SIZE.heightMm}mm; margin: 0; } }`}</style>
          <ScanLabel fields={printFields} />
        </div>
      )}
    </>
  );
}
