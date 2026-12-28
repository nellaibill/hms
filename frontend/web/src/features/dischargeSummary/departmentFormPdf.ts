import type { jsPDF } from 'jspdf';
import type { PdfImage } from '@/lib/loadImageForPdf';

// What the printouts of the departments' own discharge summary forms (ADR-283, ADR-284) share.
// Measurements are in mm on A4 portrait.

export type Rgb = [number, number, number];

export const FORM_COLORS = {
  ink: [0, 0, 0],
  label: [2, 193, 255],
  border: [0, 176, 240],
  grid: [200, 200, 200],
  rowOdd: [222, 234, 246],
  rowEven: [219, 229, 241],
  draft: [185, 40, 40],
} satisfies Record<string, Rgb>;

export const PAGE_WIDTH = 210;
const BORDER = { left: 8.4, top: 8.4, right: 201.6, bottom: 288.5 };
/** Nothing is printed below this line. */
export const PAGE_LIMIT = 286.5;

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

export function printable(value: string | null | undefined): string {
  return (value ?? '')
    .replace(/\r\n?/g, '\n')
    .replace(UNPRINTABLE, (character) => PRINTABLE_FORMS[character] ?? (/\s/u.test(character) ? ' ' : '?'))
    .trim();
}

export function withUnit(value: number | null | undefined, unit: string): string {
  return value === null || value === undefined ? '' : `${value} ${unit}`;
}

/** A reading typed as text, with or without its unit: the unit is added only when it's missing. */
export function readingText(value: string | null | undefined, unit: string): string {
  const reading = value?.trim() ?? '';
  return /^[\d\s/.]+$/.test(reading) ? `${reading} ${unit}` : reading;
}

/** One line on the page. `advance` is the distance to the next row's baseline. */
export interface Row {
  advance: number;
  /** How far below its baseline the row reaches, to know whether it still fits on the page. */
  depth: number;
  draw: (baseline: number) => void;
  /** Never the last thing on a page: a heading, or a label whose text starts on the next line. */
  keepWithNext?: boolean;
  /** An empty line between paragraphs. */
  isSpace?: boolean;
  /** Printed again first when this row starts a new page — a table's head. */
  repeatHead?: Row;
}

/** A field, heading or panel. `slot` is the room the template gives it, up to the next one. */
export interface Block {
  slot: number;
  rows: Row[];
}

export const heightOf = (block: Block) => block.rows.reduce((total, row) => total + row.advance, 0);

/** How far down the page a row reaches, along with the rows it must not be parted from. */
export function reachOf(rows: Row[], index: number): number {
  let reach = 0;
  let offset = 0;
  for (let i = index; i < rows.length; i++) {
    reach = Math.max(reach, offset + rows[i].depth);
    if (!rows[i].keepWithNext) break;
    offset += rows[i].advance;
  }
  return reach;
}

/** Wraps one paragraph in the current font; the first line can be narrower, to run on after a label. */
export function wrapText(doc: jsPDF, paragraph: string, firstWidth: number, width: number): string[] {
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

export function placeImage(doc: jsPDF, image: PdfImage, box: { x: number; y: number; width: number; height: number }, alias: string) {
  const scale = Math.min(box.width / image.width, box.height / image.height);
  const width = image.width * scale;
  const height = image.height * scale;
  doc.addImage(image.dataUrl, 'PNG', box.x + (box.width - width) / 2, box.y + (box.height - height) / 2, width, height, alias, 'FAST');
}

/** The forms' headings, in the middle of the page. */
export function centredTitle(doc: jsPDF, text: string, baseline: number, size: number, options: { color?: Rgb; underline?: boolean } = {}) {
  const { color = FORM_COLORS.ink, underline = true } = options;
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

/** The dashed border, and below it a mark on anything not finalized yet. */
export function drawPageFrame(doc: jsPDF, status: string) {
  doc.setDrawColor(...FORM_COLORS.border);
  doc.setLineWidth(0.25);
  doc.setLineDashPattern([0.3, 0.5], 0);
  doc.rect(BORDER.left, BORDER.top, BORDER.right - BORDER.left, BORDER.bottom - BORDER.top, 'S');
  doc.setLineDashPattern([], 0);

  if (status !== 'Finalized') {
    doc.setFont('helvetica', 'bold');
    doc.setFontSize(8);
    doc.setTextColor(...FORM_COLORS.draft);
    doc.text(`${status.toUpperCase()} — NOT FINALIZED`, PAGE_WIDTH / 2, 292.8, { align: 'center' });
  }
}

/** The boxed logo at the top of the first page — the hospital's name when there is no logo — and
 * the form's title below it. */
export function drawLetterhead(doc: jsPDF, logo: PdfImage | null, hospitalName: string, title: string) {
  const box = { x: 37.3, y: 9.2, width: 139.6, height: 35.2 };
  doc.setFillColor(255, 255, 255);
  doc.setDrawColor(...FORM_COLORS.ink);
  doc.setLineWidth(0.35);
  doc.rect(box.x, box.y, box.width, box.height, 'FD');
  if (logo) {
    placeImage(doc, logo, { x: box.x + 3, y: box.y + 2, width: box.width - 6, height: box.height - 4 }, 'letterhead-logo');
  } else {
    centredTitle(doc, printable(hospitalName), box.y + box.height / 2 + 2, 20, { underline: false });
  }
  centredTitle(doc, title, 50.8, 16);
}

export interface TableColumn {
  head: string;
  width: number;
  /** Everything is centred like on the forms, except where text reads better from the left. */
  align?: 'left';
}

interface TableRowOptions {
  minimumHeight: number;
  head?: boolean;
  headSize?: number;
  headWeight?: 'bold' | 'normal';
  fill?: Rgb;
  grid?: Rgb;
  repeatHead?: Row;
}

/** One row of a table starting at `left`. Its baseline is the row's upper edge. */
export function tableRow(doc: jsPDF, columns: TableColumn[], left: number, cells: string[], options: TableRowOptions): Row {
  const { head = false, headSize = 13, headWeight = 'bold', grid = FORM_COLORS.grid } = options;
  const style = () => {
    doc.setFont('times', head ? headWeight : 'normal');
    doc.setFontSize(head ? headSize : 11);
    doc.setTextColor(...FORM_COLORS.ink);
  };
  style();
  const wrapped = cells.map((cell, index) => {
    const width = columns[index].width - 2.4;
    return printable(cell)
      .split('\n')
      .flatMap((line) => wrapText(doc, line, width, width));
  });
  const pitch = head ? (headSize * 5.6) / 13 : 4.6;
  const height = Math.max(options.minimumHeight, Math.max(...wrapped.map((lines) => lines.length)) * pitch + 3.4);
  return {
    advance: height,
    depth: height,
    repeatHead: options.repeatHead,
    draw: (top) => {
      let x = left;
      if (options.fill) {
        doc.setFillColor(...options.fill);
        const tableWidth = columns.reduce((total, column) => total + column.width, 0);
        doc.rect(x, top, tableWidth, height, 'F');
      }
      doc.setDrawColor(...grid);
      doc.setLineWidth(0.2);
      style();
      columns.forEach((column, index) => {
        doc.rect(x, top, column.width, height, 'S');
        const lines = wrapped[index];
        const first = top + (height - (lines.length - 1) * pitch) / 2 + (head ? 1.6 : 1.4);
        const centred = head || column.align !== 'left';
        lines.forEach((line, lineIndex) => {
          if (line) doc.text(line, centred ? x + column.width / 2 : x + 1.6, first + lineIndex * pitch, centred ? { align: 'center' } : undefined);
        });
        x += column.width;
      });
    },
  };
}
