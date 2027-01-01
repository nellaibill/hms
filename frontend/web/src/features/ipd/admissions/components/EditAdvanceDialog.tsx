import { ApiError, createAdmissionAdvanceSchema, PAYMENT_METHODS, type AdmissionAdvance, type AdmissionAdvanceFormValues } from '@hms/shared';
import { zodResolver } from '@hookform/resolvers/zod';
import { Controller, useForm } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { useToast } from '@/components/ui/toast-context';
import { PAYMENT_METHOD_LABELS } from '@/features/billing/types';
import { useUpdateAdmissionAdvanceMutation } from '../hooks/useAdmissionAdvances';

interface EditAdvanceDialogProps {
  admissionId: string;
  advance: AdmissionAdvance;
  onClose: () => void;
}

/** Corrects a recorded advance (ADR-290). The server decides who may and until when — see
 * AdmissionAdvance.canEdit. */
export function EditAdvanceDialog({ admissionId, advance, onClose }: EditAdvanceDialogProps) {
  const { toast } = useToast();
  const mutation = useUpdateAdmissionAdvanceMutation(admissionId);
  const {
    control,
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<AdmissionAdvanceFormValues>({
    resolver: zodResolver(createAdmissionAdvanceSchema),
    defaultValues: {
      amount: advance.amount,
      method: advance.method,
      referenceNumber: advance.referenceNumber ?? '',
      remarks: advance.remarks ?? '',
    },
  });

  function onSubmit(values: AdmissionAdvanceFormValues) {
    mutation.mutate(
      {
        advanceId: advance.id,
        request: { amount: values.amount, method: values.method, referenceNumber: values.referenceNumber || null, remarks: values.remarks || null },
      },
      {
        onSuccess: () => {
          toast({ title: 'Saved', description: 'The advance has been updated.' });
          onClose();
        },
      },
    );
  }

  return (
    <Dialog open onOpenChange={(open) => !open && !mutation.isPending && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Edit advance</DialogTitle>
          <DialogDescription>
            Recorded on {new Date(advance.createdAt).toLocaleString('en-IN')}. The date stays the same, so the change shows in that day&apos;s
            collections.
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit(onSubmit)} noValidate className="mt-4 flex flex-col gap-4">
          {mutation.error && (
            <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
              {mutation.error instanceof ApiError ? mutation.error.message : 'The advance could not be saved. Try again.'}
            </p>
          )}

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="editAdvanceAmount">Amount</Label>
              <Input id="editAdvanceAmount" type="number" step="0.01" min="0" {...register('amount')} />
              {errors.amount && <p className="text-sm text-destructive">{errors.amount.message}</p>}
            </div>
            <div className="flex flex-col gap-1.5">
              <Label htmlFor="editAdvanceMethod">Method</Label>
              <Controller
                control={control}
                name="method"
                render={({ field }) => (
                  <Select value={field.value} onValueChange={field.onChange}>
                    <SelectTrigger id="editAdvanceMethod">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {PAYMENT_METHODS.map((method) => (
                        <SelectItem key={method} value={method}>
                          {PAYMENT_METHOD_LABELS[method]}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              />
            </div>
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="editAdvanceReference">Reference (optional)</Label>
            <Input id="editAdvanceReference" {...register('referenceNumber')} />
            {errors.referenceNumber && <p className="text-sm text-destructive">{errors.referenceNumber.message}</p>}
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="editAdvanceRemarks">Remarks (optional)</Label>
            <Input id="editAdvanceRemarks" {...register('remarks')} />
            {errors.remarks && <p className="text-sm text-destructive">{errors.remarks.message}</p>}
          </div>

          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={mutation.isPending}>
              Cancel
            </Button>
            <Button type="submit" disabled={mutation.isPending}>
              {mutation.isPending ? 'Saving…' : 'Save'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
