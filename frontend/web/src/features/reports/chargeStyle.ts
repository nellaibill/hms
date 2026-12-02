/**
 * Every report shows what was charged in blue (ADR-168): the Charge column, the Total Charge card,
 * Profit Report's Amount tile and Collection Summary's Total. A fixed blue, not a theme token, so
 * it reads the same under every hospital's theme. Screen only: printouts stay black.
 */
export const CHARGE_TEXT_CLASS = 'text-blue-600 dark:text-blue-400';
