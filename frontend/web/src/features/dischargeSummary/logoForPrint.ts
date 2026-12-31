import type { PdfImage } from '@/lib/loadImageForPdf';

/** How far a pixel may be from the logo's corner colour (0–255) and still be its background. */
const BACKGROUND_TOLERANCE = 24;

export interface PrintLogo {
  /** The logo on a clear background, for the letterhead box. */
  logo: PdfImage;
  /** Just its emblem, for the watermark — the whole logo when no separate emblem is found. */
  emblem: PdfImage;
}

function toPdfImage(canvas: HTMLCanvasElement): PdfImage {
  return { dataUrl: canvas.toDataURL('image/png'), width: canvas.width, height: canvas.height };
}

function drawToCanvas(image: PdfImage): Promise<HTMLCanvasElement> {
  return new Promise((resolve, reject) => {
    const element = new Image();
    element.onload = () => {
      const canvas = document.createElement('canvas');
      canvas.width = image.width;
      canvas.height = image.height;
      canvas.getContext('2d', { willReadFrequently: true })?.drawImage(element, 0, 0);
      resolve(canvas);
    };
    element.onerror = () => reject(new Error('Logo failed to decode'));
    element.src = image.dataUrl;
  });
}

/** Clears a solid background (the colour of the top-left corner), so a logo saved on grey or
 * white doesn't print as a coloured block. Leaves a logo that is already transparent alone. */
function clearBackground(pixels: ImageData): void {
  const { data } = pixels;
  const [red, green, blue, alpha] = data;
  if (alpha < 255) return;
  for (let i = 0; i < data.length; i += 4) {
    const distance = Math.max(Math.abs(data[i] - red), Math.abs(data[i + 1] - green), Math.abs(data[i + 2] - blue));
    if (distance <= BACKGROUND_TOLERANCE) data[i + 3] = 0;
  }
}

/** The left-hand emblem of a "symbol + hospital name" logo: the artwork before the first clear
 * column gap, when that artwork is roughly as wide as it is tall. */
function findEmblem({ data, width, height }: ImageData): { x: number; width: number } | null {
  if (width < height * 2) return null;
  const minimumGap = Math.max(4, Math.round(width * 0.012));
  let start = -1;
  let lastInk = -1;
  for (let x = 0; x < width; x++) {
    let hasInk = false;
    for (let y = 0; y < height && !hasInk; y++) hasInk = data[(y * width + x) * 4 + 3] > 16;
    if (hasInk) {
      if (start < 0) start = x;
      lastInk = x;
    } else if (start >= 0 && x - lastInk >= minimumGap) {
      const emblemWidth = lastInk - start + 1;
      return emblemWidth >= height * 0.4 && emblemWidth <= height * 1.6 ? { x: start, width: emblemWidth } : null;
    }
  }
  return null;
}

/** Prepares the hospital's logo for the Orthopaedic form's letterhead box and watermark. Any
 * failure falls back to the logo as it is. */
export async function prepareLogoForPrint(image: PdfImage): Promise<PrintLogo> {
  try {
    const canvas = await drawToCanvas(image);
    const context = canvas.getContext('2d');
    if (!context) return { logo: image, emblem: image };
    const pixels = context.getImageData(0, 0, canvas.width, canvas.height);
    clearBackground(pixels);
    context.putImageData(pixels, 0, 0);
    const logo = toPdfImage(canvas);

    const emblem = findEmblem(pixels);
    if (!emblem) return { logo, emblem: logo };
    const cropped = document.createElement('canvas');
    cropped.width = emblem.width;
    cropped.height = canvas.height;
    cropped.getContext('2d')?.drawImage(canvas, -emblem.x, 0);
    return { logo, emblem: toPdfImage(cropped) };
  } catch {
    return { logo: image, emblem: image };
  }
}
