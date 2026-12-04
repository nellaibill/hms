import { ALLOWED_MIME_TYPES, MAX_FILE_SIZE_BYTES, VALIDATION_MESSAGES } from './constants';
import type { DocumentUploadFormValues } from './types';

export interface UploadFormErrors {
  entityType?: string;
  entity?: string;
  documentType?: string;
  file?: string;
}

export function validateUploadForm(values: DocumentUploadFormValues): UploadFormErrors {
  const errors: UploadFormErrors = {};

  if (!values.entityType) {
    errors.entityType = VALIDATION_MESSAGES.entityTypeRequired;
  } else if (!values.entityId?.trim()) {
    // Existence is authoritative on the server (404 OwnerNotFound) — this only guards against
    // submitting the form with the field left blank.
    errors.entity = VALIDATION_MESSAGES.entityRequired;
  }

  if (!values.documentType) {
    errors.documentType = VALIDATION_MESSAGES.documentTypeRequired;
  }

  if (!values.file) {
    errors.file = VALIDATION_MESSAGES.fileRequired;
  } else {
    const fileError = validateDocumentFile(values.file);
    if (fileError) errors.file = fileError;
  }

  return errors;
}

/** The file checks every document upload runs before sending — the allowed formats (PDF, JPG,
 * PNG, DOCX, XLSX; never audio or video) and the size limit. The server checks the same again,
 * plus the file's real content (FileSignatureValidator). Null when the file passes. */
export function validateDocumentFile(file: File): string | null {
  if (!ALLOWED_MIME_TYPES.includes(file.type)) return VALIDATION_MESSAGES.unsupportedFormat;
  if (file.size > MAX_FILE_SIZE_BYTES) return VALIDATION_MESSAGES.fileTooLarge;
  return null;
}

export function isUploadFormValid(errors: UploadFormErrors): boolean {
  return Object.keys(errors).length === 0;
}
