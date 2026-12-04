import type { DocumentResponse } from '@hms/shared';
import { API_DOCUMENT_TYPE_TO_UI } from '@/features/documents/constants';
import { humanize } from './humanize';

/** A document type as people read it: "ID Proof", "Previous Consultation Form" (ADR-177). */
export function documentTypeLabel(documentType: DocumentResponse['documentType']): string {
  return API_DOCUMENT_TYPE_TO_UI[documentType] ?? humanize(documentType);
}
