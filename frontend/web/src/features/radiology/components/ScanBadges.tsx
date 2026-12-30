import type { RadiologyBillingStatus, RadiologyListItem } from '@hms/shared';
import { Badge } from '@/components/ui/badge';

/** The same words the front desk's Billing Status column uses (ADR-181). */
const BILLING_STATUS: Record<RadiologyBillingStatus, { label: string; variant: 'secondary' | 'warning' | 'success' | 'destructive'; title?: string }> = {
  Paid: { label: 'Paid', variant: 'success' },
  NotPaid: { label: 'Not Paid', variant: 'destructive', title: 'Billed, payment not collected yet' },
  OnHold: { label: 'On hold', variant: 'warning', title: 'A discount on this bill is waiting for approval' },
  Cancelled: { label: 'Bill cancelled', variant: 'secondary', title: 'This bill was cancelled' },
};

export function BillingStatusBadge({ status }: { status: RadiologyBillingStatus }) {
  const { label, variant, title } = BILLING_STATUS[status];
  return (
    <Badge variant={variant} title={title}>
      {label}
    </Badge>
  );
}

/** ADR-211: Scan completed once the scan room marked it done (its label printed), Scan pending
 * until then — or a dash for a pending scan whose bill was cancelled, which won't be done. */
export function ScanStatusBadge({ scan }: { scan: Pick<RadiologyListItem, 'scanCompletedAt' | 'billingStatus'> }) {
  if (scan.scanCompletedAt) {
    return <Badge variant="success">Scan completed</Badge>;
  }
  if (scan.billingStatus === 'Cancelled') {
    return <span className="text-muted-foreground">—</span>;
  }
  return (
    <Badge variant="warning" title="Not marked done yet">
      Scan pending
    </Badge>
  );
}
