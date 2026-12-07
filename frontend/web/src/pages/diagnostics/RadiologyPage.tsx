import { ScanLine, X } from 'lucide-react';
import { useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { Button } from '@/components/ui/button';
import { PatientXrayImages, RadiologyScanList, initialRadiologyScanFilters, type RadiologyScanFilters, type RadiologyScanPatient } from '@/features/radiology';
import { PatientNameLink } from '@/components/PatientNameLink';

/** Radiology ('/diagnostics/radiology'): the billed scans (ADR-210) — filtered by search, scan
 * category (Ultrasound first) and consultant — then a picked patient's stored images, each with
 * an AI-drafted read saved to the patient's record for the clinician to review. The list's
 * filters and page are kept here, so "Change patient" comes back to the same list. */
export default function RadiologyPage() {
  const [patient, setPatient] = useState<RadiologyScanPatient | null>(null);
  const [filters, setFilters] = useState<RadiologyScanFilters>(initialRadiologyScanFilters);
  const [page, setPage] = useState(1);

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner icon={ScanLine} title="Radiology" subtitle="Patient X-ray images with AI-assisted reading for clinician review." />

      <div className="flex flex-1 flex-col gap-5 p-6 lg:p-8">
        {patient ? (
          <>
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-card px-4 py-3">
              <div className="flex items-center gap-3">
                <div className="flex h-10 w-10 items-center justify-center rounded-full bg-fuchsia-100 text-sm font-semibold text-fuchsia-700 dark:bg-fuchsia-500/20 dark:text-fuchsia-300" aria-hidden>
                  {patient.initials}
                </div>
                <div>
                  <PatientNameLink patientId={patient.id}>{patient.name}</PatientNameLink>
                  <p className="text-xs text-muted-foreground">
                    UHID {patient.uhid}
                    {patient.age != null && ` · ${patient.age} Yrs`}
                    {patient.gender && ` · ${patient.gender}`}
                  </p>
                </div>
              </div>
              <Button variant="outline" size="sm" onClick={() => setPatient(null)}>
                <X className="mr-2 h-4 w-4" />
                Change patient
              </Button>
            </div>
            <PatientXrayImages patientId={patient.id} />
          </>
        ) : (
          <RadiologyScanList filters={filters} onFiltersChange={setFilters} page={page} onPageChange={setPage} onSelect={setPatient} />
        )}
      </div>
    </div>
  );
}
