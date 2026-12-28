import type { DischargeMedicationRequest, DischargeSummary } from '@hms/shared';
import { GState, jsPDF } from 'jspdf';
import type { PdfImage } from '@/lib/loadImageForPdf';
import type { PrintLogo } from './logoForPrint';
import { formatReportDateTime } from './reportFormat';
import { REPORT_HEADER_LABELS, type ReportHeaderText } from './reportHeader';

type Rgb = [number, number, number];

const COLORS = {
  ink: [0, 0, 0],
  label: [2, 193, 255],
  border: [0, 176, 240],
  grid: [200, 200, 200],
  rowOdd: [222, 234, 246],
  rowEven: [219, 229, 241],
  draft: [185, 40, 40],
} satisfies Record<string, Rgb>;

// A4 portrait, in mm. The positions below are the ones measured on the hospital's "Orthopaedic
// Discharge Summary" Word template, so a short summary prints exactly like the paper form.
const PAGE_WIDTH = 210;
const BORDER = { left: 8.4, top: 8.4, right: 201.6, bottom: 288.5 };
const LEFT = 14.3;
const SURGICAL_LEFT = 11.7;
const RIGHT = 196;
const COLUMN_TWO = 113.4;
/** Nothing is printed below this line. */
const LIMIT = 286.5;
/** First baseline of whatever is carried over to an extra page. */
const CONTINUED_TOP = 33;

const LABEL_SIZE = 14;
const TEXT_SIZE = 12;
const LINE = 5;
/** The least distance from one field's last line to the next field's label. */
const FIELD_GAP = 7.6;

const EMERGENCY_LABEL = 'Emergency Care/Review –';
const EMERGENCY_PROMPT = 'Call the Hospital / Come to the Casualty immediately if the patient has any one of the following signs/symptoms:';

const TABLE_LEFT = 8.7;
const TABLE_COLUMNS = [
  { head: 'Name of the Drugs with dosage', width: 55 },
  { head: 'Route', width: 17.5 },
  { head: 'Frequency', width: 27.5 },
  { head: 'Mor', width: 15 },
  { head: 'Noon', width: 17.5 },
  { head: 'Eve', width: 12.5 },
  { head: 'Ngt', width: 12.5 },
  { head: 'No. of Days', width: 16.7 },
  { head: 'BF/AF (Food)', width: 18.7 },
];
const TABLE_WIDTH = TABLE_COLUMNS.reduce((total, column) => total + column.width, 0);
/** The template's table has seven rows; unused ones stay blank. */
const MINIMUM_TABLE_ROWS = 7;

/** Characters doctors type or paste that jsPDF's built-in fonts can't print — a single one
 * would garble its whole line. */
const PRINTABLE_FORMS: Record<string, string> = {
  '≥': '>=',
  '≤': '<=',
  '→': '->',
  '←': '<-',
  '−': '-',
  '‑': '-',
  '≈': '~',
  '✓': 'Yes',
  '✔': 'Yes',
  '′': "'",
  '″': '"',
  '₂': '2',
  '\t': ' ',
};
const UNPRINTABLE = /[^\n\x20-\x7e\xa1-\xff€‚ƒ„…†‡ˆ‰Š‹ŒŽ‘’“”•–—˜™š›œžŸ]/gu;

function printable(value: string | null | undefined): string {
  return (value ?? '')
    .replace(/\r\n?/g, '\n')
    .replace(UNPRINTABLE, (character) => PRINTABLE_FORMS[character] ?? (/\s/u.test(character) ? ' ' : '?'))
    .trim();
}

function withUnit(value: number | null | undefined, unit: string): string {
  return value === null || value === undefined ? '' : `${value} ${unit}`;
}

/** The form accepts a reading with or without its "mmHg", so add the unit only when it's missing. */
function bloodPressureText(value: string | null | undefined): string {
  const reading = value?.trim() ?? '';
  return /^[\d\s/]+$/.test(reading) ? `${reading} mmHg` : reading;
}

