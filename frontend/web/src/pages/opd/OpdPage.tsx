import type { AdmissionStatus, InvoicePaymentStatus, LabOrderItemStatus, OpdConsultationStatus } from '@hms/shared';
import { useIsFetching, useQuery, useQueryClient } from '@tanstack/react-query';
import { Activity, BadgePercent, BedDouble, CalendarClock, Flag, FlaskConical, Stethoscope, Users } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { useAuth } from '@/features/auth/AuthContext';
import { MyDiscountApprovals, useMyPendingDiscountApprovalCountQuery } from '@/features/billing';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { exportReportToCsv, exportReportToExcel, exportReportToPdf, type ExportFormatOption, type ReportSection } from '@/features/reports';
import {
  OpdAdmissionsListTable,
  OpdConsultationListTable,
  OpdFilterBar,
  OpdInvestigationsListTable,
  OpdMarkedPatientsTable,
  OpdPatientListTable,
  OpdProceduresListTable,
  OpdScheduledVisitsTable,
  DEFAULT_APPOINTMENT_SORT,
  appointmentSortParam,
  consultationTypeLabel,
  defaultScheduledVisitsRange,
  effectiveScheduledRange,
  emptyOpdFilters,
  formatMarkedAt,
  formatScheduledDate,
  scheduledVisitsInRange,
  toRangeEnd,
  toRangeStart,
  todayIsoDate,
  type AppointmentSortOrder,
  type OpdFilterValues,
  type OpdTab,
} from '@/features/opd';
import type { Role } from '@/features/auth/types';
import { admissionsApi, billingApi, consultantsApi, laboratoryApi, opdApi, opdConsultationApi } from '@/services/apiClient';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';

const EXPORT_PAGE_SIZE = 1000;

/** Who gets the Scheduled Visits and Marked Patients tabs — the front desk and administrators
 * (every consultant's) and Consultants (only their own, which the backend forces). Mirrors the
 * backend's own list on OpdConsultationsController (OpdListLoginTypes). ADR-235: 'staff' is the
 * Admin role's sign-in since ADR-213 (and OP Staff's). */
const OPD_LIST_ROLES: Role[] = ['superAdmin', 'admin', 'staff', 'receptionist', 'doctor'];

