import { Badge } from '@/components/ui/badge';
import { LAB_PAYMENT_LABELS } from '../labPayment';
import type { LabPaymentStatus } from '../types';

/** The order's bill payment, or a dash for an order with no bill (an IPD ward order). */
export function LabPaymentBadge({ status }: { status: LabPaymentStatus | null | undefined }) {
  if (!status) {
    return <span className="text-muted-foreground">—</span>;
  }
  const { label, variant, title } = LAB_PAYMENT_LABELS[status];
  return (
    <Badge variant={variant} title={title} className="whitespace-nowrap">
      {label}
    </Badge>
  );
}
