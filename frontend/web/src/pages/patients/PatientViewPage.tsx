import { ArrowLeft, Loader2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { useAuth } from '../../features/auth/AuthContext';
import { PatientDetails, PatientLabel, PatientPrintTemplate, PatientSummaryCard, usePatientQuery } from '../../features/patients';

export default function PatientViewPage() {
  const { id } = useParams<{ id: string }>();
  const { data: patient, isPending, isError } = usePatientQuery(id);
  // A doctor's sign-in has no Reception and Registration (ADR-150): back goes to Patient Enquiry.
  const { user } = useAuth();
  const isDoctor = user?.role === 'doctor';
  // The active tab lives in ?tab= so a link can land on a specific tab (e.g. the Billing tab)
  // and Back from an invoice/lab order opened from Billing or Timeline returns to that tab.
  const [searchParams, setSearchParams] = useSearchParams();
  const activeTab = searchParams.get('tab') ?? 'overview';
  const setActiveTab = (tab: string) =>
    setSearchParams(
      (params) => {
        const next = new URLSearchParams(params);
        if (tab === 'overview') next.delete('tab');
        else next.set('tab', tab);
        return next;
      },
      { replace: true },
    );

  // Print Label (ADR-272): the label takes the full sheet's place as the page's print target, then
  // the sheet comes back once the print dialog closes, so Print and Ctrl+P still print the sheet.
  const [isPrintingLabel, setIsPrintingLabel] = useState(false);
  useEffect(() => {
    if (!isPrintingLabel) return;
    const finish = () => setIsPrintingLabel(false);
    window.addEventListener('afterprint', finish);
    // Let the label render into the print target before the print dialog reads the page.
    const timer = setTimeout(() => window.print(), 100);
    return () => {
      clearTimeout(timer);
      window.removeEventListener('afterprint', finish);
    };
  }, [isPrintingLabel]);

  if (isPending) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading patient…
      </div>
    );
  }

  if (isError || !patient) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Patient not found.
        </p>
      </div>
    );
  }

  return (
    <div className="flex flex-1 flex-col">
      <div className="px-3 pt-2 lg:px-4 print:hidden">
        <Link
          to={isDoctor ? '/patients/enquiry' : '/patients/registration'}
          className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
        >
          <ArrowLeft className="h-4 w-4" />
          {isDoctor ? 'Back to patient enquiry' : 'Back to registration'}
        </Link>
      </div>

      <div className="flex flex-1 flex-col gap-3 p-3 pt-2 lg:p-4 lg:pt-2">
        <div className="flex w-full flex-col gap-3">
          <PatientSummaryCard patient={patient} onPrintLabel={() => setIsPrintingLabel(true)} />
          <PatientDetails patient={patient} activeTab={activeTab} onActiveTabChange={setActiveTab} />
        </div>
      </div>

      {/* What the Print and Print Label buttons in PatientSummaryCard actually print — hidden on
          screen. One at a time: two print targets would print on top of each other. */}
      {isPrintingLabel ? <PatientLabel patient={patient} /> : <PatientPrintTemplate patient={patient} />}
    </div>
  );
}
