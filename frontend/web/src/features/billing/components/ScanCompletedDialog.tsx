import { ScanLine } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';

/**
 * ADR-212: the popup Edit Bill and Cancel show on a bill whose scan the scan room has already
 * completed (ADR-211). The bill records a service already given, so only a Super Admin can
 * change or cancel it. `message` is the server's reason, which names when the scan was done.
 */
export function ScanCompletedDialog({ open, message, onClose }: { open: boolean; message: string | null | undefined; onClose: () => void }) {
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <ScanLine className="h-5 w-5 text-primary" />
            Scan already completed
          </DialogTitle>
          <DialogDescription>{message ?? 'The patient has already completed the scan. Only an Admin or a Super Admin can change this bill now.'}</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button onClick={onClose}>OK</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
