import type { DocumentResponse } from '@hms/shared';
import { Eye } from 'lucide-react';
import { Link } from 'react-router-dom';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { formatReportDateTime } from '@/lib/reportDateRange';
import type { PatientFile, PatientLabReport } from '../hooks/usePatientFiles';
import { PatientDocumentRow } from './PatientDocumentRow';

/**
 * A lab report among the patient's documents (ADR-275), laid out like an uploaded file's row. View
 * opens the lab order's Report tab, where it is printed. It opens in a new tab like an uploaded
 * file, with rel="opener" so the new tab keeps the sign-in (see PatientNameLink).
 */
function LabReportRow({ report }: { report: PatientLabReport }) {
  const isComplete = report.testNames.length === report.testCount;
  const tests = report.testNames.join(', ');
  return (
    <div className="flex items-center justify-between gap-2 py-1.5 text-sm">
      <div className="min-w-0">
        <p className="truncate font-medium text-foreground">Lab Report {report.labOrderNumber}</p>
        <p className="truncate text-xs text-muted-foreground" title={tests}>
          {formatReportDateTime(report.generatedAt)} · {tests}
        </p>
      </div>
      <div className="flex shrink-0 items-center gap-1.5">
        <Badge variant={isComplete ? 'success' : 'warning'} className="text-[10px]">
          {isComplete ? 'Available' : `${report.testNames.length} of ${report.testCount} tests`}
        </Badge>
        <Button asChild variant="ghost" size="icon" className="h-7 w-7">
          <Link to={`/diagnostics/lab/orders/${report.orderId}?tab=report`} target="_blank" rel="opener" aria-label={`View Lab Report ${report.labOrderNumber}`}>
            <Eye className="h-3.5 w-3.5" />
          </Link>
        </Button>
      </div>
    </div>
  );
}

/** One line of the patient's Documents: an uploaded file or a lab report. `onDelete` is for
 * uploaded files only; a lab report belongs to its lab order. */
export function PatientFileRow({ file, onDelete }: { file: PatientFile; onDelete?: (document: DocumentResponse) => void }) {
  return file.kind === 'labReport' ? <LabReportRow report={file.report} /> : <PatientDocumentRow document={file.document} onDelete={onDelete} />;
}
