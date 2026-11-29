import { useBrandingQuery } from '../hooks/useBrandingQuery';
import { printPageCss, resolvePrintPageSetup } from '../printPageSetup';
import type { PaperSize, PrintDocument } from '../types';

/**
 * Applies the hospital's print settings (Theme & Branding → Print) as an `@page` rule.
 * AppLayout renders one with no `document`, so every printout gets the default page. A
 * printout with its own setting renders another one with its `document` key. That one comes
 * later in the page, so it wins, the same way the pharmacy counter bill's own `@page` does.
 * `fallbackPaperSize` is the paper the document prints on when Print gives it no size of its own.
 */
export function PrintPageStyle({ document, fallbackPaperSize }: { document?: PrintDocument; fallbackPaperSize?: PaperSize }) {
  const { data } = useBrandingQuery();
  return <style>{printPageCss(resolvePrintPageSetup(data?.printSettings, document, fallbackPaperSize))}</style>;
}
