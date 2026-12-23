/**
 * OP Report's table scrolls inside its own box (ADR-269): about a screen high, so it fills the
 * screen under the report's heading and leaves room for the paging and the totals bar below it.
 * The column headings are pinned at the top of the box.
 */
export const REPORT_SCROLL_BOX_CLASS = 'max-h-[calc(100vh-16rem)] overflow-y-auto';
