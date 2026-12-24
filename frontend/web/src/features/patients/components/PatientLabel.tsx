import type { Patient } from '@hms/shared';
import { SCAN_LABEL_SIZE } from '@/features/radiology/scanLabel';

/** The same label stock as the radiology scan label (ADR-211), so one printer setup does both. */
const PATIENT_LABEL_SIZE = SCAN_LABEL_SIZE;

/** `right` starts the label's second column, set apart from the values of the first. */
function Key({ children, right = false }: { children: string; right?: boolean }) {
  return (
    <span className={`whitespace-nowrap font-bold ${right ? 'ml-[1.5mm]' : ''}`}>{children}</span>
  );
}

/**
 * One patient label (ADR-272), printed from the patient page's Print Label button, drawn at its
 * real size in millimetres. Two columns: name, age and gender on the left, UHID and phone number
 * on the right. Made like ScanLabel: plain black Arial on white, as a thermal label has no greys
 * and the app's theme mustn't reach paper, and the name in capitals without title. The right
 * column takes the width it needs and never wraps; a long name wraps on the left, to four lines
 * at most, so everything stays on the label.
 *
 * Rendered only while the label prints, in place of PatientPrintTemplate: both are print targets,
 * and two on the page would print on top of each other.
 */
export function PatientLabel({ patient }: { patient: Patient }) {
  const { widthMm, heightMm } = PATIENT_LABEL_SIZE;
  const name = [patient.firstName, patient.lastName].filter(Boolean).join(' ').toUpperCase();

  return (
    <div className="print-target hidden print:block">
      <style>{`@media print { @page { size: ${widthMm}mm ${heightMm}mm; margin: 0; } }`}</style>
      <div
        className="box-border flex flex-col justify-center overflow-hidden bg-white text-black"
        style={{
          width: `${widthMm}mm`,
          height: `${heightMm}mm`,
          padding: '3mm',
          fontFamily: 'Arial, Helvetica, sans-serif',
          fontSize: '10pt',
          lineHeight: 1.25,
        }}
      >
        <div className="grid grid-cols-[auto_minmax(0,1fr)_auto_auto] items-baseline gap-x-[2mm] gap-y-[2.5mm]">
          <Key>Name</Key>
          <span className="line-clamp-4 break-words font-bold" style={{ fontSize: '10.5pt' }}>
            {name}
          </span>
          <Key right>UHID</Key>
          <span className="whitespace-nowrap font-bold">{patient.uhid}</span>

          <Key>Age</Key>
          <span>{patient.age} Yrs</span>
          <Key right>Phone</Key>
          <span className="whitespace-nowrap">{patient.primaryPhone}</span>

          <Key>Gender</Key>
          <span>{patient.gender}</span>
        </div>
      </div>
    </div>
  );
}
