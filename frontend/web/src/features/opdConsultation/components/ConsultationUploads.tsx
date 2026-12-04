import type { DocumentResponse, DocumentType } from '@hms/shared';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { FileText, History, Loader2, ScrollText } from 'lucide-react';
import { useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { useToast } from '@/components/ui/toast-context';
import { useAuth } from '@/features/auth/AuthContext';
import { ACCEPT_ATTRIBUTE, ACCEPTED_EXTENSIONS_LABEL, MAX_FILE_SIZE_MB } from '@/features/documents/constants';
import { validateDocumentFile } from '@/features/documents/validation';
// Straight from the files, not the patients feature's index: PatientDetails (in that index)
// imports this feature's index, and going through both indexes would make an import cycle.
import { PatientDocumentRow } from '@/features/patients/components/PatientDocumentRow';
import { documentTypeLabel } from '@/features/patients/documentTypeLabel';
import { usePatientDocumentsQuery } from '@/features/patients/hooks/usePatientDocumentsQuery';
import { patientDocumentsQueryKey } from '@/features/patients/hooks/usePatientDocumentUrl';
import { useDeletePatientDocumentMutation } from '@/features/patients/hooks/usePatientMutations';
import { documentsApi } from '@/services/apiClient';

type ConsultationUploadType = Extract<DocumentType, 'ConsultationForm' | 'PrescriptionForm' | 'PreviousConsultation'>;

const UPLOAD_BUTTONS: { type: ConsultationUploadType; label: string; icon: React.ElementType }[] = [
  { type: 'ConsultationForm', label: 'Upload Consultation Form', icon: FileText },
  { type: 'PrescriptionForm', label: 'Upload Prescription Form', icon: ScrollText },
  { type: 'PreviousConsultation', label: 'Upload Previous Consultation Form', icon: History },
];

// The same permissions DocumentsController.Upload accepts (ADR-130, ADR-177).
const UPLOAD_PERMISSIONS = ['records-compliance.create', 'patient-management.create', 'patient-management.edit', 'clinical-care.edit'];

// ADR-178: who may delete one of these uploads — the same rules DocumentsController.Delete and
// DocumentService.DeleteAsync apply. The front desk never; a role with a delete permission
// (Admin, Super Admin) any; a doctor (clinical-care.edit) only what they uploaded themselves.
const DELETE_ANY_PERMISSIONS = ['records-compliance.delete', 'patient-management.delete'];

interface ConsultationUploadsProps {
  patientId: string;
  /** The consultation's visit — every upload is filed under it. */
  visitId: string;
}

/**
 * ADR-177: the OPD consultation's three upload buttons — the scanned consultation form, the
 * prescription form, and an earlier consultation sheet the patient brought. Each one opens the
 * file picker and uploads the file at once as one of the patient's documents (owner = this
 * patient, filed under this visit), so it is stored in the patient's own folder and shows on the
 * patient page's Documents tab under this visit. Below the buttons, every document filed under
 * this visit is listed with View/Download, and Delete for whoever may remove it (ADR-178).
 *
 * It works on a completed consultation too (a form is often scanned after the doctor finishes),
 * and for anyone who may add patient documents, not only the doctor.
 */
export function ConsultationUploads({ patientId, visitId }: ConsultationUploadsProps) {
  const { user, hasPermission } = useAuth();
  const canUpload = UPLOAD_PERMISSIONS.some((key) => hasPermission(key));
  const canDeleteAny = DELETE_ANY_PERMISSIONS.some((key) => hasPermission(key));
  const canDelete = (document: DocumentResponse) =>
    user?.role !== 'receptionist' &&
    (canDeleteAny || (hasPermission('clinical-care.edit') && !!user && document.uploadedByUserId === user.id));
  const deleteMutation = useDeletePatientDocumentMutation(patientId);
  const [pendingDelete, setPendingDelete] = useState<DocumentResponse | null>(null);
  const closeDeleteDialog = () => {
    setPendingDelete(null);
    deleteMutation.reset();
  };
  const { toast } = useToast();
  const queryClient = useQueryClient();
  const inputRef = useRef<HTMLInputElement>(null);
  // Which button opened the file picker — a ref, read once the picker returns a file.
  const pendingType = useRef<ConsultationUploadType | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { data: documents, isPending: documentsPending } = usePatientDocumentsQuery(patientId);
  const visitDocuments = (documents ?? [])
    .filter((document) => document.visitId === visitId && !document.isArchived)
    .sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime());

  const upload = useMutation({
    mutationFn: ({ file, documentType }: { file: File; documentType: ConsultationUploadType }) =>
      documentsApi.uploadDocument(file, {
        ownerType: 'Patient',
        ownerId: patientId,
        documentType,
        visitId,
      }),
    onSuccess: (document) => {
      // The patient page's lists share this key prefix, and the Documents page uses ['documents'].
      queryClient.invalidateQueries({ queryKey: patientDocumentsQueryKey(patientId) });
      queryClient.invalidateQueries({ queryKey: ['documents'] });
      toast({
        title: `${documentTypeLabel(document.documentType)} uploaded`,
        description: `${document.originalFileName} is saved to the patient's documents.`,
        variant: 'success',
      });
    },
    onError: (err: unknown, { file }) => {
      setError(`${file.name}: ${err instanceof Error ? err.message : 'Upload failed. Please try again.'}`);
    },
  });

  function chooseFile(documentType: ConsultationUploadType) {
    setError(null);
    pendingType.current = documentType;
    inputRef.current?.click();
  }

  function handleFileChange(event: React.ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    // Cleared so picking the same file again (e.g. after an error) still fires a change.
    event.target.value = '';
    const documentType = pendingType.current;
    if (!file || !documentType) return;
    const fileError = validateDocumentFile(file);
    if (fileError) {
      setError(`${file.name}: ${fileError} Allowed: ${ACCEPTED_EXTENSIONS_LABEL}, up to ${MAX_FILE_SIZE_MB} MB.`);
      return;
    }
    upload.mutate({ file, documentType });
  }

  const uploadingType = upload.isPending ? upload.variables?.documentType : undefined;
  const countOf = (type: ConsultationUploadType) => visitDocuments.filter((document) => document.documentType === type).length;

  return (
    <div className="flex flex-col gap-3">
      <input
        ref={inputRef}
        type="file"
        accept={ACCEPT_ATTRIBUTE}
        className="sr-only"
        tabIndex={-1}
        aria-hidden="true"
        onChange={handleFileChange}
        data-testid="consultation-upload-input"
      />

      {/* The disabled tiles' hover note sits on this wrapper: a disabled Button has pointer-events-none. */}
      <div className="grid grid-cols-1 gap-2 sm:grid-cols-3" title={canUpload ? undefined : "You don't have permission to upload patient documents."}>
        {UPLOAD_BUTTONS.map(({ type, label, icon: Icon }) => {
          const count = countOf(type);
          const isUploading = uploadingType === type;
          return (
            <Button
              key={type}
              type="button"
              variant="outline"
              disabled={!canUpload || upload.isPending}
              onClick={() => chooseFile(type)}
              className="h-auto flex-col gap-1.5 whitespace-normal px-3 py-3 text-center"
            >
              {isUploading ? <Loader2 className="h-5 w-5 animate-spin text-primary" /> : <Icon className="h-5 w-5 text-primary" />}
              <span className="text-sm font-medium leading-tight">{isUploading ? 'Uploading…' : label}</span>
              <span className="text-xs font-normal text-muted-foreground">{count > 0 ? `${count} uploaded` : 'None yet'}</span>
            </Button>
          );
        })}
      </div>
      <p className="text-xs text-muted-foreground">
        {ACCEPTED_EXTENSIONS_LABEL} · up to {MAX_FILE_SIZE_MB} MB. Saved to the patient's documents under this visit.
      </p>
      {error && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {error}
        </p>
      )}

      <div className="flex flex-col">
        <h3 className="border-b border-border pb-1.5 text-sm font-semibold text-foreground">Documents for this visit</h3>
        {documentsPending ? (
          <p className="flex items-center gap-2 py-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            Loading documents…
          </p>
        ) : visitDocuments.length === 0 ? (
          <p className="py-2 text-sm text-muted-foreground">No documents uploaded for this visit yet.</p>
        ) : (
          <div className="flex flex-col divide-y divide-border">
            {visitDocuments.map((document) => (
              <PatientDocumentRow key={document.id} document={document} onDelete={canDelete(document) ? setPendingDelete : undefined} />
            ))}
          </div>
        )}
      </div>

      {pendingDelete && (
        <Dialog open onOpenChange={(open) => !open && !deleteMutation.isPending && closeDeleteDialog()}>
          <DialogContent role="alertdialog" aria-labelledby="delete-consultation-upload-title">
            <DialogHeader>
              <DialogTitle id="delete-consultation-upload-title">Delete {documentTypeLabel(pendingDelete.documentType)}?</DialogTitle>
              <DialogDescription>
                <strong className="text-foreground">{pendingDelete.originalFileName}</strong> will be removed from this visit and
                from the patient's documents.
              </DialogDescription>
            </DialogHeader>
            {deleteMutation.isError && (
              <p role="alert" className="text-sm text-destructive">
                {deleteMutation.error instanceof Error ? deleteMutation.error.message : 'Failed to delete the document.'}
              </p>
            )}
            <DialogFooter>
              <Button variant="outline" onClick={closeDeleteDialog} disabled={deleteMutation.isPending}>
                Cancel
              </Button>
              <Button
                variant="destructive"
                disabled={deleteMutation.isPending}
                onClick={() =>
                  deleteMutation.mutate(pendingDelete.id, {
                    onSuccess: () => {
                      // The Documents page lists under ['documents'] too.
                      queryClient.invalidateQueries({ queryKey: ['documents'] });
                      toast({ title: `${documentTypeLabel(pendingDelete.documentType)} deleted`, description: pendingDelete.originalFileName, variant: 'success' });
                      closeDeleteDialog();
                    },
                  })
                }
              >
                {deleteMutation.isPending ? 'Deleting…' : 'Delete'}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}
    </div>
  );
}