/** One line on the page. `advance` is the distance to the next row's baseline. */
interface Row {
  advance: number;
  /** How far below its baseline the row reaches, to know whether it still fits on the page. */
  depth: number;
  draw: (baseline: number) => void;
  /** Never the last thing on a page: a heading, or a label whose text starts on the next line. */
  keepWithNext?: boolean;
  /** Printed again first when this row starts a new page — the medication table's head. */
  repeatHead?: Row;
}

/** A field, heading or panel. `slot` is the room the template gives it, up to the next one. */
interface Block {
  slot: number;
  rows: Row[];
}

interface Cell {
  label: string;
  value: string;
}

export interface OrthoDischargeSummaryPdfInput {
  summary: DischargeSummary;
  /** The patient and admission details to print — see resolveReportHeader. */
  header: ReportHeaderText;
  admissionNumber: string;
  hospitalName: string;
  /** null prints the hospital's name in the letterhead box, and no watermark. */
  logo: PrintLogo | null;
  preparedBy: string | null;
  checkedBy: string | null;
}

/**
 * Client-side PDF of an Orthopaedic discharge summary (ADR-283), laid out like the hospital's own
 * four-page Word form. Anything not filled in keeps its label and blank space, so it can be
 * written in by hand. Long text first takes up the blank space on its page; only when that runs
 * out does it carry on to an extra page, and what follows moves down with it.
 */
