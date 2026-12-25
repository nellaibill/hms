import type { Patient } from '@hms/shared';
import { LabelPrint, LabelSheet } from '@/features/labels';
import { formatUhid } from '@/lib/uhid';

/** `right` starts the label's second column, set apart from the values of the first. */
function Key({ children, right = false }: { children: string; right?: boolean }) {
  return (
    <span className={`whitespace-nowrap font-bold ${right ? 'ml-[1.5mm]' : ''}`}>{children}</span>
  );
}

/**
 * One patient label (ADR-272), printed from the patient page's Print Label button. Two columns:
 * name (in capitals, without title), age and gender on the left, UHID (as "04-10-01", ADR-273) and
 * phone number on the right. The right column takes the width it needs and never wraps; a long
 * name wraps on the left, to four lines at most, so everything stays on the label.
 *
 * Rendered only while the label prints, in place of PatientPrintTemplate: both are print targets,
 * and two on the page would print on top of each other.
 */
export function PatientLabel({ patient }: { patient: Patient }) {
  const name = [patient.firstName, patient.lastName].filter(Boolean).join(' ').toUpperCase();

  return (
    <LabelPrint>
      <LabelSheet>
        <div className="grid grid-cols-[auto_minmax(0,1fr)_auto_auto] items-baseline gap-x-[2mm] gap-y-[2.5mm]">
          <Key>Name</Key>
          <span className="line-clamp-4 break-words font-bold" style={{ fontSize: '10.5pt' }}>
            {name}
          </span>
          <Key right>UHID</Key>
          <span className="whitespace-nowrap font-bold">{formatUhid(patient.uhid)}</span>

          <Key>Age</Key>
          <span>{patient.age} Yrs</span>
          <Key right>Phone</Key>
          <span className="whitespace-nowrap">{patient.primaryPhone}</span>

          <Key>Gender</Key>
          <span>{patient.gender}</span>
        </div>
      </LabelSheet>
    </LabelPrint>
  );
}
