import type { OpdConsultationStatus, OpdPatientListItem } from '@hms/shared';
import { ArrowDown, ArrowUp, Eye, Loader2, LogOut, Stethoscope } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { LoadingOverlay } from '@/components/LoadingOverlay';
import { Pagination } from '@/components/Pagination';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { Card, CardContent } from '@/components/ui/card';
import { useAuth } from '@/features/auth/AuthContext';
import { appointmentSortParam, toggleAppointmentSort, type AppointmentSortOrder } from '../appointmentSort';
import { billingEntryPathForConsult, invoicePathForConsult } from '../consultBillingLinks';
import { consultationTypeLabel } from '../consultationTypeLabel';
import { useCancelConsultationMutation } from '../hooks/useCancelConsultationMutation';
import { useStartConsultationMutation } from '../hooks/useStartConsultationMutation';
import { useOpdPatientListQuery } from '../hooks/useOpdPatientListQuery';
import { useVisitPaymentStatusesQuery } from '../hooks/useVisitPaymentStatusesQuery';
import { OpdBillingRequiredDialog, type OpdBlockedPaymentStatus } from './OpdBillingRequiredDialog';
import { OpdListHeading } from './OpdListHeading';
import { OpdPaymentStatusBadge } from './OpdPaymentStatusBadge';
import { OpdStatusBadge } from './OpdStatusBadge';
import { OpdTokenBadge } from './OpdTokenBadge';
import { toRangeEnd, toRangeStart, type OpdFilterValues } from '../types';
import { PatientNameLink } from '@/components/PatientNameLink';

// A consultation still Waiting or already CheckedIn hasn't started yet — "Consult" starts it.
const CONSULTABLE_STATUSES: OpdConsultationStatus[] = ['Waiting', 'CheckedIn'];

// InConsultation/Completed rows have a real OpdConsultationNote — "View" opens that same
// clinical form (read-only once Completed, per OpdConsultationForm's own fieldset) so a
// consultation can be reopened to check, edit (while still InConsultation), print, or
// download it. Cancelled/NoShow rows never got that far, so they still go to the patient's
// registration/demographics page instead — there's no clinical note to show for those.
const CONSULTATION_VIEWABLE_STATUSES: OpdConsultationStatus[] = ['InConsultation', 'Completed'];

// An AutoCompleted row (nightly day close, ADR-110) has a note only if the doctor had started
// one — that draft can still be finished. One closed from Waiting/CheckedIn was never seen.
function hasConsultationNote(row: OpdPatientListItem): boolean {
  return CONSULTATION_VIEWABLE_STATUSES.includes(row.status) || (row.status === 'AutoCompleted' && row.autoCompletedFrom === 'InConsultation');
}

function wasNeverSeen(row: OpdPatientListItem): boolean {
  return row.status === 'AutoCompleted' && row.autoCompletedFrom !== 'InConsultation';
}

const CONSULT_NOT_ALLOWED = 'Only a doctor can start a consultation.';

const PAGE_SIZE = 10;

// Includes the date, not just the time — the From/To filter above can span more than one day,
// so time alone can't tell two rows on different days apart.
/** ADR-184: the line's consultation type by its kind; Priority stands out in red, the rest are plain. */
function ConsultationTypeCell({ name }: { name?: string | null }) {
  const type = consultationTypeLabel(name);
  if (!type) return <span className="text-muted-foreground">—</span>;
  if (type.priority) {
    return (
      <Badge variant="destructive" title={name ?? undefined}>
        {type.label}
      </Badge>
    );
  }
  return (
    <span className="text-foreground" title={name ?? undefined}>
      {type.label}
    </span>
  );
}

function formatAppointmentDateTime(iso: string): string {
  return new Date(iso).toLocaleString('en-GB', {
    day: '2-digit',
    month: 'short',
    hour: 'numeric',
    minute: '2-digit',
    hour12: true,
  });
}

interface OpdPatientListTableProps {
  filters: OpdFilterValues;
  page: number;
  onPageChange: (page: number) => void;
  /** Appointment Date & Time order — its column heading switches it. */
  sort: AppointmentSortOrder;
  onSortChange: (sort: AppointmentSortOrder) => void;
}

/** OPD Patient List tab — the module's primary view: every OPD consultation queued for the
 * selected date range, with a "Consult"/"View" action per row depending on where the
 * consultation is in its Waiting -> CheckedIn -> InConsultation -> Completed lifecycle. */