export default function OpdPage() {
  const queryClient = useQueryClient();
  const { user, scopedConsultantId, hasFeature } = useAuth();
  const canSeeOpdLists = Boolean(user && OPD_LIST_ROLES.includes(user.role));
  // Investigations List reads Laboratory's orders and Admissions List reads IPD's admissions, so
  // each shows only where the hospital has that module — otherwise the tab only said 403 (ADR-146).
  const showInvestigations = hasFeature('laboratory');
  const showAdmissions = hasFeature('ipd');
  const [tab, setTab] = useState<OpdTab>('patients');
  const [filters, setFilters] = useState<OpdFilterValues>(emptyOpdFilters);
  // Scheduled Visits' own From/To (today on, no end by default) — it looks ahead, unlike the
  // yesterday–today range every other tab shares through `filters`.
  const [scheduledRange, setScheduledRange] = useState(defaultScheduledVisitsRange);
  const [page, setPage] = useState(1);
  // Patient List's Appointment Date & Time order; kept here so it outlasts a tab switch and the
  // export follows it.
  const [patientSort, setPatientSort] = useState<AppointmentSortOrder>(DEFAULT_APPOINTMENT_SORT);
  // A consultant's own Discount Approvals tab (ADR-111) — its badge counts the ones waiting.
  const { data: pendingDiscountCount = 0 } = useMyPendingDiscountApprovalCountQuery(Boolean(scopedConsultantId));
  // The header's Tasks menu links a consultant here with ?tab=discounts. The parameter is dropped
  // once applied, so the next link from the menu switches the tab again.
  const [searchParams, setSearchParams] = useSearchParams();
  const openDiscounts = searchParams.get('tab') === 'discounts';
  useEffect(() => {
    if (!openDiscounts) return;
    if (scopedConsultantId) {
      setTab('discounts');
      setPage(1);
    }
    setSearchParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        next.delete('tab');
        return next;
      },
      { replace: true },
    );
  }, [openDiscounts, scopedConsultantId, setSearchParams]);
  // Same key prefixes handleRefresh invalidates — drives the Refresh button's spinner.
  const isRefreshing = useIsFetching({ queryKey: tab === 'admissions' ? ['ipd', 'admissions'] : ['opd'] }) > 0;

  // A Consultant/Doctor user only ever sees their own queue here — the backend forces this
  // regardless (see OpdController.GetPatientList's own comment), this just locks the
  // Department/Consultant filters to match so the UI isn't misleadingly showing pickers that
  // can't actually change what comes back. Needs one lookup to learn their own department,
  // since ConsultantSelect (like the rest of the app) requires a department to show consultant
  // options against.
  // A login linked to a consultant record but not held to it — a Super Admin who is also one of
  // the hospital's doctors, typically its owner (ADR-152). Their queue opens on their own
  // patients, like a doctor's, but nothing is locked: "All doctors" shows everyone.
  const ownerConsultantId = !scopedConsultantId && user?.consultantId ? user.consultantId : null;
  const ownConsultantId = scopedConsultantId ?? ownerConsultantId;
  const { data: ownConsultant } = useQuery({
    queryKey: ['consultants', ownConsultantId],
    queryFn: () => consultantsApi.getConsultantById(ownConsultantId as string),
    enabled: Boolean(ownConsultantId),
  });

  useEffect(() => {
    if (!scopedConsultantId || !ownConsultant) {
      return;
    }

    setFilters((prev) =>
      prev.departmentId === ownConsultant.departmentId && prev.consultantId === scopedConsultantId
        ? prev
        : { ...prev, departmentId: ownConsultant.departmentId ?? undefined, consultantId: scopedConsultantId },
    );
  }, [scopedConsultantId, ownConsultant]);

  // The owner-doctor's queue opens on their own patients once, when their consultant record
  // arrives; after that the filters are theirs to change.
  const ownerDefaultApplied = useRef(false);
  useEffect(() => {
    if (!ownerConsultantId || !ownConsultant || ownerDefaultApplied.current) return;
    ownerDefaultApplied.current = true;
    setFilters((prev) => ({ ...prev, departmentId: ownConsultant.departmentId ?? undefined, consultantId: ownerConsultantId }));
  }, [ownerConsultantId, ownConsultant]);
  const showingOwnPatients = Boolean(ownerConsultantId) && filters.consultantId === ownerConsultantId;

  function showOwnPatients(own: boolean) {
    setFilters((prev) =>
      own && ownConsultant
        ? { ...prev, departmentId: ownConsultant.departmentId ?? undefined, consultantId: ownerConsultantId ?? undefined }
        : { ...prev, departmentId: undefined, consultantId: undefined },
    );
    setPage(1);
  }

  // The filter bar's Search field updates `filters.search` immediately (so the input feels
  // responsive), but every tab's query below reads the debounced value instead — otherwise
  // each keystroke would refire that tab's request, exactly the concern useDebouncedValue
  // already solves for the other list pages (see AdmissionsListPage/LabWorklistPage).
  const debouncedSearch = useDebouncedValue(filters.search);
  const queryFilters: OpdFilterValues = { ...filters, search: debouncedSearch };
  // What the filter bar shows — on Scheduled Visits, its own dates in place of the shared ones.
  const barFilters: OpdFilterValues = tab === 'scheduled' ? { ...filters, ...scheduledRange } : filters;

  function handleTabChange(value: string) {
    setTab(value as OpdTab);
    setPage(1);
  }

  function handleFiltersChange(next: OpdFilterValues) {
    if (tab === 'scheduled') {
      // Dates edited here belong to Scheduled Visits alone; everything else stays shared.
      setScheduledRange({ from: next.from, to: next.to });
      setFilters({ ...next, from: filters.from, to: filters.to });
    } else {
      setFilters(next);
    }
    setPage(1);
  }

  function handlePatientSortChange(next: AppointmentSortOrder) {
    setPatientSort(next);
    setPage(1);
  }

  function handleRefresh() {
    // The Admissions tab reuses IPD's own admissions query (key prefix ['ipd', 'admissions']),
    // shared with the IPD module's own Admissions List page — every other tab's query key is
    // prefixed ['opd', ...].
    queryClient.invalidateQueries({ queryKey: tab === 'admissions' ? ['ipd', 'admissions'] : ['opd'] });
  }

  /** Re-fetches up to EXPORT_PAGE_SIZE rows matching the active tab's current filters
   * (independent of on-screen pagination — an export should cover the whole filtered set,
   * not just the visible page) and downloads them as CSV. Each tab's table component owns its
   * own on-screen query; this is a separate, one-off fetch rather than lifting that state up
   * to the page just for this. */
  async function handleExport(format: ExportFormatOption) {
    const commonFrom = toRangeStart(filters.from);
    const commonTo = toRangeEnd(filters.to);
    let section: ReportSection;

    switch (tab) {
      // Nothing to export — the Discount Approvals tab has no filter bar.
      case 'discounts':
        return;
      case 'patients': {
        const result = await opdApi.getPatientList({
          page: 1,
          pageSize: EXPORT_PAGE_SIZE,
          sort: appointmentSortParam(patientSort),
          from: commonFrom,
          to: commonTo,
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
          status: filters.status as OpdConsultationStatus | undefined,
          search: filters.search || undefined,
        });
        section = {
          heading: 'OPD Patients',
          headers: ['Token', 'Patient Name', 'UHID', 'Age/Gender', 'Appointment Time', 'Appointment Type', 'Consultant', 'Consultation Type', 'Department', 'Status'],
          rows: result.items.map((row) => [
            row.tokenLabel ?? '',
            row.patientName,
            row.uhid,
            `${row.age} Years / ${row.gender[0]}`,
            new Date(row.appointmentTime).toLocaleString('en-IN'),
            row.appointmentTypeName ?? '',
            row.consultantName,
            consultationTypeLabel(row.consultationTypeName)?.label ?? '',
            row.departmentName,
            row.status,
          ]),
        };
        break;
      }
      case 'consultations': {
        const result = await opdApi.getConsultationSummary({
          from: commonFrom,
          to: commonTo,
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
        });
        section = {
          heading: 'OPD Consultations',
          headers: ['Consultant', 'Department', 'Total Patients', 'Waiting', 'In Consultation', 'Completed'],
          rows: result.map((row) => [row.consultantName, row.departmentName, row.totalPatients, row.waiting, row.inConsultation, row.completed]),
        };
        break;
      }
      case 'investigations': {
        const result = await laboratoryApi.getOrders({
          page: 1,
          pageSize: EXPORT_PAGE_SIZE,
          source: 'OP',
          dateFrom: commonFrom,
          dateTo: commonTo,
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
          status: filters.status as LabOrderItemStatus | undefined,
          search: filters.search || undefined,
        });
        const rows = result.items.flatMap((order) => order.items.map((item) => ({ order, item })));
        section = {
          heading: 'OPD Investigations',
          headers: ['Patient', 'UHID', 'Investigation', 'Type', 'Date/Time', 'Status'],
          rows: rows.map(({ order, item }) => [
            order.patientName,
            order.patientUhid,
            item.testName,
            item.serviceType ?? '',
            new Date(order.createdAt).toLocaleString('en-IN'),
            item.status,
          ]),
        };
        break;
      }
      case 'procedures': {
        const result = await billingApi.getProcedureLineItems({
          page: 1,
          pageSize: EXPORT_PAGE_SIZE,
          from: commonFrom,
          to: commonTo,
          paymentStatus: filters.status as InvoicePaymentStatus | undefined,
          search: filters.search || undefined,
        });
        section = {
          heading: 'OPD Procedures',
          headers: ['Patient', 'UHID', 'Procedure', 'Consultant', 'Department', 'Date/Time', 'Status', 'Charges'],
          rows: result.items.map((item) => [
            item.patientName,
            item.patientUhid,
            item.serviceId ?? '',
            item.consultantId ?? '',
            item.departmentId ?? '',
            new Date(item.createdAt).toLocaleString('en-IN'),
            item.paymentStatus,
            item.total,
          ]),
        };
        break;
      }
      case 'admissions': {
        const result = await admissionsApi.getAdmissions({
          page: 1,
          pageSize: EXPORT_PAGE_SIZE,
          status: (filters.status as AdmissionStatus | undefined) ?? 'Requested',
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
          search: filters.search || undefined,
        });
        section = {
          heading: 'OPD Admission Requests',
          headers: ['Patient', 'UHID', 'Age/Gender', 'Consultant', 'Admission Type', 'Requested Date/Time', 'Status'],
          rows: result.items.map((admission) => [
            admission.patientName,
            admission.uhid,
            `${admission.age} / ${admission.gender}`,
            admission.consultantName,
            admission.admissionType,
            new Date(admission.admissionDateTime).toLocaleString('en-IN'),
            admission.status,
          ]),
        };
        break;
      }
      case 'marked': {
        const result = await opdConsultationApi.listMarkedPatients({
          from: filters.from || undefined,
          to: filters.to || undefined,
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
          search: filters.search || undefined,
        });
        section = {
          heading: 'OPD Marked Patients',
          headers: ['Marked On', 'Patient Name', 'Age', 'Gender', 'UHID', 'Department', 'Marked By', 'Reason'],
          rows: result.map((row) => [
            formatMarkedAt(row.markedAt),
            row.patientName,
            row.age,
            row.gender,
            row.uhid,
            row.departmentName,
            row.consultantName,
            row.reason ?? '',
          ]),
        };
        break;
      }
      case 'scheduled': {
        const range = effectiveScheduledRange(scheduledRange.from, scheduledRange.to, todayIsoDate());
        const result = await opdConsultationApi.listScheduledVisits({
          from: range.from,
          to: range.to,
          departmentId: filters.departmentId,
          consultantId: filters.consultantId,
          search: filters.search || undefined,
        });
        section = {
          heading: 'OPD Scheduled Visits',
          headers: ['Date', 'Patient Name', 'Age', 'Gender', 'UHID', 'Department', 'Consultant', 'Notes'],
          rows: scheduledVisitsInRange(result, range.from, range.to).map((row) => [
            formatScheduledDate(row.scheduledDate),
            row.patientName,
            row.age,
            row.gender,
            row.uhid,
            row.departmentName,
            row.consultantName,
            row.notes ?? '',
          ]),
        };
        break;
      }
    }

    // Scheduled Visits has its own range, never before today, and may have no end.
    const scheduled = effectiveScheduledRange(scheduledRange.from, scheduledRange.to, todayIsoDate());
    const rangeLabel =
      tab === 'scheduled'
        ? scheduled.to
          ? `${scheduled.from} to ${scheduled.to}`
          : `from ${scheduled.from}`
        : `${filters.from} to ${filters.to}`;
    const filenameBase = `opd-${tab}_${rangeLabel.replace(/ /g, '_')}`;
    if (format === 'csv') exportReportToCsv(`${filenameBase}.csv`, [section]);
    else if (format === 'excel') await exportReportToExcel(`${filenameBase}.xlsx`, [section]);
    else exportReportToPdf(`${filenameBase}.pdf`, `${section.heading} (${rangeLabel})`, [section]);
  }

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={Stethoscope}
        title="Out Patient Department (OPD)"
        subtitle="Outpatient consultant queues, consultations, prescriptions, and investigation orders."
      />

      <div className="flex flex-1 flex-col gap-4 p-6 lg:p-8">
        {ownerConsultantId && ownConsultant && tab !== 'discounts' && (
          <div className="flex flex-wrap items-center gap-2 text-sm">
            <span className="text-muted-foreground">Show:</span>
            <Button size="sm" variant={showingOwnPatients ? 'default' : 'outline'} onClick={() => showOwnPatients(true)}>
              My patients
            </Button>
            <Button size="sm" variant={showingOwnPatients ? 'outline' : 'default'} onClick={() => showOwnPatients(false)}>
              All doctors
            </Button>
            {showingOwnPatients && <span className="text-muted-foreground">— {ownConsultant.name}</span>}
          </div>
        )}
        {tab !== 'discounts' && (
          <OpdFilterBar
            tab={tab}
            filters={barFilters}
            onChange={handleFiltersChange}
            onRefresh={handleRefresh}
            isRefreshing={isRefreshing}
            onExport={handleExport}
            lockDepartmentAndConsultant={Boolean(scopedConsultantId)}
          />
        )}

        <Tabs value={tab} onValueChange={handleTabChange}>
          <TabsList>
            <TabsTrigger value="patients" className="gap-1.5">
              <Users className="h-4 w-4" />
              Patient List
            </TabsTrigger>
            <TabsTrigger value="consultations" className="gap-1.5">
              <Stethoscope className="h-4 w-4" />
              Consultants List
            </TabsTrigger>
            {showInvestigations && (
              <TabsTrigger value="investigations" className="gap-1.5">
                <FlaskConical className="h-4 w-4" />
                Investigations List
              </TabsTrigger>
            )}
            <TabsTrigger value="procedures" className="gap-1.5">
              <Activity className="h-4 w-4" />
              Procedures List
            </TabsTrigger>
            {showAdmissions && (
              <TabsTrigger value="admissions" className="gap-1.5">
                <BedDouble className="h-4 w-4" />
                Admissions List
              </TabsTrigger>
            )}
            {canSeeOpdLists && (
              <TabsTrigger value="scheduled" className="gap-1.5">
                <CalendarClock className="h-4 w-4" />
                Scheduled Visits
              </TabsTrigger>
            )}
            {canSeeOpdLists && (
              <TabsTrigger value="marked" className="gap-1.5">
                <Flag className="h-4 w-4" />
                Marked Patients
              </TabsTrigger>
            )}
            {scopedConsultantId && (
              <TabsTrigger value="discounts" className="gap-1.5">
                <BadgePercent className="h-4 w-4" />
                Discount Approvals
                {pendingDiscountCount > 0 && (
                  <span className="rounded-full bg-warning px-1.5 text-xs font-semibold leading-5 text-warning-foreground">{pendingDiscountCount}</span>
                )}
              </TabsTrigger>
            )}
          </TabsList>

          <TabsContent value="patients">
            <OpdPatientListTable filters={queryFilters} page={page} onPageChange={setPage} sort={patientSort} onSortChange={handlePatientSortChange} />
          </TabsContent>

          <TabsContent value="consultations">
            <OpdConsultationListTable
              filters={queryFilters}
              onViewPatients={(consultantId) => {
                setFilters((prev) => ({ ...prev, consultantId }));
                setTab('patients');
                setPage(1);
              }}
            />
          </TabsContent>

          {showInvestigations && (
            <TabsContent value="investigations">
              <OpdInvestigationsListTable filters={queryFilters} page={page} onPageChange={setPage} />
            </TabsContent>
          )}

          <TabsContent value="procedures">
            <OpdProceduresListTable filters={queryFilters} page={page} onPageChange={setPage} />
          </TabsContent>

          {showAdmissions && (
            <TabsContent value="admissions">
              <OpdAdmissionsListTable filters={queryFilters} page={page} onPageChange={setPage} />
            </TabsContent>
          )}

          {canSeeOpdLists && (
            <TabsContent value="scheduled">
              <OpdScheduledVisitsTable filters={{ ...queryFilters, ...scheduledRange }} />
            </TabsContent>
          )}

          {canSeeOpdLists && (
            <TabsContent value="marked">
              <OpdMarkedPatientsTable filters={queryFilters} />
            </TabsContent>
          )}

          {scopedConsultantId && (
            <TabsContent value="discounts">
              <MyDiscountApprovals />
            </TabsContent>
          )}
        </Tabs>
      </div>
    </div>
  );
}
