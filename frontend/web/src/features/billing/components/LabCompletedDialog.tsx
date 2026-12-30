import { FlaskConical } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';

/**
 * ADR-250: the popup Edit Bill and Cancel show a receptionist on a bill whose lab tests the lab
 * has already completed (results saved). Only an Admin or a Super Admin can change or cancel it
 * now. `message` is the server's reason, which names when the tests were completed. The same
 * popup as a completed scan (ScanCompletedDialog, ADR-212), worded for the lab.
 */
export function LabCompletedDialog({ open, message, onClose }: { open: boolean; message: string | null | undefined; onClose: () => void }) {
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <FlaskConical className="h-5 w-5 text-primary" />
            Lab tests already completed
          </DialogTitle>
          <DialogDescription>{message ?? 'The lab has already completed the lab tests on this bill. Only an Admin or a Super Admin can change this bill now.'}</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button onClick={onClose}>OK</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
