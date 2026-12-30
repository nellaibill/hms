import { FileText, PackageSearch } from 'lucide-react';
import { Link, useLocation } from 'react-router-dom';
import { ConsultantName } from '@/components/ConsultantName';
import { PatientNameLink } from '@/components/PatientNameLink';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import type { LabBackLink } from '../labBackLink';
import { LAB_RESULT_ENTRY_ONLY, hasResults, isLabResultItem } from '../resultEntryMode';
import type { LabOrder } from '../types';
import { LabPaymentBadge } from './LabPaymentBadge';
import { LabStatusBadge } from './LabStatusBadge';

/** Result-entry-only flow (ADR-207): how many of the order's lab tests have results. */
function EnteredBadge({ order }: { order: LabOrder }) {
  const labItems = order.items.filter(isLabResultItem);
  const entered = labItems.filter(hasResults).length;
  return (
    <Badge variant={entered === labItems.length && entered > 0 ? 'success' : 'secondary'}>
      {entered} of {labItems.length} entered
    </Badge>
  );
}

/** The doctor the tests were billed under; "+1" when the order's tests name more than one. */
function OrderConsultant({ order }: { order: LabOrder }) {
  const ids = [...new Set(order.items.map((item) => item.consultantId).filter((id): id is string => Boolean(id)))];
  if (ids.length === 0) {
    return <span className="text-muted-foreground">—</span>;
  }
  return (
    <span>
      <ConsultantName consultantId={ids[0]} />
      {ids.length > 1 && <span className="ml-1 text-xs text-muted-foreground">+{ids.length - 1}</span>}
    </span>
  );
}

interface LabWorklistTableProps {
  orders: LabOrder[];
  /** The order page's Back button label, e.g. "Back to Laboratory Workflow": it returns to this
   * page, with its filters. */
  backLabel: string;
}

/**
 * One row per LabOrderResponse (ADR-219): the order's working button first (Result Entry, or
 * View in the full workflow), then the order, patient, consultant, tests, bill payment and
 * progress, and View Details, which opens the order's Overview with its bill. Age/gender are
 * left out: LabOrderResponse only snapshots PatientName/PatientUhid.
 */
export function LabWorklistTable({ orders, backLabel }: LabWorklistTableProps) {
  const location = useLocation();
  const backState: LabBackLink = { backTo: location.pathname + location.search, backLabel };
  return (
    <div className="overflow-x-auto rounded-lg border border-border">
      <table className="w-full text-sm">
        <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
          <tr>
            <th className="px-4 py-2.5">{LAB_RESULT_ENTRY_ONLY ? 'Result Entry' : 'Open'}</th>
            <th className="px-4 py-2.5">Lab No.</th>
            <th className="px-4 py-2.5">Patient</th>
            <th className="px-4 py-2.5">Consultant</th>
            <th className="px-4 py-2.5">Tests</th>
            <th className="px-4 py-2.5">Source</th>
            {!LAB_RESULT_ENTRY_ONLY && <th className="px-4 py-2.5">Priority</th>}
            <th className="px-4 py-2.5">Payment</th>
            <th className="px-4 py-2.5">{LAB_RESULT_ENTRY_ONLY ? 'Results' : 'Status'}</th>
            <th className="px-4 py-2.5">Created</th>
            <th className="px-4 py-2.5 text-right">Details</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-border">
          {orders.map((order) => {
            const orderLink = { to: `/diagnostics/lab/orders/${order.id}`, state: backState };
            const detailsLink = { to: `/diagnostics/lab/orders/${order.id}?tab=overview`, state: backState };
            const labTests = order.items.filter(isLabResultItem).length;
            const hasPackage = order.items.some((item) => item.packageId);
            return (
              <tr key={order.id} className="hover:bg-muted/30">
                <td className="whitespace-nowrap px-4 py-3">
                  <Button asChild size="sm" variant={LAB_RESULT_ENTRY_ONLY ? 'default' : 'outline'}>
                    <Link {...orderLink}>{LAB_RESULT_ENTRY_ONLY ? 'Result Entry' : 'View'}</Link>
                  </Button>
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  <Link {...orderLink} className="font-mono text-xs font-medium text-foreground hover:text-primary hover:underline">
                    {order.labOrderNumber}
                  </Link>
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  <PatientNameLink patientId={order.patientId}>{order.patientName}</PatientNameLink>
                  <div className="font-mono text-xs text-muted-foreground">{order.patientUhid}</div>
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  <OrderConsultant order={order} />
                </td>
                <td className="whitespace-nowrap px-4 py-3 text-muted-foreground">
                  <span className="inline-flex items-center gap-1.5">
                    {labTests} test{labTests === 1 ? '' : 's'}
                    {hasPackage && (
                      <span title="Includes a package">
                        <PackageSearch className="h-3.5 w-3.5" />
                      </span>
                    )}
                  </span>
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  {order.source ? (
                    <Badge variant="outline" className="text-[10px]">
                      {order.source}
                    </Badge>
                  ) : (
                    <span className="text-muted-foreground">—</span>
                  )}
                </td>
                {!LAB_RESULT_ENTRY_ONLY && (
                  <td className="whitespace-nowrap px-4 py-3">
                    <Badge variant={order.priority === 'Stat' ? 'destructive' : order.priority === 'Urgent' ? 'warning' : 'secondary'}>
                      {order.priority}
                    </Badge>
                  </td>
                )}
                <td className="whitespace-nowrap px-4 py-3">
                  <LabPaymentBadge status={order.paymentStatus} />
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  {LAB_RESULT_ENTRY_ONLY ? <EnteredBadge order={order} /> : <LabStatusBadge status={order.overallStatus} />}
                </td>
                <td className="whitespace-nowrap px-4 py-3 font-mono text-xs text-muted-foreground">
                  {new Date(order.createdAt).toLocaleString('en-IN')}
                </td>
                <td className="px-4 py-3">
                  <div className="flex justify-end">
                    <Button asChild variant="outline" size="sm" className="gap-1.5">
                      <Link {...detailsLink}>
                        <FileText className="h-3.5 w-3.5" />
                        View Details
                      </Link>
                    </Button>
                  </div>
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
