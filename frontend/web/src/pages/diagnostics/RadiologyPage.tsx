import type { RadiologyListItem } from '@hms/shared';
import { ScanLine } from 'lucide-react';
import { useState } from 'react';
import { PageBanner } from '@/components/PageBanner';
import { PatientXrayImages, RadiologyScanList, SelectedScanPanel, initialRadiologyScanFilters, type RadiologyScanFilters } from '@/features/radiology';

/** Radiology ('/diagnostics/radiology'): the billed scans (ADR-210) — filtered by search, scan
 * category (Ultrasound first) and consultant, each pending or completed (ADR-211) — then a picked
 * scan: Complete scan prints its label and marks it done, with the patient's stored images below,
 * each with an AI-drafted read for the clinician to review. The list's filters and page are kept
 * here, so "Back to scans" comes back to the same list. */
export default function RadiologyPage() {
  const [scan, setScan] = useState<RadiologyListItem | null>(null);
  const [filters, setFilters] = useState<RadiologyScanFilters>(initialRadiologyScanFilters);
  const [page, setPage] = useState(1);

  return (
    <div className="flex flex-1 flex-col">
      <PageBanner icon={ScanLine} title="Radiology" subtitle="Patient X-ray images with AI-assisted reading for clinician review." />

      <div className="flex flex-1 flex-col gap-5 p-6 lg:p-8">
        {scan ? (
          <>
            <SelectedScanPanel scan={scan} onScanChange={setScan} onBack={() => setScan(null)} />
            <PatientXrayImages patientId={scan.patientId} />
          </>
        ) : (
          <RadiologyScanList filters={filters} onFiltersChange={setFilters} page={page} onPageChange={setPage} onSelect={setScan} />
        )}
      </div>
    </div>
  );
}
