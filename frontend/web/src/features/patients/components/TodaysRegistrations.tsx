import { Loader2 } from 'lucide-react';
import { Link } from 'react-router-dom';
import { ConsultantName } from '@/components/ConsultantName';
import { DepartmentName } from '@/components/DepartmentName';
import { formatReportDate } from '@/lib/reportDateRange';
import { useTodaysRegistrationsQuery } from '../hooks/useTodaysRegistrationsQuery';

function formatTime(iso: string): string {
  return new Date(iso).toLocaleTimeString('en-IN', {
    hour: 'numeric',
    minute: '2-digit',
    hour12: true,
  });
}

/** Today's newly registered patients, newest first, below the New Patient Registration form.
 * The whole day is in one scrolling box, with no paging: the form above has its own Previous and
 * Next buttons, and a second pair under them would be easy to mix up. Names open in a new tab, so
 * a half-filled form isn't lost. */
export function TodaysRegistrations() {
  const { data, isPending, isError } = useTodaysRegistrationsQuery();
  const patients = data?.patients ?? [];

  return (
    <section
      aria-labelledby="todays-registrations-title"
      className="flex w-full max-w-[100rem] flex-col gap-4 rounded-lg border border-border bg-card p-5 shadow-soft-md sm:p-6"
    >
      <div className="border-b border-border px-1 pb-3">
        <h2 id="todays-registrations-title" className="text-lg font-semibold text-primary">
          Patients Registered Today
        </h2>
        {data && (
          <p className="mt-0.5 text-sm text-muted-foreground">
            {formatReportDate(data.date)} ·{' '}
            {data.truncated
              ? `latest ${patients.length} patients`
              : `${patients.length} ${patients.length === 1 ? 'patient' : 'patients'}`}
          </p>
        )}
      </div>

      {isPending ? (
        <div className="flex items-center justify-center gap-2 py-8 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading today&apos;s patients…
        </div>
      ) : isError && !data ? (
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Couldn&apos;t load today&apos;s registered patients.
        </p>
      ) : patients.length === 0 ? (
        <p className="py-8 text-center text-sm text-muted-foreground">
          No new patients registered yet today.
        </p>
      ) : (
        <div className="max-h-[65vh] overflow-auto rounded-lg border border-border">
          <table className="w-full text-sm">
            <thead className="sticky top-0 z-10 bg-sidebar-active text-left text-xs font-medium uppercase tracking-wide text-sidebar-active-foreground">
              <tr>
                <th className="whitespace-nowrap px-4 py-2.5">S.No.</th>
                <th className="whitespace-nowrap px-4 py-2.5">Time</th>
                <th className="px-4 py-2.5">Patient</th>
                <th className="whitespace-nowrap px-4 py-2.5">Age / Gender</th>
                <th className="px-4 py-2.5">UHID</th>
                <th className="px-4 py-2.5">Phone</th>
                <th className="px-4 py-2.5">Consultant</th>
                <th className="px-4 py-2.5">Department</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border">
              {patients.map((patient, index) => (
                <tr key={patient.id} className="hover:bg-muted/30">
                  <td className="px-4 py-3 tabular-nums text-muted-foreground">{index + 1}</td>
                  <td className="whitespace-nowrap px-4 py-3 tabular-nums text-muted-foreground">
                    {formatTime(patient.createdAt)}
                  </td>
                  <td className="px-4 py-3">
                    {/* rel="opener", not PatientNameLink's noopener: the sign-in is in sessionStorage,
                        which the browser copies to a new tab only when the tab keeps its opener.
                        Without it the new tab asks to sign in again. Safe here: it's our own page. */}
                    <Link
                      to={`/patients/registration/${patient.id}`}
                      target="_blank"
                      rel="opener"
                      className="font-medium text-foreground hover:text-primary hover:underline"
                    >
                      {[patient.title, patient.firstName, patient.lastName]
                        .filter(Boolean)
                        .join(' ')}
                    </Link>
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 text-muted-foreground">
                    {patient.age} Yrs · {patient.gender}
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 font-mono text-xs text-muted-foreground">
                    {patient.uhid}
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">{patient.primaryPhone}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-muted-foreground">
                    {patient.lastVisitConsultantId ? (
                      <ConsultantName consultantId={patient.lastVisitConsultantId} />
                    ) : (
                      '—'
                    )}
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 text-muted-foreground">
                    {patient.lastVisitDepartmentId ? (
                      <DepartmentName departmentId={patient.lastVisitDepartmentId} />
                    ) : (
                      '—'
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
