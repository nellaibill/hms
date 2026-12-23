import { branding } from '@/config/branding';
import { useBrandLogo } from '@/features/branding/brandLogo';
import { PrintPageStyle } from '@/features/branding/components/PrintPageStyle';
import { resolvePrintPageSetup } from '@/features/branding/printPageSetup';
import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { hasResults, isLabResultItem } from '../resultEntryMode';
import { flagFor, matchResultTemplates, parseRangeText, tidyResult } from '../resultTemplates';
import type { LabOrder, LabResultParameter } from '../types';
import { RUPEE_FONT_FAMILY } from '@/lib/rupeeFont';
import { formatUhid } from '@/lib/uhid';

interface LabReportPrintTemplateProps {
  order: LabOrder;
  /** Result-entry-only flow (ADR-207): print only the lab tests that have results, a template's
   * tests (e.g. LFT) as one section, and no "verified" footer. */
  entryOnly?: boolean;
  /** Printed under the patient's name when known. */
  patient?: { ageYears: number | null; gender: string | null };
  /** ADR-270: the bill the tests were billed on, printed under the patient's name. None for an
   * IPD ward order (no bill of its own). */
  billNumber?: string | null;
}

interface ReportSection {
  key: string;
  title: string;
  sampleType?: string | null;
  parameters: LabResultParameter[];
}

/** The sections to print: every item on its own (the full workflow), or, in the result-entry-only
 * flow, only lab items with results, a template's items merged in template line order. */
function reportSections(order: LabOrder, entryOnly: boolean): ReportSection[] {
  if (!entryOnly) {
    return order.items.map((item) => ({ key: item.id, title: item.testName, sampleType: item.sampleType, parameters: item.parameters }));
  }

  const { matches, unmatched } = matchResultTemplates(order.items.filter((item) => isLabResultItem(item) && hasResults(item)));
  const templateSections = matches.map(({ template, entries }) => ({
    key: template.code,
    title: template.title,
    sampleType: template.sampleType,
    parameters: entries.flatMap(({ item, member }) => {
      const position = (name: string) => {
        const index = member.rows.findIndex((row) => row.label === name);
        return index === -1 ? member.rows.length : index;
      };
      return [...item.parameters].sort((a, b) => position(a.parameterName) - position(b.parameterName));
    }),
  }));
  const otherSections = unmatched.map((item) => ({ key: item.id, title: item.testName, sampleType: item.sampleType, parameters: item.parameters }));
  return [...templateSections, ...otherSections];
}

/** Space left at the top of every printed page for the lab's pre-printed letterhead, on top of
 * the hospital's page margin. The same on every page: the report's own top and bottom padding
 * is dropped in print (it would land on the first or last page only). 40.9 mm = the 25 mm first
 * set + the 40 px top padding page 1 used to add + the 20 px the lab asked for on 7 Dec. */
const LETTERHEAD_SPACE_MM = 40.9;

/** Space left at the bottom of every printed page for the letterhead's footer, on top of the
 * hospital's page margin: 100 px (26.5 mm), asked for on 12 Dec (was 120 px / 31.8 mm from 7 Dec). */
const LETTERHEAD_FOOTER_SPACE_MM = 26.5;

const REPORT_DATE: Intl.DateTimeFormatOptions = { day: '2-digit', month: 'short', year: 'numeric' };
const REPORT_DATE_TIME: Intl.DateTimeFormatOptions = { ...REPORT_DATE, hour: 'numeric', minute: '2-digit' };

/** ADR-218: how an out-of-range result is marked in place of a Flag column: printed bold, with
 * ↑ after a high one and ↓ after a low one. Null for a normal or unflagged result. Critical and
 * Abnormal don't say which way, so the arrow comes from the printed range when it is a plain one
 * ("1.8 - 2.4", "Up to 5"); otherwise the result is bold with no arrow.
 * A result saved with spaces in its number ("6 . 8") was read as text, so it was saved with no
 * flag at all: its flag is worked out here from the printed range instead. */
function outOfRangeArrow(parameter: LabResultParameter): string | null {
  const { flag } = parameter;
  const savedWithSpaces = tidyResult(parameter.resultValue) !== parameter.resultValue.trim();
  if (flag === 'Normal' || (!flag && !savedWithSpaces)) return null;
  let direction: string | null = flag ?? null;
  if (flag !== 'High' && flag !== 'Low') {
    const range = parseRangeText(parameter.referenceRange);
    direction = range ? flagFor(parameter.resultValue, range) : null;
    if (!flag && direction !== 'High' && direction !== 'Low') return null;
  }
  if (direction === 'High') return '↑';
  if (direction === 'Low') return '↓';
  return '';
}

/** ADR-221: every section's table shares these column widths (a fixed table layout), so Result,
 * Unit and Reference Range start at the same place down the whole report and the table uses the
 * page's full width, instead of each section sizing its columns to its own values.
 * ADR-256: Reference Range is the widest column (it was 30%), so a range typed one per line
 * ("Adult female Follicular: 1.90-12.50") fits on its line. At the report's 15 px on A4 with the
 * default 12 mm margins, Result still fits "No crystals seen", Unit "lakhs/cumm" and Parameter
 * "C-Reactive Protein (CRP)" on one line. */
