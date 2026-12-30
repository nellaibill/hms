import { ApiError, type PreviousDatabaseCopyResponse } from '@hms/shared';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { History, Loader2, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { formatFileSize } from '@/features/documents/utils/format';
import { platformBackupsApi } from '@/services/apiClient';
import { formatBackupTime } from '../formatBackupTime';

/**
 * The data earlier restores replaced (ADR-227), one database per restore, e.g.
 * "hms_lhs_old_20261209_1530". Kept until a Platform Super Admin deletes it here; one owned by
 * another Postgres user (made by hand as postgres) is listed but can only be deleted in pgAdmin.
 */
export function PreviousCopiesSection() {
  const [pendingDelete, setPendingDelete] = useState<PreviousDatabaseCopyResponse | null>(null);
  const { data, isPending, isError } = useQuery({
    queryKey: ['platform', 'backups', 'previous-copies'],
    queryFn: () => platformBackupsApi.getPreviousCopies(),
  });

  return (
    <section className="flex flex-col gap-3">
      <div className="flex flex-col gap-1">
        <div className="flex items-center gap-2">
          <History className="h-5 w-5 text-primary" />
          <h2 className="text-lg font-semibold tracking-tight">Previous copies</h2>
        </div>
        <p className="text-sm text-muted-foreground">
          The data a restore replaced, kept on the database server until you delete it. Each copy takes as much disk space as the hospital's
          data.
        </p>
      </div>

      {isPending && (
        <div className="flex items-center justify-center gap-2 py-8 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading…
        </div>
      )}

      {!isPending && isError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Failed to load previous copies.
        </p>
      )}

      {!isPending && !isError && data && data.length === 0 && (
        <p className="rounded-lg border border-dashed border-border bg-background px-4 py-6 text-center text-sm text-muted-foreground">
          No previous copies.
        </p>
      )}

      {!isPending && !isError && data && data.length > 0 && (
        <div className="overflow-x-auto rounded-lg border border-border bg-background">
          <table className="w-full text-sm">
            <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
              <tr>
                <th className="px-4 py-2">Hospital</th>
                <th className="px-4 py-2">Copy</th>
                <th className="px-4 py-2">Made</th>
                <th className="px-4 py-2">Size</th>
                <th className="px-4 py-2 text-right">Action</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {data.map((copy) => (
                <tr key={copy.name}>
                  <td className="px-4 py-2.5 font-medium text-foreground">{copy.hospitalCode}</td>
                  <td className="px-4 py-2.5 font-mono text-xs text-muted-foreground">{copy.name}</td>
                  <td className="px-4 py-2.5 text-muted-foreground">{formatBackupTime(copy.copiedAt)}</td>
                  <td className="px-4 py-2.5 text-muted-foreground">{formatFileSize(copy.sizeBytes)}</td>
                  <td className="px-4 py-2.5 text-right">
                    {copy.canDelete ? (
                      <Button type="button" size="sm" variant="outline" className="gap-1.5 text-destructive" onClick={() => setPendingDelete(copy)}>
                        <Trash2 className="h-4 w-4" />
                        Delete
                      </Button>
                    ) : (
                      <span className="text-xs text-muted-foreground">Made by another Postgres user — delete it in pgAdmin</span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {pendingDelete && <DeleteCopyDialog copy={pendingDelete} onClose={() => setPendingDelete(null)} />}
    </section>
  );
}

function DeleteCopyDialog({ copy, onClose }: { copy: PreviousDatabaseCopyResponse; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [typedName, setTypedName] = useState('');
  const remove = useMutation({
    mutationFn: () => platformBackupsApi.deletePreviousCopy(copy.name, typedName.trim()),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['platform', 'backups', 'previous-copies'] });
      onClose();
    },
  });

  return (
    <Dialog open onOpenChange={(open) => !open && !remove.isPending && onClose()}>
      <DialogContent role="alertdialog" aria-labelledby="delete-previous-copy-title">
        <DialogHeader>
          <DialogTitle id="delete-previous-copy-title">Delete this copy for good?</DialogTitle>
          <DialogDescription>
            {copy.hospitalCode}'s data from {formatBackupTime(copy.copiedAt)} ({formatFileSize(copy.sizeBytes)}) is deleted from the database
            server. This can't be undone.
          </DialogDescription>
        </DialogHeader>

        <div className="flex flex-col gap-1.5">
          <Label htmlFor="delete-previous-copy-confirm">
            Type <span className="font-mono font-semibold">{copy.name}</span> to confirm
          </Label>
          <Input
            id="delete-previous-copy-confirm"
            value={typedName}
            autoComplete="off"
            disabled={remove.isPending}
            onChange={(event) => setTypedName(event.target.value)}
          />
        </div>

        {remove.isError && (
          <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
            {remove.error instanceof ApiError ? remove.error.message : 'The copy could not be deleted.'}
          </p>
        )}

        <DialogFooter>
          <Button type="button" variant="outline" disabled={remove.isPending} onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="button"
            variant="destructive"
            className="gap-1.5"
            disabled={typedName.trim() !== copy.name || remove.isPending}
            onClick={() => remove.mutate()}
          >
            {remove.isPending ? <Loader2 className="size-4 animate-spin" /> : <Trash2 className="size-4" />}
            Delete
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
