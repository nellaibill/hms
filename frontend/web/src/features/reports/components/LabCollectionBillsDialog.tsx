import { Link } from 'react-router-dom';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { formatShortInvoiceNumber } from '@/features/billing';
import { formatRupees } from '@/features/diagnostics';
import { formatReportDate } from '@/lib/reportDateRange';
import type { LabCollectionLine, LabColumn } from '../labCollectionReport';

interface LabCollectionBillsDialogProps {
  column: LabColumn;
  /** The column's lines: every test behind its total. */
  lines: LabCollectionLine[];
  total: number;
  periodLine: string;
  onClose: () => void;
}

/** The patients and bills behind one lab's total on the Lab Collection report (ADR-286), to check
 * against the lab's own statement. Read-only. */
export function LabCollectionBillsDialog({ column, lines, total, periodLine, onClose }: LabCollectionBillsDialogProps) {
  const right = 'px-3 py-2 text-right tabular-nums whitespace-nowrap';
  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="flex max-h-[85vh] max-w-4xl flex-col">
        <DialogHeader>
          <DialogTitle>
            {column.label} — {formatRupees(total)}
          </DialogTitle>
          <DialogDescription>{periodLine}</DialogDescription>
        </DialogHeader>
        <div className="mt-4 min-h-0 overflow-auto rounded-lg border border-border">
          <table className="w-full text-sm">
            <thead className="sticky top-0 bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
              <tr>
                <th className="px-3 py-2">Date</th>
                <th className="px-3 py-2">Bill No</th>
                <th className="px-3 py-2">Patient</th>
                <th className="px-3 py-2">Test</th>
                <th className="px-3 py-2 text-right">Qty</th>
                <th className="px-3 py-2 text-right">Charge</th>
                <th className="px-3 py-2 text-right">{column.label}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {lines.map((line) => (
                <tr key={line.id}>
                  <td className="whitespace-nowrap px-3 py-2">{formatReportDate(line.date)}</td>
                  <td className="whitespace-nowrap px-3 py-2">
                    <Link to={`/finance/accounts/${line.invoiceId}`} className="font-mono text-xs text-primary hover:underline">
                      {formatShortInvoiceNumber(line.invoiceNumber)}
                    </Link>
                  </td>
                  <td className="px-3 py-2">
                    <PatientNameLink patientId={line.patientId}>{line.patientName}</PatientNameLink>
                  </td>
                  <td className="px-3 py-2">{line.test}</td>
                  <td className={right}>{line.quantity}</td>
                  <td className={right}>{formatRupees(line.charge)}</td>
                  <td className={right}>{formatRupees(line.labShare)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </DialogContent>
    </Dialog>
  );
}