const REPORT_COLUMNS = [
  { key: 'parameter', width: '29%' },
  { key: 'result', width: '19%' },
  { key: 'unit', width: '15%' },
  { key: 'range', width: '37%' },
] as const;

/** The patient and order details as two label : value columns, like the lab's own reports. */
function PatientBlock({
  order,
  patient,
  billNumber,
  entryOnly,
}: Pick<LabReportPrintTemplateProps, 'order' | 'patient' | 'billNumber'> & { entryOnly: boolean }) {
  const ageSex =
    patient && (patient.ageYears !== null || patient.gender)
      ? `${patient.ageYears !== null ? `${patient.ageYears} Yrs` : '—'} / ${patient.gender ?? '—'}`
      : null;
  const left: [string, string | null][] = [
    ['Patient Name', order.patientName],
    ['Bill No.', billNumber ?? null],
    ['UHID', formatUhid(order.patientUhid)],
    ['Age / Sex', ageSex],
  ];
  const right: [string, string | null][] = [
    ['Lab No.', order.labOrderNumber],
    ['Date', new Date(order.createdAt).toLocaleString('en-IN', REPORT_DATE_TIME)],
    ['Source', order.source ?? null],
    ...(!entryOnly && order.reportGeneratedAt ? [['Generated', new Date(order.reportGeneratedAt).toLocaleString('en-IN', REPORT_DATE_TIME)] as [string, string]] : []),
    ...(!entryOnly && order.reportReleasedAt ? [['Released', new Date(order.reportReleasedAt).toLocaleString('en-IN', REPORT_DATE_TIME)] as [string, string]] : []),
    // ADR-270: in place of ADR-218's Printed (when this copy was printed): when the results were
    // last saved (Save result). Left out until they are.
    ['Report Generation Time', order.resultsSavedAt ? new Date(order.resultsSavedAt).toLocaleString('en-IN', REPORT_DATE_TIME) : null],
  ];
  const column = (rows: [string, string | null][], className = '') => (
    <table className={`text-sm ${className}`}>
      <tbody>
        {rows
          .filter(([, value]) => value)
          .map(([label, value]) => (
            <tr key={label}>
              {/* ADR-270: the long "Report Generation Time" may take two lines (see below). */}
              <td className={`${label === 'Report Generation Time' ? '' : 'whitespace-nowrap '}py-0.5 pr-2 align-top text-gray-600`}>{label}</td>
              <td className="py-0.5 pr-2 align-top text-gray-600">:</td>
              {/* ADR-270: only the patient's name may wrap; a date or number stays on one line. */}
              <td className={label === 'Patient Name' ? 'py-0.5 align-top font-bold' : 'whitespace-nowrap py-0.5 align-top font-semibold'}>{value}</td>
            </tr>
          ))}
      </tbody>
    </table>
  );
  return (
    <div className="mt-4 flex items-start justify-between gap-6 border-y border-black py-2.5">
      {/* ADR-270: when the two columns don't fit (an A4 page leaves 623 px), the right one gives
          way first, its "Report Generation Time" taking two lines, so a name keeps its line; a
          very long name still wraps once the right column can give no more. */}
      {column(left, 'shrink-[0.001]')}
      {column(right)}
    </div>
  );
}

/**
 * The actual printed lab report — mirrors InvoicePrintTemplate.tsx's exact pattern: a hidden
 * div shown only via the `.print-target`/`print:block` rule (index.css) once printing starts,
 * with its own fixed black/white/serif layout independent of the app's on-screen theme. No PDF
 * library — browser print only, per this repo's established convention.
 */