export function exportOrthoDischargeSummaryPdf(input: OrthoDischargeSummaryPdfInput) {
  const { summary, header } = input;
  const doc = new jsPDF({ compress: true });
  let cursorY = 0;

  // ---- Drawing -------------------------------------------------------------------------------

  function labelStyle(color: Rgb = COLORS.label) {
    doc.setFont('times', 'bold');
    doc.setFontSize(LABEL_SIZE);
    doc.setTextColor(...color);
  }

  function textStyle() {
    doc.setFont('times', 'normal');
    doc.setFontSize(TEXT_SIZE);
    doc.setTextColor(...COLORS.ink);
  }

  /** Wraps one paragraph in the current font; the first line can be narrower, to run on after a label. */
  function wrap(paragraph: string, firstWidth: number, width: number): string[] {
    const lines: string[] = [];
    let line = '';
    const limit = () => (lines.length === 0 ? firstWidth : width);
    for (const word of paragraph.split(/ +/).filter(Boolean)) {
      const joined = line ? `${line} ${word}` : word;
      if (doc.getTextWidth(joined) <= limit()) {
        line = joined;
        continue;
      }
      if (line || lines.length === 0) lines.push(line);
      line = word;
      while (doc.getTextWidth(line) > width) {
        let fits = line.length - 1;
        while (fits > 1 && doc.getTextWidth(line.slice(0, fits)) > width) fits--;
        lines.push(line.slice(0, fits));
        line = line.slice(fits);
      }
    }
    return [...lines, line];
  }

  /** The lines of a labelled value. The first is what runs on after the label: '' when the text
   * has line breaks of its own, which starts it on the next line instead. */
  function valueLines(value: string, width: number, labelWidth: number): string[] {
    textStyle();
    const text = printable(value);
    if (!text) return [''];
    const paragraphs = text.split('\n');
    if (paragraphs.length === 1) return wrap(text, width - labelWidth, width);
    return ['', ...paragraphs.flatMap((paragraph) => wrap(paragraph, width, width))];
  }

  function labelWidthOf(label: string): number {
    labelStyle();
    return doc.getTextWidth(label) + 2;
  }

  /** "Label: value" over as many lines as it needs. Returns a drawing function and the line count. */
  function layOutCell(cell: Cell, x: number, width: number, color: Rgb = COLORS.label) {
    const label = cell.label;
    const labelWidth = labelWidthOf(label);
    const lines = valueLines(cell.value, width, labelWidth);
    return {
      lines: lines.length,
      drawLine(index: number, baseline: number) {
        if (index === 0) {
          labelStyle(color);
          doc.text(label, x, baseline);
        }
        if (!lines[index]) return;
        textStyle();
        doc.text(lines[index], index === 0 ? x + labelWidth : x, baseline);
      },
    };
  }

  function rule(baseline: number, left = 13, right = 196) {
    doc.setDrawColor(...COLORS.ink);
    doc.setLineWidth(0.8);
    doc.line(left, baseline, right, baseline);
  }

  function centredTitle(text: string, baseline: number, size: number, options: { color?: Rgb; underline?: boolean } = {}) {
    const { color = COLORS.ink, underline = true } = options;
    doc.setFont('helvetica', 'bold');
    doc.setFontSize(size);
    doc.setTextColor(...color);
    doc.text(text, PAGE_WIDTH / 2, baseline, { align: 'center' });
    if (!underline) return;
    const half = doc.getTextWidth(text) / 2;
    doc.setDrawColor(...color);
    doc.setLineWidth(0.35);
    doc.line(PAGE_WIDTH / 2 - half, baseline + 1, PAGE_WIDTH / 2 + half, baseline + 1);
  }

  function placeImage(image: PdfImage, box: { x: number; y: number; width: number; height: number }, alias: string) {
    const scale = Math.min(box.width / image.width, box.height / image.height);
    const width = image.width * scale;
    const height = image.height * scale;
    doc.addImage(image.dataUrl, 'PNG', box.x + (box.width - width) / 2, box.y + (box.height - height) / 2, width, height, alias, 'FAST');
  }

  /** Border, watermark and heading — everything a page has before its fields. */
  function startPage() {
    const page = doc.getCurrentPageInfo().pageNumber;
    if (input.logo) {
      doc.saveGraphicsState();
      doc.setGState(new GState({ opacity: 0.1 }));
      placeImage(input.logo.emblem, { x: 62, y: 105, width: 90, height: 90 }, 'watermark');
      doc.restoreGraphicsState();
    }

    doc.setDrawColor(...COLORS.border);
    doc.setLineWidth(0.25);
    doc.setLineDashPattern([0.3, 0.5], 0);
    doc.rect(BORDER.left, BORDER.top, BORDER.right - BORDER.left, BORDER.bottom - BORDER.top, 'S');
    doc.setLineDashPattern([], 0);

    if (summary.status !== 'Finalized') {
      doc.setFont('helvetica', 'bold');
      doc.setFontSize(8);
      doc.setTextColor(...COLORS.draft);
      doc.text(`${summary.status.toUpperCase()} — NOT FINALIZED`, PAGE_WIDTH / 2, 292.8, { align: 'center' });
    }

    if (page === 1) {
      const box = { x: 37.3, y: 9.2, width: 139.6, height: 35.2 };
      doc.setFillColor(255, 255, 255);
      doc.setDrawColor(...COLORS.ink);
      doc.setLineWidth(0.35);
      doc.rect(box.x, box.y, box.width, box.height, 'FD');
      if (input.logo) {
        placeImage(input.logo.logo, { x: box.x + 3, y: box.y + 2, width: box.width - 6, height: box.height - 4 }, 'letterhead-logo');
      } else {
        centredTitle(printable(input.hospitalName), box.y + box.height / 2 + 2, 20, { underline: false });
      }
      centredTitle('ORTHOPAEDIC DISCHARGE SUMMARY', 50.8, 16);
      return;
    }

    centredTitle('ORTHOPAEDIC DISCHARGE SUMMARY', 13.6, 16, { underline: false });
    const identity = [
      layOutCell({ label: `${REPORT_HEADER_LABELS.patientName}:`, value: header.patientName }, LEFT, 124, COLORS.ink),
      layOutCell({ label: `${REPORT_HEADER_LABELS.uhid}:`, value: header.uhid }, 141.6, RIGHT - 141.6, COLORS.ink),
    ];
    // Two lines fit above the page's first field.
    for (const cell of identity) for (let index = 0; index < Math.min(cell.lines, 2); index++) cell.drawLine(index, 23.2 + index * 4.6);
  }

  // ---- Fields --------------------------------------------------------------------------------

  function textRows(count: number, draw: (index: number, baseline: number) => void, startsOnNextLine: boolean): Row[] {
    return Array.from({ length: count }, (_, index) => ({
      advance: index === count - 1 ? FIELD_GAP : index === 0 && startsOnNextLine ? LINE + 0.6 : LINE,
      depth: 1.4,
      draw: (baseline: number) => draw(index, baseline),
      keepWithNext: index === 0 && count > 1,
    }));
  }

  function field(label: string, value: string | null | undefined, slot: number, x = LEFT): Block {
    const cell = layOutCell({ label: `${label}:`, value: value ?? '' }, x, RIGHT - x);
    return { slot, rows: textRows(cell.lines, cell.drawLine, (value ?? '').trim().includes('\n')) };
  }

  /** Values side by side, each wrapping in its own column (vitals and systemic findings). */
  function columns(items: (Cell & { x: number })[], slot: number, lead?: string): Block {
    const cells = items.map((item, index) => {
      const end = index < items.length - 1 ? items[index + 1].x - 3 : RIGHT;
      return layOutCell(item, item.x, end - item.x, COLORS.ink);
    });
    return {
      slot,
      rows: textRows(
        Math.max(...cells.map((cell) => cell.lines)),
        (index, baseline) => {
          if (index === 0 && lead) {
            labelStyle();
            doc.text(lead, LEFT, baseline);
          }
          for (const cell of cells) if (index < cell.lines) cell.drawLine(index, baseline);
        },
        false,
      ),
    };
  }

  /**
   * The two-column label panels. Each group is one left-hand field beside one or more right-hand
   * ones, as on the form, where the address runs alongside three admission details.
   */
  function panel(groups: { left: Cell; right: Cell[] }[], x: { left: number; right: number }, slot: number, gap: number, color?: Rgb): Block {
    const pitch = 8.7;
    const placed: { top: number; cell: ReturnType<typeof layOutCell> }[] = [];
    let top = 0;
    let lastLine = 0;
    for (const group of groups) {
      const left = layOutCell(group.left, x.left, x.right - x.left - 3, color);
      placed.push({ top, cell: left });
      let rightTop = top;
      let bottom = top + (left.lines - 1) * LINE;
      for (const detail of group.right) {
        const cell = layOutCell(detail, x.right, RIGHT - x.right, color);
        placed.push({ top: rightTop, cell });
        bottom = Math.max(bottom, rightTop + (cell.lines - 1) * LINE);
        rightTop += (cell.lines - 1) * LINE + pitch;
      }
      lastLine = bottom;
      top = bottom + pitch;
    }
    return {
      slot,
      rows: [
        {
          advance: lastLine + gap,
          depth: lastLine + 1.4,
          draw: (baseline) => {
            for (const { top: offset, cell } of placed) {
              for (let index = 0; index < cell.lines; index++) cell.drawLine(index, baseline + offset + index * LINE);
            }
          },
        },
      ],
    };
  }

  function ruleBlock(slot: number, gap: number): Block {
    return { slot, rows: [{ advance: gap, depth: 0.5, draw: (baseline) => rule(baseline), keepWithNext: true }] };
  }

  function sectionTitle(text: string, slot: number, options: { color?: Rgb; underline?: boolean; size?: number; gap?: number } = {}): Block {
    return {
      slot,
      rows: [
        {
          advance: options.gap ?? 8,
          depth: 1.6,
          draw: (baseline) => centredTitle(text, baseline, options.size ?? 16, options),
          keepWithNext: true,
        },
      ],
    };
  }

  /** The boxed Drug Allergy line. */
  function drugAllergyBox(slot: number): Block {
    const cell = layOutCell({ label: `${REPORT_HEADER_LABELS.drugAllergy}:`, value: header.drugAllergy }, 14.8, RIGHT - 17, COLORS.ink);
    const height = 10.5 + (cell.lines - 1) * LINE;
    return {
      slot,
      rows: [
        {
          advance: height + 1.5,
          depth: height - 7,
          draw: (baseline) => {
            doc.setDrawColor(...COLORS.ink);
            doc.setLineWidth(0.6);
            doc.rect(12.8, baseline - 6.9, 183, height, 'S');
            for (let index = 0; index < cell.lines; index++) cell.drawLine(index, baseline + index * LINE);
          },
        },
      ],
    };
  }

  /** General Examination, with Height and Weight at the right of its first two lines. */
  function generalExamination(slot: number): Block {
    const cell = layOutCell({ label: 'General Examination:', value: summary.generalExamination ?? '' }, LEFT, 146);
    const height = layOutCell({ label: 'Height:', value: withUnit(summary.heightCm, 'cm') }, 164.1, RIGHT - 164.1);
    const weight = layOutCell({ label: 'Weight:', value: withUnit(summary.weightKg, 'kg') }, 164.1, RIGHT - 164.1);
    const rows = textRows(cell.lines, cell.drawLine, (summary.generalExamination ?? '').trim().includes('\n'));
    const drawText = rows[0].draw;
    rows[0].draw = (baseline) => {
      drawText(baseline);
      height.drawLine(0, baseline);
      weight.drawLine(0, baseline + 8.6);
    };
    rows[0].depth = 10;
    // However short the text is, the next field starts below Weight.
    const used = rows.reduce((total, row) => total + row.advance, 0);
    rows[rows.length - 1].advance += Math.max(0, 8.6 + FIELD_GAP - used);
    return { slot, rows };
  }

  // ---- Medications ---------------------------------------------------------------------------

  function medicationCells(medication: DischargeMedicationRequest): string[] {
    const quantities = [medication.morningQty, medication.noonQty, medication.eveningQty, medication.nightQty];
    // An SOS or weekly drug is given by its frequency alone — four zeroes would read as "none".
    const hasQuantities = quantities.some((quantity) => quantity > 0);
    return [
      `${medication.drugName} ${medication.dose}`,
      medication.route,
      medication.frequency ?? '',
      ...quantities.map((quantity) => (hasQuantities ? String(quantity) : '')),
      String(medication.durationDays),
      medication.foodInstruction === 'BeforeFood' ? 'BF' : 'AF',
    ];
  }

  /** `top` is the row's upper edge; the table's rows use it as their baseline. */
  function tableRow(cells: string[], options: { minimumHeight: number; bold?: boolean; fill?: Rgb; repeatHead?: Row }): Row {
    const style = () => {
      doc.setFont('times', options.bold ? 'bold' : 'normal');
      doc.setFontSize(options.bold ? 13 : 11);
      doc.setTextColor(...COLORS.ink);
    };
    style();
    const wrapped = cells.map((cell, index) => {
      const width = TABLE_COLUMNS[index].width - 2.4;
      return printable(cell).split('\n').flatMap((line) => wrap(line, width, width));
    });
    const pitch = options.bold ? 5.6 : 4.6;
    const height = Math.max(options.minimumHeight, Math.max(...wrapped.map((lines) => lines.length)) * pitch + 3.4);
    return {
      advance: height,
      depth: height,
      repeatHead: options.repeatHead,
      draw: (top) => {
        let x = TABLE_LEFT;
        if (options.fill) {
          doc.setFillColor(...options.fill);
          doc.rect(x, top, TABLE_WIDTH, height, 'F');
        }
        doc.setDrawColor(...COLORS.grid);
        doc.setLineWidth(0.2);
        style();
        TABLE_COLUMNS.forEach((column, index) => {
          doc.rect(x, top, column.width, height, 'S');
          const lines = wrapped[index];
          const first = top + (height - (lines.length - 1) * pitch) / 2 + (options.bold ? 1.6 : 1.4);
          // Centred like the form, except the drug names, which read better from the left.
          const centred = options.bold || index > 0;
          lines.forEach((line, lineIndex) => {
            if (line) doc.text(line, centred ? x + column.width / 2 : x + 1.6, first + lineIndex * pitch, centred ? { align: 'center' } : undefined);
          });
          x += column.width;
        });
      },
    };
  }

  function medicationTable(slot: number): Block {
    const medications = [...summary.medications].sort((a, b) => a.sortOrder - b.sortOrder);
    const head = tableRow(
      TABLE_COLUMNS.map((column) => column.head),
      { minimumHeight: 19.9, bold: true },
    );
    const count = Math.max(MINIMUM_TABLE_ROWS, medications.length);
    const rows = Array.from({ length: count }, (_, index) =>
      tableRow(index < medications.length ? medicationCells(medications[index]) : TABLE_COLUMNS.map(() => ''), {
        minimumHeight: 8.9,
        fill: index % 2 === 0 ? (index === 0 ? COLORS.rowOdd : COLORS.rowEven) : undefined,
        repeatHead: head,
      }),
    );
    rows[count - 1] = { ...rows[count - 1], advance: rows[count - 1].advance + 8 };
    return { slot, rows: [{ ...head, keepWithNext: true }, ...rows] };
  }

  /** Emergency Care/Review: a blue label running into the form's own black instruction. */
  function emergencyCare(slot: number): Block {
    const labelWidth = labelWidthOf(EMERGENCY_LABEL);
    labelStyle();
    const prompt = wrap(EMERGENCY_PROMPT, RIGHT - SURGICAL_LEFT - labelWidth, RIGHT - SURGICAL_LEFT);
    textStyle();
    const signs = printable(summary.emergencyInstructions);
    const lines = signs ? signs.split('\n').flatMap((line) => wrap(line, RIGHT - SURGICAL_LEFT, RIGHT - SURGICAL_LEFT)) : [];
    const count = prompt.length + lines.length;
    return {
      slot,
      rows: Array.from({ length: count }, (_, index) => ({
        advance: index === count - 1 ? FIELD_GAP : index < prompt.length ? LINE + 0.6 : LINE,
        depth: 1.4,
        keepWithNext: index < prompt.length,
        draw: (baseline: number) => {
          if (index >= prompt.length) {
            textStyle();
            if (lines[index - prompt.length]) doc.text(lines[index - prompt.length], SURGICAL_LEFT, baseline);
            return;
          }
          labelStyle();
          if (index === 0) doc.text(EMERGENCY_LABEL, SURGICAL_LEFT, baseline);
          labelStyle(COLORS.ink);
          doc.text(prompt[index], index === 0 ? SURGICAL_LEFT + labelWidth : SURGICAL_LEFT, baseline);
        },
      })),
    };
  }

  // ---- Page flow -----------------------------------------------------------------------------

  const needOf = (block: Block) => block.rows.reduce((total, row) => total + row.advance, 0);

  function newPage() {
    doc.addPage();
    startPage();
    cursorY = CONTINUED_TOP;
  }

  /** How far down the page a row reaches, along with the rows it must not be parted from. */
  function reachOf(rows: Row[], index: number): number {
    let reach = 0;
    let offset = 0;
    for (let i = index; i < rows.length; i++) {
      reach = Math.max(reach, offset + rows[i].depth);
      if (!rows[i].keepWithNext) break;
      offset += rows[i].advance;
    }
    return reach;
  }

  /**
   * Prints one of the form's four pages. Every field keeps the template's position while all of
   * them fit; when some hold more than their space, the blank space is cut evenly to make room.
   * Returns whether it ran over to an extra page.
   */
  function printPage(blocks: Block[]): boolean {
    let ranOver = false;
    const rows = blocks.flatMap((block) => block.rows);
    let rowIndex = 0;
    blocks.forEach((block, blockIndex) => {
      const remaining = blocks.slice(blockIndex);
      const needs = remaining.map(needOf);
      const wanted = remaining.map((item, index) => Math.max(item.slot, needs[index]));
      const slack = wanted.reduce((total, value, index) => total + value - needs[index], 0);
      const excess = wanted.reduce((total, value) => total + value, 0) - (LIMIT - cursorY);
      const kept = slack > 0 ? Math.min(1, Math.max(0, 1 - excess / slack)) : 0;
      const blank = (wanted[0] - needs[0]) * kept;

      for (const row of block.rows) {
        if (cursorY + reachOf(rows, rowIndex) > LIMIT && cursorY > CONTINUED_TOP) {
          newPage();
          ranOver = true;
          if (row.repeatHead) {
            row.repeatHead.draw(cursorY);
            cursorY += row.repeatHead.advance;
          }
        }
        row.draw(cursorY);
        cursorY += row.advance;
        rowIndex++;
      }
      cursorY += blank;
    });
    return ranOver;
  }

  // ---- The form ------------------------------------------------------------------------------

  const detail = (key: keyof ReportHeaderText): Cell => ({ label: `${REPORT_HEADER_LABELS[key]}:`, value: header[key] });

  const pages: { top: number; blocks: Block[] }[] = [
    {
      top: 62.9,
      blocks: [
        panel(
          [
            { left: detail('patientName'), right: [detail('uhid')] },
            { left: detail('address'), right: [detail('ageGender'), detail('dateOfAdmission'), detail('wardBed')] },
            { left: detail('consultant'), right: [detail('dateOfDischarge')] },
            { left: detail('referralDoctor'), right: [detail('dischargeStatus')] },
          ],
          { left: LEFT, right: COLUMN_TWO },
          47.3,
          3.8,
        ),
        ruleBlock(11.4, 8.5),
        field('Final Diagnosis', summary.finalDiagnosis, 25.7),
        field('Procedure(s) Done', summary.proceduresDone, 27.9),
        drugAllergyBox(12.1),
        field('Chief Complaints', summary.chiefComplaints, 26.1),
        field('History of Presenting Illness', summary.historyOfPresentingIllness, 43.1),
        field('Past Medical History', summary.pastMedicalHistory, 17.5),
        field('Past Surgical History', summary.pastSurgicalHistory, 12.5),
      ],
    },
    {
      top: 41.9,
      blocks: [
        field('Personal History', summary.personalHistory, 17.5),
        field('Developmental History (Paed)', summary.developmentalHistory, 17.1),
        field('Immunization History (Paed)', summary.immunizationHistory, 17.5),
        field('Family History', summary.familyHistory, 10.5),
        ruleBlock(7.3, 7.3),
        sectionTitle('PHYSICAL EXAMINATION', 8.2),
        generalExamination(17.5),
        field('Head to Foot Examination (Paed)', summary.headToFootExamination, 26),
        columns(
          [
            { label: 'PR –', value: withUnit(summary.pulseRate, '/min'), x: 37 },
            { label: 'RR –', value: withUnit(summary.respiratoryRate, '/min'), x: 98 },
            { label: 'BP –', value: bloodPressureText(summary.bloodPressure), x: 154 },
          ],
          8.5,
          'Vitals:',
        ),
        columns(
          [
            { label: 'TEMP –', value: withUnit(summary.temperatureF, '°F'), x: 62.5 },
            { label: 'SpO2 –', value: withUnit(summary.spO2Percent, '%'), x: 126 },
          ],
          13.7,
        ),
        columns(
          [
            { label: 'CVS:', value: summary.cvsFindings ?? '', x: 66.7 },
            { label: 'RS:', value: summary.rsFindings ?? '', x: 126 },
          ],
          8.9,
          'Systemic Examination:',
        ),
        columns(
          [
            { label: 'P/A:', value: summary.paFindings ?? '', x: 66.7 },
            { label: 'CNS:', value: summary.cnsFindings ?? '', x: 126 },
          ],
          13.7,
        ),
        field('Gait', summary.gait, 13.7),
        field('Local Examination', summary.localExamination, 64.5),
      ],
    },
    {
      top: 33.7,
      blocks: [
        sectionTitle('SURGICAL DETAILS', 9.2),
        panel(
          [
            {
              left: { label: 'Primary Surgeon:', value: summary.primarySurgeon ?? '' },
              right: [{ label: 'Date of Procedure:', value: formatReportDateTime(summary.procedureDateTime) }],
            },
            {
              left: { label: 'Assistant Surgeon(s):', value: summary.assistantSurgeons ?? '' },
              right: [
                { label: 'Anaesthetist:', value: summary.anaesthetist ?? '' },
                { label: 'Anaesthesia:', value: summary.anaesthesia ?? '' },
              ],
            },
            {
              left: { label: 'Scrub Nurse:', value: summary.scrubNurse ?? '' },
              right: [{ label: 'Surgical Position:', value: summary.surgicalPosition ?? '' }],
            },
          ],
          { left: SURGICAL_LEFT, right: COLUMN_TWO },
          43.1,
          FIELD_GAP,
        ),
        field('Name of the Procedure/Surgery', summary.procedureName, 26.4, SURGICAL_LEFT),
        field('Intra-operative Findings', summary.intraOperativeFindings, 26, SURGICAL_LEFT),
        field('Details of the Procedure/Surgery', summary.operativeNotes, 62.9, SURGICAL_LEFT),
        ruleBlock(7, 7),
        sectionTitle('COURSE IN THE HOSPITAL', 8.5),
        unlabelled(summary.courseInHospital, 69.7),
      ],
    },
    {
      top: 33.3,
      blocks: [
        field('Condition at Discharge', summary.conditionAtDischarge, 17.2, SURGICAL_LEFT),
        sectionTitle('MEDICATIONS AT DISCHARGE', 1.7, { color: COLORS.label, underline: false, size: 14, gap: 1.7 }),
        medicationTable(90),
        sectionTitle('DISEASE SPECIFIC DISCHARGE ADVICE', 8.8),
        field('Diet', summary.diet, 9, SURGICAL_LEFT),
        field('Wound Care', summary.woundCare, 17, SURGICAL_LEFT),
        field('Ambulation/Resumption of Activities', summary.activity, 17.6, SURGICAL_LEFT),
        field('Physiotherapy', summary.physiotherapy, 26.1, SURGICAL_LEFT),
        field('Review', summary.reviewInstructions, 17.3, SURGICAL_LEFT),
        emergencyCare(25.2),
        ruleBlock(6.8, 6.8),
        panel(
          [
            {
              left: { label: 'Prepared By:', value: input.preparedBy ?? '' },
              right: [{ label: 'Admitting Consultant:', value: header.consultant }],
            },
            { left: { label: 'Checked By:', value: input.checkedBy ?? '' }, right: [{ label: 'Signature:', value: '' }] },
          ],
          { left: SURGICAL_LEFT, right: 100.5 },
          16.5,
          FIELD_GAP,
          COLORS.ink,
        ),
      ],
    },
  ];

  /** Course in the Hospital has its section title for a label. */
  function unlabelled(value: string | null | undefined, slot: number): Block {
    const lines = valueLines(value ?? '', RIGHT - SURGICAL_LEFT, 0);
    const text = lines[0] || lines.length === 1 ? lines : lines.slice(1);
    return {
      slot,
      rows: text.map((line, index) => ({
        advance: index === text.length - 1 ? FIELD_GAP : LINE,
        depth: 1.4,
        draw: (baseline: number) => {
          textStyle();
          if (line) doc.text(line, SURGICAL_LEFT, baseline);
        },
      })),
    };
  }

  startPage();
  let continues = false;
  pages.forEach(({ top, blocks }, index) => {
    // After a page that ran over, carry on where it stopped rather than leave the rest blank.
    if (!continues) {
      if (index > 0) newPage();
      cursorY = top;
    }
    continues = printPage(blocks);
  });

  doc.save(`discharge-summary-${input.admissionNumber}.pdf`);
}
