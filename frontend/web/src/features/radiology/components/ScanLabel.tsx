import type { ScanLabelFields } from '../scanLabel';
import { SCAN_LABEL_SIZE } from '../scanLabel';

/** A label word on the scan label: bold, in its own grid column so every value after it starts
 * at the same edge. */
function Key({ children, underlined = false }: { children: string; underlined?: boolean }) {
  // An underline drawn as a border hugs the word exactly — text-decoration on a small bold font
  // stuck out to the left of the first letter.
  return <span className={`w-fit whitespace-nowrap font-bold ${underlined ? 'border-b border-black' : ''}`}>{children}</span>;
}

/**
 * One scan label (ADR-211), drawn at its real size in millimetres — the same element is the
 * on-screen preview and the printout, so what the room sees is what the printer gets. Plain
 * black on white and a plain sans-serif: a thermal label has no greys, and the app's theme
 * mustn't reach paper. One four-column grid (label, value, label, value) lines everything up:
 * SBDate, RefNo, Pname, Age and Ref.by values share one edge; SCDate and Sex share the second
 * label column and their values the second value column. Long names and scan names wrap
 * rather than run off the label.
 */
export function ScanLabel({ fields }: { fields: ScanLabelFields }) {
  return (
    <div
      className="box-border overflow-hidden bg-white text-black"
      style={{
        width: `${SCAN_LABEL_SIZE.widthMm}mm`,
        height: `${SCAN_LABEL_SIZE.heightMm}mm`,
        padding: '3mm 4mm',
        fontFamily: 'Arial, Helvetica, sans-serif',
        fontSize: '9.5pt',
        lineHeight: 1.25,
      }}
    >
      <div className="grid grid-cols-[auto_minmax(0,1fr)_auto_auto] items-baseline gap-x-[2.5mm] gap-y-[1.2mm]">
        <Key>SBDate</Key>
        <span className="whitespace-nowrap">{fields.billedAt}</span>
        <Key>SCDate</Key>
        <span className="whitespace-nowrap">{fields.completedAt}</span>

        <Key>RefNo</Key>
        <span className="col-span-3">{fields.refNo}</span>

        <Key>Pname</Key>
        <span className="col-span-3 break-words font-bold">{fields.patientName}</span>

        <Key>Age</Key>
        <span>{fields.age}</span>
        <Key underlined>Sex</Key>
        <span>{fields.sex}</span>

        <Key>Ref.by</Key>
        <span className="col-span-3 break-words">{fields.referredBy}</span>
      </div>

      <div className="mt-[1.8mm] flex flex-col gap-[0.8mm]">
        <Key underlined>Scan Name</Key>
        <span className="break-words font-bold" style={{ fontSize: '10.5pt' }}>
          {fields.scanName}
        </span>
      </div>
    </div>
  );
}
