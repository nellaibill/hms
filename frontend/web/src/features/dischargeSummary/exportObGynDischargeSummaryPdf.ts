import type { DischargeSummary } from '@hms/shared';
import { jsPDF } from 'jspdf';
import type { PdfImage } from '@/lib/loadImageForPdf';
import {
  drawLetterhead,
  drawPageFrame,
  FORM_COLORS as COLORS,
  heightOf,
  PAGE_LIMIT,
  PAGE_WIDTH,
  printable,
  reachOf,
  readingText,
  tableRow,
  withUnit,
  wrapText,
  type Block as FormBlock,
  type Rgb,
  type Row,
  type TableColumn,
} from './departmentFormPdf';
import { EMERGENCY_REVIEW_PROMPT, type ObGynTemplate } from './obgynTemplateText';
import { PRINTED_DELIVERY_ROWS } from './previousDeliveries';
import { formatReportDateTime } from './reportFormat';
import { OBGYN_HEADER_LABELS, type ReportHeaderText } from './reportHeader';

// Positions in mm, measured on the hospital's "Discharge Summary" Word template (its Obstetrics and
// Gynaecology forms) and brought from Letter to A4.
const LEFT = 12.5;
const RIGHT = 197;
const FIRST_PAGE_TOP = 63.5;
const LATER_PAGE_TOP = 15;

const TEXT_SIZE = 12;
const LINE = 4.6;
/** From a field's last line to the next field's label: one empty line between them. */
const FIELD_GAP = LINE * 2;

/** Lists and tables up to these lengths are never split over two pages. */
const WHOLE_LINES = 8;
const WHOLE_TABLE_ROWS = 10;

/** Where the forms' indented lists start. */
const ADVICE_INDENT = 70;

const STYLES = {
  section: { weight: 'bold', color: COLORS.label },
  sub: { weight: 'normal', color: COLORS.label },
  strong: { weight: 'bold', color: COLORS.ink },
  text: { weight: 'normal', color: COLORS.ink },
} satisfies Record<string, { weight: 'bold' | 'normal'; color: Rgb }>;
type Style = keyof typeof STYLES;

const DELIVERY_COLUMNS: TableColumn[] = [
  { head: 'S.NO', width: 17 },
  { head: 'YEAR', width: 21 },
  { head: 'GA', width: 21 },
  { head: 'MODE OF DELIVERY', width: 38 },
  { head: 'INDICATION', width: 44 },
  { head: 'BABY DETAILS', width: 40 },
];
const DELIVERY_TABLE_LEFT = 14.5;
const DELIVERY_GRID: Rgb = [110, 110, 110];

const DRUG_COLUMNS: TableColumn[] = [
  { head: 'Name of the Drugs with dosage', width: 64, align: 'left' },
  { head: 'Route', width: 18 },
  { head: 'Frequency', width: 28 },
  { head: 'No. of Days', width: 21 },
  { head: 'Quantity', width: 20 },
  { head: 'BF/AF (Food)', width: 17 },
];
const DRUG_TABLE_LEFT = (PAGE_WIDTH - DRUG_COLUMNS.reduce((total, column) => total + column.width, 0)) / 2;
/** The template's table has seven rows; unused ones stay blank. */
const MINIMUM_DRUG_ROWS = 7;

/** The records department's number on Lakshmi Hospitals' own printed form; no other hospital's. */
const LAKSHMI_FORM_NUMBER = 'Lak.hosp.nellai/MRD/IP-FILE/2023/1001';

/** isFilled: something is entered in it, so it needn't leave room to write by hand. */
interface Block extends FormBlock {
  isFilled?: boolean;
}

/** Some text at one place on a line. */
interface Piece {
  x: number;
  text: string;
  style?: Style;
}

/** A label right-aligned at `labelEnd`, its value wrapping in the column after it. */
interface Detail {
  label: string;
  labelEnd: number;
  value: string;
  width: number;
}

