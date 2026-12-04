export const ENTITY_TYPES = [
  'Patient',
  'Staff',
  'Doctor',
  'Appointment',
  'Admission',
  'Lab',
  'Radiology',
  'Billing',
  'Asset',
  'Vendor',
] as const;

export type EntityType = (typeof ENTITY_TYPES)[number];

/** Every type a stored document can have, for showing and filtering documents. Registration
 * still files the patient's ID proof as "ID Proof" and the photo as "Other", and older uploads
 * keep their type, so none of these can go. */
export const DOCUMENT_TYPES = [
  'Consultation Form',
  'Prescription Form',
  'Previous Consultation Form',
  'Investigation',
  'Certificates',
  'Other',
  'ID Proof',
  'Prescription',
  'Invoice',
  'Consent Form',
  'Insurance',
] as const;

export type DocumentType = (typeof DOCUMENT_TYPES)[number];

/** The types offered in the Upload Document dialog: only these six, in this order (user's list,
 * 4 Dec 2026). "Investigation" is the stored Report type and "Certificates" the stored
 * Certificate type. */
export const UPLOAD_DOCUMENT_TYPES = [
  'Consultation Form',
  'Prescription Form',
  'Previous Consultation Form',
  'Investigation',
  'Certificates',
  'Other',
] as const satisfies readonly DocumentType[];

export type DocumentStatusFilter = 'All' | 'Active' | 'Archived';

/**
 * Mirrors the single generic `Document` table (HMS.Modules.Documents) — EntityType + EntityId
 * is the only link to the owning record, so this module never needs to know anything about
 * Patients, Staff, Billing, etc. beyond that pair.
 */
export interface HmsDocument {
  id: string;
  entityType: EntityType;
  entityId: string;
  documentType: DocumentType;
  /** The backend only exposes OriginalFileName (its internal storage key is never returned) —
   * this mirrors that value; there is no separate "system" file name. */
  fileName: string;
  originalFileName: string;
  fileSize: number;
  mimeType: string;
  /** The uploader's user id (Guid) — resolve to a display name via a directory lookup
   * (see hooks/useDirectories.ts), since the API only returns the raw id. */
  uploadedBy: string;
  uploadedAt: string;
  isArchived: boolean;
}

export interface DocumentUploadFormValues {
  entityType: EntityType | '';
  entityId: string;
  documentType: DocumentType | '';
  file: File | null;
  /** Optional — the patient visit to file the document under (only offered when the upload
   * dialog is given the patient's visits). */
  visitId?: string | null;
}

export interface DocumentFilters {
  entityType?: EntityType;
  entityId?: string;
  documentType?: DocumentType;
  uploadedBy?: string;
  dateFrom?: string;
  dateTo?: string;
  status: DocumentStatusFilter;
  search?: string;
}

export function createEmptyFilters(): DocumentFilters {
  return { status: 'All' };
}

export function isFiltersEmpty(filters: DocumentFilters): boolean {
  return (
    !filters.entityType &&
    !filters.entityId &&
    !filters.documentType &&
    !filters.uploadedBy &&
    !filters.dateFrom &&
    !filters.dateTo &&
    filters.status === 'All' &&
    !filters.search
  );
}