export function LabReportPrintTemplate({ order, entryOnly = false, patient, billNumber }: LabReportPrintTemplateProps) {
  const { data: brandingConfig } = useBrandingQuery();
  const hospitalName = brandingConfig?.hospitalName ?? branding.hospitalName;
  const appTitle = brandingConfig?.appTitle ?? branding.systemName;
  // The configured Print logo, else the Primary logo, else the bundled default.
  const printLogo = useBrandLogo('print');
  const pageMarginMm = resolvePrintPageSetup(brandingConfig?.printSettings, 'labReport').marginMm;

  return (
    // Result-entry-only flow: also shown on screen, as the Report tab's preview of what prints.
    // ADR-255: lining-nums: Georgia's digits otherwise rise and drop (old-style figures, e.g. the
    // 3, 5 and 9 below the line); every number on the report sits level on the line instead.
    <div
      className={entryOnly ? 'print-target bg-white p-10 text-black lining-nums print:py-0' : 'print-target hidden bg-white p-10 text-black lining-nums print:block'}
      style={{ fontFamily: `Georgia, "Times New Roman", ${RUPEE_FONT_FAMILY}, serif` }}
    >
      <PrintPageStyle document="labReport" />
      {entryOnly && (
        <>
          {/* Every page, not just the first: a long report's second sheet is letterhead too. */}
          <style>{`@media print { @page { margin-top: ${pageMarginMm + LETTERHEAD_SPACE_MM}mm; margin-bottom: ${pageMarginMm + LETTERHEAD_FOOTER_SPACE_MM}mm; } }`}</style>
          <div
            className="mb-4 flex items-center justify-center rounded border border-dashed border-gray-300 text-xs text-gray-400 print:hidden"
            style={{ height: `${LETTERHEAD_SPACE_MM}mm` }}
          >
            Space for the hospital letterhead
          </div>
        </>
      )}
      {entryOnly ? (
        // The lab prints on its letterhead, which carries the logo, name and address: only the
        // title prints here.
        <div className="text-center">
          <span className="border-b-2 border-black px-1 pb-0.5 text-base font-bold uppercase tracking-[0.25em]">Laboratory Report</span>
        </div>
      ) : (
        <div className="flex flex-col items-center gap-1 border-b-2 border-black pb-4 text-center">
          <img src={printLogo.url} alt={hospitalName} className="max-w-full" style={{ width: printLogo.display.width, height: printLogo.display.height, objectFit: printLogo.display.fit }} />
          <span className="text-2xl font-bold tracking-tight">{hospitalName}</span>
          <span className="text-xs text-gray-600">{appTitle}</span>
          <span className="mt-1 text-sm font-semibold uppercase tracking-widest">Laboratory Report</span>
        </div>
      )}

      <PatientBlock order={order} patient={patient} billNumber={billNumber} entryOnly={entryOnly} />

      {/* ADR-253: one table for every section, so the column headings print once, at the top of
          the results and again at the top of each new page (the browser repeats a table's
          header row), instead of under every section heading. Each section is a heading row kept
          with its first result row, and a result row never splits across pages. One table also
          means no separate block follows a table that ran onto the next page, which some browsers
          printed over its last rows (LAB-2026-195). 20 px before the results, 18 px between
          sections, 4 px above and below each row. */}
      {/* ADR-256: 15 px (was 14 px), a little bigger to read. */}
      <table className="mt-5 w-full table-fixed border-collapse text-[15px] leading-[1.4]">
        <colgroup>
          {REPORT_COLUMNS.map((column) => (
            <col key={column.key} style={{ width: column.width }} />
          ))}
        </colgroup>
        <thead>
          <tr className="border-b-2 border-black">
            <th className="py-1 pr-2 text-left font-semibold">Parameter</th>
            <th className="py-1 pr-2 text-left font-semibold">Result</th>
            <th className="py-1 pr-2 text-left font-semibold">Unit</th>
            <th className="py-1 text-left font-semibold">Reference Range</th>
          </tr>
        </thead>
        {reportSections(order, entryOnly).map((section, index) => (
          <tbody key={section.key}>
            <tr className="break-inside-avoid break-after-avoid">
              <td colSpan={REPORT_COLUMNS.length} className={index === 0 ? 'pb-1 pt-2' : 'pb-1 pt-[18px]'}>
                <div className="flex items-baseline justify-between border-b border-black pb-1">
                  <span className="text-base font-bold">{section.title}</span>
                  {section.sampleType && !(entryOnly && section.sampleType === 'Other') && (
                    <span className="text-xs text-gray-600">Sample: {section.sampleType}</span>
                  )}
                </div>
              </td>
            </tr>
            {section.parameters.length === 0 ? (
              <tr>
                <td colSpan={REPORT_COLUMNS.length} className="py-1 text-gray-600">
                  No result parameters recorded.
                </td>
              </tr>
            ) : (
              section.parameters.map((parameter) => {
                const arrow = outOfRangeArrow(parameter);
                return (
                  // ADR-255: every column starts at the top left of its cell, so a long reference
                  // range (e.g. Beta HCG's) reads from the top beside its parameter, not centred.
                  // ADR-256: the range keeps the lines it was typed on (Reference Ranges' Printed
                  // Text, or the result form's Reference Range box).
                  <tr key={parameter.id} className="break-inside-avoid border-b border-gray-300">
                    <td className="break-words py-1 pr-2 align-top">{parameter.parameterName}</td>
                    <td className={arrow === null ? 'break-words py-1 pr-2 align-top' : 'break-words py-1 pr-2 align-top font-bold'}>
                      {tidyResult(parameter.resultValue)}
                      {arrow && <span className="ml-1">{arrow}</span>}
                    </td>
                    <td className="break-words py-1 pr-2 align-top text-gray-600">{parameter.unit ?? '—'}</td>
                    <td className="whitespace-pre-line break-words py-1 text-left align-top text-gray-600">{parameter.referenceRange ?? '—'}</td>
                  </tr>
                );
              })
            )}
          </tbody>
        ))}
      </table>

      {/* The print time moved up beside Source (ADR-218). */}
      {!entryOnly && <p className="mt-10 border-t border-gray-300 pt-3 text-xs text-gray-600">Every result verified prior to report generation.</p>}
      {entryOnly && (
        <div
          className="mt-4 flex items-center justify-center rounded border border-dashed border-gray-300 text-xs text-gray-400 print:hidden"
          style={{ height: `${LETTERHEAD_FOOTER_SPACE_MM}mm` }}
        >
          Space for the letterhead footer
        </div>
      )}
    </div>
  );
}