export interface ObGynDischargeSummaryPdfInput {
  summary: DischargeSummary;
  template: ObGynTemplate;
  /** The patient and admission details to print — see resolveReportHeader. */
  header: ReportHeaderText;
  admissionNumber: string;
  hospitalName: string;
  /** null prints the hospital's name in the letterhead box. */
  logo: PdfImage | null;
  preparedBy: string | null;
  checkedBy: string | null;
}

/**
 * Client-side PDF of an Obstetrics or Gynaecology discharge summary (ADR-284), laid out like the
 * hospital's own Word forms. Anything not filled in keeps its label and room to write it in by
 * hand; long text simply moves what follows further down.
 */
export function exportObGynDischargeSummaryPdf(input: ObGynDischargeSummaryPdfInput) {
  const { summary, header } = input;
  const details = summary.obstetricsGynaecology;
  const isObstetrics = input.template === 'Obstetrics';
  const doc = new jsPDF({ compress: true });

  // ---- Text ----------------------------------------------------------------------------------

  function setStyle(style: Style = 'text') {
    doc.setFont('times', STYLES[style].weight);
    doc.setFontSize(TEXT_SIZE);
    doc.setTextColor(...STYLES[style].color);
  }

  /** jsPDF measures with kerning but prints without it, which matters where a value runs on after its label. */
  function widthOf(text: string, style: Style): number {
    setStyle(style);
    return (doc.getStringUnitWidth(text, { font: doc.getFont(), fontSize: TEXT_SIZE, doKerning: false }) * TEXT_SIZE) / doc.internal.scaleFactor;
  }

  /** The value's lines between `x` and the right-hand margin; none when it is blank. */
  function textLines(value: string | null | undefined, x: number, style: Style = 'text'): Piece[][] {
    const text = printable(value);
    if (!text) return [];
    setStyle(style);
    return text.split('\n').flatMap((paragraph) => wrapText(doc, paragraph, RIGHT - x, RIGHT - x).map((line) => [{ x, text: line, style }]));
  }

  /** `slot` is the least room to leave, `gap` the distance from the last line to what follows. */
  function lines(content: Piece[][], options: { slot?: number; gap?: number; keepWithNext?: boolean; isFilled?: boolean } = {}): Block {
    const { slot = 0, gap = FIELD_GAP, keepWithNext = false, isFilled } = options;
    return {
      slot,
      isFilled,
      rows: content.map((pieces, index) => ({
        advance: index === content.length - 1 ? gap : LINE,
        depth: 1.4,
        isSpace: pieces.every((piece) => !piece.text),
        // A label is never parted from its first line either.
        keepWithNext: keepWithNext || (index < content.length - 1 && (index === 0 || content.length <= WHOLE_LINES)),
        draw: (baseline) => {
          for (const { x, text, style } of pieces) {
            if (!text) continue;
            setStyle(style);
            doc.text(text, x, baseline);
          }
        },
      })),
    };
  }

  // ---- Fields --------------------------------------------------------------------------------

  /** "LABEL : value" running on after the label. Text with line breaks of its own starts below it. */
  function runOn(
    label: string,
    value: string | null | undefined,
    slot: number,
    options: { label?: Style; value?: Style; gap?: number; keepWithNext?: boolean } = {},
  ): Block {
    const { label: labelStyle = 'section', value: valueStyle = 'text', gap, keepWithNext } = options;
    const labelPiece: Piece = { x: LEFT, text: label, style: labelStyle };
    const text = printable(value);
    if (text.includes('\n')) return lines([[labelPiece], ...textLines(text, LEFT, valueStyle)], { slot, gap, keepWithNext, isFilled: true });

    const start = widthOf(label, labelStyle) + 1.5;
    setStyle(valueStyle);
    const [first, ...rest] = text ? wrapText(doc, text, RIGHT - LEFT - start, RIGHT - LEFT) : [''];
    return lines(
      [[labelPiece, { x: LEFT + start, text: first, style: valueStyle }], ...rest.map((line) => [{ x: LEFT, text: line, style: valueStyle }])],
      {
        slot,
        gap,
        keepWithNext,
        isFilled: text !== '',
      },
    );
  }

  /** The label on a line of its own, the value below it from `x`. */
  function below(label: string, value: string | null | undefined, x: number, slot: number, labelStyle: Style = 'section'): Block {
    return lines([[{ x: LEFT, text: label, style: labelStyle }], ...textLines(value, x)], { slot, isFilled: printable(value) !== '' });
  }

  /** Text whose label is the section title above it. */
  function unlabelled(value: string | null | undefined, slot: number): Block {
    const content = textLines(value, LEFT);
    return content.length > 0 ? lines(content, { slot, isFilled: true }) : { slot, rows: [] };
  }

  function sectionTitle(text: string): Block {
    return lines([[{ x: (PAGE_WIDTH - widthOf(text, 'section')) / 2, text, style: 'section' }]], { gap: LINE + 1.2, keepWithNext: true });
  }

  /** "BP :", then the reading and its unit — or the unit after room to write the reading in. */
  function reading(x: number, label: string, value: string, unit: string, style: Style = 'text'): Piece[] {
    const start = x + widthOf(label, style) + 1.5;
    const text = printable(value).replace(/\n+/g, ' ');
    return [
      { x, text: label, style },
      { x: text ? start : start + 14, text: text || unit },
    ];
  }

  /** Two values on one line, or on two when the first one is too long for that. */
  function sideBySide(first: Piece[], secondColumn: number, second: (x: number) => Piece[]): Piece[][] {
    const last = first[first.length - 1];
    const fits = last.x + widthOf(last.text, last.style ?? 'text') < secondColumn - 3;
    return fits ? [[...first, ...second(secondColumn)]] : [first, second(first[0].x)];
  }

  function detailRow(items: Detail[], options: { style?: Style; pitch: number; minimumLines?: number; keepWithNext?: boolean }): Row {
    const cells = items.map((item) => {
      setStyle();
      const text = printable(item.value);
      return { ...item, lines: text ? text.split('\n').flatMap((line) => wrapText(doc, line, item.width, item.width)) : [''] };
    });
    const count = Math.max(options.minimumLines ?? 1, ...cells.map((cell) => cell.lines.length));
    return {
      advance: (count - 1) * LINE + options.pitch,
      depth: (count - 1) * LINE + 1.4,
      keepWithNext: options.keepWithNext,
      draw: (baseline) => {
        for (const cell of cells) {
          setStyle(options.style);
          doc.text(cell.label, cell.labelEnd, baseline, { align: 'right' });
          setStyle();
          cell.lines.forEach((line, index) => {
            if (line) doc.text(line, cell.labelEnd + 2, baseline + index * LINE);
          });
        }
      },
    };
  }

  /** The patient and admission details, with the line below them. */
  function patientDetails(): Block {
    const detail = (key: keyof ReportHeaderText, labelEnd: number, width: number): Detail => ({
      label: `${OBGYN_HEADER_LABELS[key]}:`,
      labelEnd,
      value: header[key],
      width,
    });
    const row = (items: Detail[], minimumLines?: number) => detailRow(items, { style: 'section', pitch: 5.8, minimumLines, keepWithNext: true });
    return {
      slot: 0,
      rows: [
        row([detail('patientName', 39, 55), detail('age', 107, 20), detail('husbandName', 149, 46)]),
        row([detail('uhid', 39, 75), detail('ipNumber', 149, 46)]),
        row([detail('address', 39, 85), detail('contactNumber', 149, 46)], 3),
        row([
          detail('dateOfAdmission', 57.5, 52),
          { label: 'Date of Procedure:', labelEnd: 149, value: formatReportDateTime(summary.procedureDateTime), width: 46 },
        ]),
        row([detail('dateOfDischarge', 57.5, 52), detail('consultant', 149, 46)]),
        {
          advance: 6.5,
          depth: 1,
          keepWithNext: true,
          draw: (baseline) => {
            doc.setDrawColor(...COLORS.ink);
            doc.setLineWidth(0.6);
            doc.line(15, baseline - 0.8, 194, baseline - 0.8);
          },
        },
      ],
    };
  }

  function menstrualHistory(): Block {
    const x = 47.5;
    const item = (label: string, value: string | null | undefined, at = x): Piece[] => [
      { x: at, text: label },
      { x: at + widthOf(label, 'text') + 1.5, text: printable(value).replace(/\n+/g, ' ') },
    ];
    const gynaecology = sideBySide(item('HMB :', details.hmb), 110, (at) => item('Dysmenorrhoea :', details.dysmenorrhoea, at));

    const cycles = textLines(details.menstrualCycles, x);
    return lines([
      [{ x: LEFT, text: 'PERSONAL HISTORY :', style: 'section' }],
      [{ x: LEFT, text: 'Menstrual history:', style: 'sub' }],
      ...(cycles.length > 0 ? cycles : [[]]),
      ...(isObstetrics ? [] : gynaecology.flatMap(wrapPieces)),
      item('LMP :', details.lmp),
      isObstetrics ? item('EDC :', details.edc) : item('PMP :', details.pmp),
    ]);
  }

  /** A line whose last piece is too long for it, carried on below. */
  function wrapPieces(pieces: Piece[]): Piece[][] {
    const last = pieces[pieces.length - 1];
    setStyle(last.style);
    const [first, ...rest] = wrapText(doc, last.text, RIGHT - last.x, RIGHT - last.x);
    return [[...pieces.slice(0, -1), { ...last, text: first }], ...rest.map((text) => [{ ...last, text }])];
  }

  function obstetricHistory(): Block[] {
    if (!isObstetrics) return [below('Obstetric history:', details.obstetricHistory, 47.5, 13.8, 'sub')];

    const parity = printable(details.obstetricHistory).replace(/\n+/g, ' ');
    const label = 'Parity index –';
    const start = LEFT + widthOf(label, 'text') + 1.5;
    const head = tableRow(
      doc,
      DELIVERY_COLUMNS,
      DELIVERY_TABLE_LEFT,
      DELIVERY_COLUMNS.map((column) => column.head),
      { minimumHeight: 12.6, head: true, headSize: 12, headWeight: 'normal', grid: DELIVERY_GRID },
    );
    const rows = Array.from({ length: Math.max(PRINTED_DELIVERY_ROWS, details.previousDeliveries.length) }, (_, index) => {
      const delivery = details.previousDeliveries[index];
      return tableRow(
        doc,
        DELIVERY_COLUMNS,
        DELIVERY_TABLE_LEFT,
        [
          String(index + 1),
          delivery?.year ?? '',
          delivery?.gestationalAge ?? '',
          delivery?.modeOfDelivery ?? '',
          delivery?.indication ?? '',
          delivery?.babyDetails ?? '',
        ],
        { minimumHeight: 7.6, grid: DELIVERY_GRID, repeatHead: head },
      );
    });
    return [
      lines(
        [
          [{ x: LEFT, text: 'Obstetric history:', style: 'sub' }],
          ...wrapPieces([
            { x: LEFT, text: label },
            { x: start, text: parity },
          ]),
        ],
        {
          gap: LINE + 0.6,
          keepWithNext: true,
        },
      ),
      table(head, rows, 7.5),
    ];
  }

  function table(head: Row, rows: Row[], gap: number): Block {
    const last = rows[rows.length - 1];
    const keepWithNext = rows.length <= WHOLE_TABLE_ROWS;
    return {
      slot: 0,
      rows: [
        { ...head, keepWithNext: true },
        ...rows.slice(0, -1).map((row) => ({ ...row, keepWithNext })),
        { ...last, advance: last.advance + gap },
      ],
    };
  }

  function medications(): Block[] {
    const drugs = [...summary.medications].sort((a, b) => a.sortOrder - b.sortOrder);
    const head = tableRow(
      doc,
      DRUG_COLUMNS,
      DRUG_TABLE_LEFT,
      DRUG_COLUMNS.map((column) => column.head),
      { minimumHeight: 11.5, head: true, headSize: 11 },
    );
    const rows = Array.from({ length: Math.max(MINIMUM_DRUG_ROWS, drugs.length) }, (_, index) => {
      const drug = drugs[index];
      const cells = drug
        ? [
            `${drug.drugName} ${drug.dose}`,
            drug.route,
            drug.frequency ?? '',
            String(drug.durationDays),
            drug.quantity ?? '',
            drug.foodInstruction === 'BeforeFood' ? 'BF' : 'AF',
          ]
        : DRUG_COLUMNS.map(() => '');
      const fill = index % 2 === 0 ? (index === 0 ? COLORS.rowOdd : COLORS.rowEven) : undefined;
      return tableRow(doc, DRUG_COLUMNS, DRUG_TABLE_LEFT, cells, { minimumHeight: 7.2, fill, repeatHead: head });
    });
    return [lines([[{ x: LEFT, text: 'DISCHARGE MEDICATIONS :', style: 'section' }]], { gap: LINE, keepWithNext: true }), table(head, rows, 15)];
  }

  function signatures(): Block {
    const fromLeft = (label: string) => ({ label, labelEnd: LEFT + widthOf(label, 'text') });
    const rows = [
      detailRow(
        [
          { ...fromLeft('Prepared by:'), value: input.preparedBy ?? '', width: 80 },
          { label: 'Consultant Name:', labelEnd: 149, value: header.consultant, width: 46 },
        ],
        { pitch: 9, keepWithNext: true },
      ),
      detailRow(
        [
          // The form's "Dr." is for a name written in by hand: whoever is chosen need not be one.
          { ...fromLeft('Verified by:'), value: input.checkedBy ?? 'Dr.', width: 45 },
          { label: 'Hospital Seal', labelEnd: 108, value: '', width: 10 },
          { label: 'Consultant Sign:', labelEnd: 149, value: '', width: 46 },
        ],
        { pitch: 9, keepWithNext: true },
      ),
    ];
    const formNumber = /lakshmi/i.test(input.hospitalName) ? LAKSHMI_FORM_NUMBER : '';
    return { slot: 0, rows: [...rows, ...lines([[{ x: LEFT, text: formNumber }]]).rows] };
  }

  // ---- The form ------------------------------------------------------------------------------

  const examination: Block[] = [
    sectionTitle('CLINICAL EXAMINATION'),
    unlabelled(summary.generalExamination, 13.8),
    lines([
      [{ x: LEFT, text: 'Vitals :', style: 'sub' }],
      reading(22.5, 'BP :', readingText(summary.bloodPressure, 'mmHg'), 'mmHg'),
      reading(22.5, 'PR :', withUnit(summary.pulseRate, '/min'), '/min'),
    ]),
    below('P/A :', summary.paFindings, 22.5, isObstetrics ? 27.6 : 13.8, 'sub'),
    ...(isObstetrics ? [] : [below('P/S :', details.psFindings, 22.5, 13.8, 'sub')]),
    below('P/V :', details.pvFindings, 22.5, 16, 'sub'),
  ];

  const conditionAtDischarge = lines([
    [{ x: LEFT, text: 'CONDITION AT DISCHARGE:', style: 'section' }],
    ...textLines(summary.conditionAtDischarge, ADVICE_INDENT),
    ...sideBySide(reading(ADVICE_INDENT, 'Hb:', readingText(details.hbAtDischarge, 'g/dL'), 'g/dL', 'strong'), ADVICE_INDENT + 40, (x) =>
      reading(x, 'BP:', readingText(details.bpAtDischarge, 'mmHg'), 'mmHg', 'strong'),
    ),
  ]);
  // Room for the condition itself when it is still to be written in, above the readings.
  if (!summary.conditionAtDischarge?.trim()) conditionAtDischarge.rows[0].advance = LINE * 4;

  const emergencyLabel = 'EMERGENCY REVIEW :';
  const emergencyReview = lines(
    [
      [
        { x: LEFT, text: emergencyLabel, style: 'section' },
        { x: LEFT + widthOf(emergencyLabel, 'section') + 1.5, text: EMERGENCY_REVIEW_PROMPT },
      ],
      ...textLines(summary.emergencyInstructions, ADVICE_INDENT),
    ],
    { slot: 27.6, isFilled: printable(summary.emergencyInstructions) !== '' },
  );

  const blocks: Block[] = [
    patientDetails(),
    runOn('DIAGNOSIS :', summary.finalDiagnosis, 19),
    runOn('PROCEDURE DONE :', summary.proceduresDone, 14),
    runOn('Indication:', details.indication, 9.2),
    runOn('DRUG ALLERGIES :', header.drugAllergy, 9.2),
    sectionTitle('HISTORY'),
    isObstetrics ? unlabelled(summary.historyOfPresentingIllness, 23) : below('PRESENTING ILLNESS:', summary.historyOfPresentingIllness, LEFT, 32),
    ...(isObstetrics ? [below('ANTENATAL HISTORY:', details.antenatalHistory, 60, 40, 'sub')] : []),
    runOn('MEDICINE ON ADMISSION :', details.medicineOnAdmission, 22),
    runOn('PAST HISTORY :', summary.pastMedicalHistory, 22),
    menstrualHistory(),
    below('Marital History:', details.maritalHistory, isObstetrics ? 35 : 47.5, 13.8, 'sub'),
    ...obstetricHistory(),
    runOn('FAMILY HISTORY :', summary.familyHistory, 13.8),
    ...examination,
    sectionTitle('INVESTIGATIONS'),
    runOn('Blood Group:', header.bloodGroup, 0, { label: 'strong', gap: LINE, keepWithNext: true }),
    unlabelled(details.investigations, 18),
    sectionTitle('COURSE IN THE HOSPITAL AND DISCUSSION'),
    unlabelled(summary.courseInHospital, 60),
    below('Treatment Given:', details.treatmentGiven, 33.8, 32, 'strong'),
    sectionTitle('OPERATIVE NOTES'),
    isObstetrics
      ? below('Procedure Done:', summary.operativeNotes, LEFT, 75)
      : runOn('Procedure Done:', summary.procedureName, 9.2, { value: 'strong', keepWithNext: true }),
    ...(isObstetrics ? [] : [unlabelled(summary.operativeNotes, 65)]),
    conditionAtDischarge,
    below('DISCHARGE ADVICE:', details.dischargeAdvice, ADVICE_INDENT, isObstetrics ? 50 : 27.6),
    runOn('FOLLOW-UP :', summary.reviewInstructions, 9.2),
    emergencyReview,
    ...medications(),
    signatures(),
  ];

  // ---- Page flow -----------------------------------------------------------------------------

  const rows = blocks.flatMap((block) => block.rows);

  /**
   * Goes through the form from top to bottom and returns the number of pages it takes. `spare` is
   * how much of the room a filled-in field leaves unused is kept (0 to 1); a blank field always
   * keeps all of its room. Pass print = false to only count.
   */
  function layOut(spare: number, print: boolean): number {
    let page = 1;
    let cursorY = FIRST_PAGE_TOP;
    let rowIndex = 0;
    for (const block of blocks) {
      for (const row of block.rows) {
        if (cursorY + reachOf(rows, rowIndex) > PAGE_LIMIT && cursorY > LATER_PAGE_TOP) {
          // The space between two paragraphs isn't carried over to the top of a page.
          if (row.isSpace) {
            rowIndex++;
            continue;
          }
          page++;
          cursorY = LATER_PAGE_TOP;
          if (print) {
            doc.addPage();
            drawPageFrame(doc, summary.status);
          }
          if (row.repeatHead) {
            if (print) row.repeatHead.draw(cursorY - 2);
            cursorY += row.repeatHead.advance - 2;
          }
        }
        if (print) row.draw(cursorY);
        cursorY += row.advance;
        rowIndex++;
      }
      cursorY += Math.max(0, block.slot - heightOf(block)) * (block.isFilled ? spare : 1);
    }
    return page;
  }

  drawPageFrame(doc, summary.status);
  drawLetterhead(doc, input.logo, input.hospitalName, `${input.template.toUpperCase()} DISCHARGE SUMMARY`);
  // The form's own spacing, unless closing it up a little saves a page.
  const spacings = [1, 0.75, 0.5, 0.25, 0];
  const pageCounts = spacings.map((spare) => layOut(spare, false));
  layOut(spacings[pageCounts.indexOf(Math.min(...pageCounts))], true);

  doc.save(`discharge-summary-${input.admissionNumber}.pdf`);
}
