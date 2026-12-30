import type { CSSProperties } from 'react';
import { RUPEE_FONT_FAMILY } from '@/lib/rupeeFont';

/**
 * The font for printed reports — OP Report, Profit Report, Collection Summary, Day-wise Profit
 * and Patient Reports. The bills' sans-serif (InvoicePrintTemplate) with lining, tabular
 * figures: every digit has the same height and width, so ₹5,610 sits on one line and amount
 * columns line up digit for digit. Georgia, used before, has old-style figures only (3, 4, 5, 7
 * and 9 drop below the line, 0, 1 and 2 are short), which made amounts look uneven, and it has
 * no lining figures to switch on.
 */
export const REPORT_PRINT_STYLE: CSSProperties = {
  fontFamily: `Arial, Helvetica, ${RUPEE_FONT_FAMILY}, sans-serif`,
  fontVariantNumeric: 'lining-nums tabular-nums',
};