export function OpdPatientListTable({ filters, page, onPageChange, sort, onSortChange }: OpdPatientListTableProps) {
  const navigate = useNavigate();
  const startConsultation = useStartConsultationMutation();
  const cancelConsultation = useCancelConsultationMutation();

  const { data, isPending, isPlaceholderData, isError, error } = useOpdPatientListQuery({
    page,
    pageSize: PAGE_SIZE,
    sort: appointmentSortParam(sort),
    from: toRangeStart(filters.from),
    to: toRangeEnd(filters.to),
    departmentId: filters.departmentId,
    consultantId: filters.consultantId,
    status: filters.status as OpdConsultationStatus | undefined,
    search: filters.search || undefined,
  });

  const { hasPermission } = useAuth();
  // ADR-235: bill lookups need finance-billing.view, so a viewer without it asks for none.
  const { getStatus: getPaymentStatus, getUnpaidInvoiceIds } = useVisitPaymentStatusesQuery(
    (data?.items ?? []).map((row) => row.patientId),
    hasPermission('finance-billing.view'),
  );
  // Only a doctor starts a consultation — the same clinical-care.edit the start-consultation
  // endpoint requires. Anyone else (e.g. the front desk) sees Consult disabled.
  const canConsult = hasPermission('clinical-care.edit');
  const [billingRequired, setBillingRequired] = useState<{ row: OpdPatientListItem; status: OpdBlockedPaymentStatus } | null>(null);

  // Only a visit whose Payment Status is Paid can be consulted — anything else gets the
  // "Payment required" popup, whose OK goes to billing for that visit.
  function handleConsult(row: OpdPatientListItem) {
    const paymentStatus = getPaymentStatus(row.patientId, row.visitId);
    if (paymentStatus === 'Loading') return;
    if (paymentStatus !== 'Paid') {
      setBillingRequired({ row, status: paymentStatus });
      return;
    }
    startConsultation.mutate(row.consultationId, {
      onSuccess: () => navigate(`/clinical/opd/consultations/${row.consultationId}`),
    });
  }

  // A visit with an unpaid invoice is paid on that invoice; one with none (or whose billing
  // couldn't be loaded) goes to OPD Billing Entry, which still flags anything already billed.
  function handleGoToBilling() {
    if (!billingRequired) return;
    const { row, status } = billingRequired;
    const unpaidInvoiceId = status === 'Pending' || status === 'OnHold' ? getUnpaidInvoiceIds(row.patientId, row.visitId)[0] : undefined;
    navigate(unpaidInvoiceId ? invoicePathForConsult(unpaidInvoiceId, row.consultationId) : billingEntryPathForConsult(row));
  }

  return (
    <div className="flex flex-col gap-3">
      <OpdListHeading title="OPD Patients" from={filters.from} to={filters.to}>
        {data &&
          (isPlaceholderData ? (
            <Badge variant="secondary" className="gap-1.5">
              <Loader2 className="h-3 w-3 animate-spin" />
              Updating…
            </Badge>
          ) : (
            <Badge variant="secondary">Total: {data.meta.totalCount} Patients</Badge>
          ))}
      </OpdListHeading>

      {isPending && (
        <div className="flex items-center justify-center gap-2 py-16 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading OPD patients…
        </div>
      )}

      {isError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {error instanceof Error ? error.message : 'Failed to load OPD patients.'}
        </p>
      )}

      {cancelConsultation.isError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {cancelConsultation.error instanceof Error ? cancelConsultation.error.message : 'Could not take the patient off the list.'}
        </p>
      )}

      {startConsultation.isError && (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          {startConsultation.error instanceof Error ? startConsultation.error.message : 'Could not start the consultation.'}
        </p>
      )}

      <LoadingOverlay active={isPlaceholderData} label="Loading OPD patients…" className="flex flex-col gap-3">
        {!isPending && !isError && data && data.items.length === 0 && (
          <Card className="border-dashed">
            <CardContent className="flex flex-col items-center gap-2 py-16 text-center">
              <p className="text-sm font-medium text-foreground">No OPD patients found</p>
              <p className="text-sm text-muted-foreground">Try a different date range or filter.</p>
            </CardContent>
          </Card>
        )}

        {!isPending && !isError && data && data.items.length > 0 && (
          <>
            <div className="overflow-x-auto rounded-lg border border-border">
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
                    <tr>
                      <th className="px-4 py-2.5">#</th>
                      <th className="px-4 py-2.5" aria-sort={sort === 'token' ? 'ascending' : undefined}>
                        {/* ADR-199: Priority tokens first, then Regular, each in number order. */}
                        <button
                          type="button"
                          className="inline-flex items-center gap-1 whitespace-nowrap rounded-sm uppercase tracking-wide hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                          title={sort === 'token' ? 'In token order: Priority first, then Regular.' : 'Click to list in token order: Priority first, then Regular.'}
                          onClick={() => onSortChange('token')}
                        >
                          Token
                          {sort === 'token' && <ArrowUp className="h-3.5 w-3.5" aria-hidden />}
                          {sort === 'token' && <span className="sr-only">(in token order)</span>}
                        </button>
                      </th>
                      <th className="px-4 py-2.5">Patient Name</th>
                      <th className="px-4 py-2.5">Age/Gender</th>
                      <th className="px-4 py-2.5">UHID</th>
                      <th className="px-4 py-2.5">Phone Number</th>
                      <th className="px-4 py-2.5">Consultant</th>
                      <th className="px-4 py-2.5">Consultation Type</th>
                      <th className="px-4 py-2.5">Department</th>
                      <th className="px-4 py-2.5" aria-sort={sort === 'token' ? undefined : sort === 'oldest' ? 'ascending' : 'descending'}>
                        <button
                          type="button"
                          className="inline-flex items-center gap-1 whitespace-nowrap rounded-sm uppercase tracking-wide hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                          title={sort === 'oldest' ? 'Oldest first. Click for newest first.' : sort === 'newest' ? 'Newest first. Click for oldest first.' : 'Click to list oldest first.'}
                          onClick={() => onSortChange(toggleAppointmentSort(sort))}
                        >
                          Appointment Date &amp; Time
                          {sort === 'oldest' && <ArrowUp className="h-3.5 w-3.5" aria-hidden />}
                          {sort === 'newest' && <ArrowDown className="h-3.5 w-3.5" aria-hidden />}
                          {sort !== 'token' && <span className="sr-only">{sort === 'oldest' ? '(oldest first)' : '(newest first)'}</span>}
                        </button>
                      </th>
                      <th className="px-4 py-2.5">Status</th>
                      <th className="px-4 py-2.5">Payment Status</th>
                      <th className="px-4 py-2.5">Action</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {data.items.map((row, index) => (
                      <tr key={row.consultationId} className="hover:bg-muted/30">
                        <td className="px-4 py-3 text-muted-foreground">{(page - 1) * PAGE_SIZE + index + 1}</td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <OpdTokenBadge label={row.tokenLabel} queue={row.tokenQueue} />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <PatientNameLink patientId={row.patientId}>{row.patientName}</PatientNameLink>
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-foreground">
                          {row.age} Years / {row.gender[0]}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 font-mono text-xs text-muted-foreground">{row.uhid}</td>
                        <td className="whitespace-nowrap px-4 py-3 text-foreground">{row.phoneNumber}</td>
                        <td className="whitespace-nowrap px-4 py-3 text-foreground">{row.consultantName}</td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <ConsultationTypeCell name={row.consultationTypeName} />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-foreground">{row.departmentName}</td>
                        <td className="whitespace-nowrap px-4 py-3 text-foreground">{formatAppointmentDateTime(row.appointmentTime)}</td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <OpdStatusBadge status={row.status} />
                          {wasNeverSeen(row) && <p className="mt-1 text-xs text-muted-foreground">Not seen</p>}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <OpdPaymentStatusBadge status={getPaymentStatus(row.patientId, row.visitId)} />
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          {CONSULTABLE_STATUSES.includes(row.status) ? (
                            // A disabled Button has pointer-events-none, so the hover note sits on this wrapper.
                            <span className="inline-block" title={canConsult ? undefined : CONSULT_NOT_ALLOWED}>
                              <Button
                                size="sm"
                                className="gap-1.5"
                                disabled={!canConsult || startConsultation.isPending || getPaymentStatus(row.patientId, row.visitId) === 'Loading'}
                                onClick={() => handleConsult(row)}
                              >
                                <Stethoscope className="h-3.5 w-3.5" />
                                Consult
                              </Button>
                              {/* A visit whose bill was cancelled stays Waiting until someone says the
                                  patient has gone: this takes them off the doctor's queue (ADR-148). */}
                              {canConsult && getPaymentStatus(row.patientId, row.visitId) === 'Cancelled' && (
                                <Button
                                  size="sm"
                                  variant="outline"
                                  className="ml-2 gap-1.5"
                                  disabled={cancelConsultation.isPending}
                                  onClick={() => cancelConsultation.mutate(row.consultationId)}
                                >
                                  <LogOut className="h-3.5 w-3.5" />
                                  Patient left
                                </Button>
                              )}
                            </span>
                          ) : hasConsultationNote(row) ? (
                            <Button
                              size="sm"
                              variant="outline"
                              className="gap-1.5"
                              onClick={() => navigate(`/clinical/opd/consultations/${row.consultationId}`)}
                            >
                              <Eye className="h-3.5 w-3.5" />
                              View
                            </Button>
                          ) : (
                            <Button size="sm" variant="outline" className="gap-1.5" onClick={() => navigate(`/patients/registration/${row.patientId}`)}>
                              <Eye className="h-3.5 w-3.5" />
                              View
                            </Button>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
            <Pagination meta={data.meta} onPageChange={onPageChange} />
          </>
        )}
      </LoadingOverlay>

      {billingRequired && (
        <OpdBillingRequiredDialog
          patientName={billingRequired.row.patientName}
          status={billingRequired.status}
          canBill={hasPermission('finance-billing.view')}
          onGoToBilling={handleGoToBilling}
          onCancel={() => setBillingRequired(null)}
        />
      )}
    </div>
  );
}
