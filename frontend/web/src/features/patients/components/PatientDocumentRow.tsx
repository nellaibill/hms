import type { DocumentResponse } from '@hms/shared';
import { Download, Eye, Trash2 } from 'lucide-react';
import { Badge, type BadgeProps } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { documentTypeLabel } from '../documentTypeLabel';
import { openDocument } from '../openDocument';

function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function documentStatusBadgeVariant(status: DocumentResponse['status']): BadgeProps['variant'] {
  if (status === 'Available') return 'success';
  if (status === 'Pending') return 'warning';
  return 'destructive';
}

/**
 * One of a patient's documents: file name, type and size, its scan status, and View/Download
 * once it's Available. Used by the patient page (Overview's Recent Documents, the Documents tab)
 * and the OPD consultation's Uploads card, so a document reads the same everywhere.
 *
 * `onDelete` is only passed where deleting is offered (the Documents tab, gated on
 * records-compliance.delete or patient-management.delete, and the OPD consultation's Uploads
 * card, ADR-178) — elsewhere the row stays read-only.
 * Delete is offered for every status, so a Quarantined upload can be cleared too.
 */
export function PatientDocumentRow({ document, onDelete }: { document: DocumentResponse; onDelete?: (document: DocumentResponse) => void }) {
  return (
    <div className="flex items-center justify-between gap-2 py-1.5 text-sm">
      <div className="min-w-0">
        <p className="truncate font-medium text-foreground">{document.originalFileName}</p>
        <p className="text-xs text-muted-foreground">
          {documentTypeLabel(document.documentType)} · {formatFileSize(document.sizeBytes)}
        </p>
      </div>
      <div className="flex shrink-0 items-center gap-1.5">
        <Badge variant={documentStatusBadgeVariant(document.status)} className="text-[10px]">
          {document.status}
        </Badge>
        {document.status === 'Available' && (
          <>
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="h-7 w-7"
              aria-label={`View ${document.originalFileName}`}
              onClick={() => openDocument(document, 'view')}
            >
              <Eye className="h-3.5 w-3.5" />
            </Button>
            <Button
              type="button"
              variant="ghost"
              size="icon"
              className="h-7 w-7"
              aria-label={`Download ${document.originalFileName}`}
              onClick={() => openDocument(document, 'download')}
            >
              <Download className="h-3.5 w-3.5" />
            </Button>
          </>
        )}
        {onDelete && (
          <Button
            type="button"
            variant="ghost"
            size="icon"
            className="h-7 w-7 text-destructive hover:text-destructive"
            aria-label={`Delete ${document.originalFileName}`}
            onClick={() => onDelete(document)}
          >
            <Trash2 className="h-3.5 w-3.5" />
          </Button>
        )}
      </div>
    </div>
  );
}
