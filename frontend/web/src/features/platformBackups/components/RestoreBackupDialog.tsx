import { ApiError } from '@hms/shared';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, ArchiveRestore, CheckCircle2, Loader2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { FileChooserButton } from '@/components/ui/file-chooser-button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { formatFileSize } from '@/features/documents/utils/format';
import { platformBackupsApi } from '@/services/apiClient';

interface RestoreBackupDialogProps {
  tenantId: string;
  hospitalCode: string;
  onClose: () => void;
}

/**
 * Platform Admin → Restore (ADR-227): replaces one hospital's data with an uploaded .dump
 * backup. The server restores into a new database and swaps it in only if that worked, keeps
 * the replaced data as a previous copy, then migrates. The hospital code must be typed to
 * confirm, and the dialog can't be closed while the restore runs.
 */
export function RestoreBackupDialog({ tenantId, hospitalCode, onClose }: RestoreBackupDialogProps) {
  const queryClient = useQueryClient();
  const [file, setFile] = useState<File | null>(null);
  const [typedCode, setTypedCode] = useState('');

  const restore = useMutation({
    mutationFn: () => platformBackupsApi.restore(tenantId, file!, typedCode.trim()),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['platform', 'backups'] }),
  });

  const codeMatches = typedCode.trim().toLowerCase() === hospitalCode.toLowerCase();
  const result = restore.data;

  function handleOpenChange(open: boolean) {
    if (!open && !restore.isPending) onClose();
  }

  return (
    <Dialog open onOpenChange={handleOpenChange}>
      <DialogContent aria-labelledby="restore-backup-title" className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle id="restore-backup-title">Restore {hospitalCode} from a backup</DialogTitle>
          <DialogDescription>
            Replaces all of this hospital's data with the backup file. The data it has now is kept as a previous copy, listed on this page, until
            you delete it.
          </DialogDescription>
        </DialogHeader>

        {result ? (
          <div className="flex flex-col gap-3 text-sm">
            <p className="flex items-start gap-2 text-foreground">
              <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-success" />
              <span>
                Restored. {result.hospitalCode} now has the backup's data. The old data is kept as{' '}
                <span className="font-mono font-medium">{result.previousCopyName}</span>.
              </span>
            </p>
            {result.migrationSucceeded ? (
              <p className="text-muted-foreground">Its tables were brought up to this version (Migrate).</p>
            ) : (
              <p role="alert" className="flex items-start gap-2 rounded-md bg-warning/10 px-3 py-2 text-warning-foreground">
                <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warning" />
                <span>
                  The data is restored, but Migrate failed: {result.migrationError} Fix the cause, then use Migrate for this hospital on the
                  dashboard.
                </span>
              </p>
            )}
            <p className="text-muted-foreground">Anyone signed in to {result.hospitalCode} should sign out and sign in again.</p>
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="restore-backup-file">Backup file (.dump)</Label>
              <FileChooserButton
                id="restore-backup-file"
                accept=".dump"
                disabled={restore.isPending}
                onFileSelected={setFile}
                status={file ? `${file.name} (${formatFileSize(file.size)})` : undefined}
              />
            </div>

            <p className="flex items-start gap-2 rounded-md bg-warning/10 px-3 py-2 text-sm text-foreground">
              <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warning" />
              <span>Anyone working in {hospitalCode} right now loses what they haven't saved, and should sign in again afterwards.</span>
            </p>

            <div className="flex flex-col gap-1.5">
              <Label htmlFor="restore-backup-confirm">
                Type <span className="font-mono font-semibold">{hospitalCode}</span> to confirm
              </Label>
              <Input
                id="restore-backup-confirm"
                value={typedCode}
                autoComplete="off"
                disabled={restore.isPending}
                onChange={(event) => setTypedCode(event.target.value)}
              />
            </div>

            {restore.isPending && (
              <p className="flex items-center gap-2 text-sm text-muted-foreground">
                <Loader2 className="size-4 animate-spin" />
                Restoring… keep this page open. It usually takes under a minute.
              </p>
            )}

            {restore.isError && (
              <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
                {restore.error instanceof ApiError ? restore.error.message : 'The restore failed. The hospital\'s data was not changed.'}
              </p>
            )}
          </div>
        )}

        <DialogFooter>
          {result ? (
            <Button type="button" onClick={onClose}>
              Close
            </Button>
          ) : (
            <>
              <Button type="button" variant="outline" disabled={restore.isPending} onClick={onClose}>
                Cancel
              </Button>
              <Button
                type="button"
                variant="destructive"
                className="gap-1.5"
                disabled={!file || !codeMatches || restore.isPending}
                onClick={() => restore.mutate()}
              >
                {restore.isPending ? <Loader2 className="size-4 animate-spin" /> : <ArchiveRestore className="size-4" />}
                Restore
              </Button>
            </>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
