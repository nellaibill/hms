import { useEffect, useRef, useState } from 'react';
import { useAuth } from '@/features/auth/AuthContext';
import { earliestReportDate, useCanViewPastDays } from '@/features/auth/useCanViewPastDays';
import { defaultReportDateRange, limitDateRange } from '@/lib/reportDateRange';
import { onAccountsRefresh } from './accountsRefresh';
import { normalizeBillingTypes, REPORT_BILLING_TYPES, type ProfitReportFilterState, type ReportBillingType } from './profitReport';
import type { ReportDateRange } from './types';

const STORAGE_PREFIX = 'hms-report-filters';

/** How long typing (Search box, a date being keyed in) has to pause before the report recomputes
 * — same delay useDebouncedValue defaults to. A native date input reports a complete-but-wrong
 * value after every keystroke of the year ("0002-…", "0020-…"), so applying each one would
 * briefly recompute the report over the hospital's entire history. */
const TYPING_APPLY_DELAY_MS = 300;

export interface ReportFilterValues {
  range: ReportDateRange;
  filters: ProfitReportFilterState;
}

function defaultReportFilterValues(): ReportFilterValues {
  return { range: defaultReportDateRange(), filters: {} };
}

function isSameRange(a: ReportDateRange, b: ReportDateRange): boolean {
  return a.from === b.from && a.to === b.to;
}

function readStoredFilters(storageKey: string, earliest: string | undefined): ReportFilterValues | null {
  try {
    const raw = sessionStorage.getItem(storageKey);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as { range?: Partial<ReportDateRange>; filters?: Record<string, unknown> };
    const stored =
      typeof parsed.range?.from === 'string' && typeof parsed.range.to === 'string'
        ? { from: parsed.range.from, to: parsed.range.to }
        : defaultReportDateRange();
    const range = isSameRange(stored, limitDateRange(stored, earliest)) ? stored : defaultReportDateRange();
    const text = (key: keyof ProfitReportFilterState) => {
      const value = parsed.filters?.[key];
      return typeof value === 'string' && value ? value : undefined;
    };
    // A list since ADR-194; a tab still holding the old single `billingType` keeps that one type.
    const storedTypes = parsed.filters?.billingTypes ?? parsed.filters?.billingType;
    const billingTypes = (Array.isArray(storedTypes) ? storedTypes : [storedTypes]).filter((value): value is ReportBillingType =>
      REPORT_BILLING_TYPES.includes(value as ReportBillingType),
    );
    return {
      range,
      filters: {
        billingTypes: normalizeBillingTypes(billingTypes),
        departmentId: text('departmentId'),
        consultantId: text('consultantId'),
        serviceLabel: text('serviceLabel'),
        search: text('search'),
      },
    };
  } catch {
    // Unreadable or blocked storage — fall back to the defaults, same as a first visit.
    return null;
  }
}

function writeStoredFilters(storageKey: string, values: ReportFilterValues) {
  try {
    // A range still at the default is left out rather than stored as two fixed dates, so a tab
    // kept open overnight comes back to the new day's default range, not yesterday's.
    const range = isSameRange(values.range, defaultReportDateRange()) ? undefined : values.range;
    sessionStorage.setItem(storageKey, JSON.stringify({ range, filters: values.filters }));
  } catch {
    // Best-effort only — worst case the filters just don't survive leaving the page.
  }
}

function clearStoredFilters(storageKey: string) {
  try {
    sessionStorage.removeItem(storageKey);
  } catch {
    // Best-effort only — see writeStoredFilters.
  }
}

/**
 * Filter state for one Finance report's ReportFilterBar — live, not a draft committed by a
 * Search click: `range`/`filters` are what the bar's inputs show, `appliedRange`/`appliedFilters`
 * are what the report computes from. A dropdown choice or Reset applies immediately; typing
 * applies once it pauses (see TYPING_APPLY_DELAY_MS), which is the only reason the two pairs
 * are ever briefly different.
 *
 * The inputs' values are also kept in sessionStorage under `reportKey`, so switching to another
 * Accounts & Finance tab and back (each tab is its own route, so the page unmounts) restores them
 * instead of silently returning to the defaults. Keyed per signed-in user as well: sessionStorage
 * outlives a logout, and one user's department/consultant ids or search text mean nothing — or
 * shouldn't be shown — to the next person signing in on the same browser tab. Reset clears the
 * stored copy along with the fields.
 *
 * `onApply` runs each time the applied values change — pages use it to return to page 1.
 *
 * Refresh in the Accounts tab bar (ADR-267) brings dates still at the default From/To up to
 * today's, so a report left open overnight doesn't keep showing yesterday's. Dates picked by hand
 * stay as they are.
 *
 * Only an Admin or a Super Admin sees days before yesterday (ADR-281). For every other role a picked
 * date is kept to yesterday or today, and a stored range outside them gives way to the default.
 */
export function useReportFilters(reportKey: string, onApply?: () => void) {
  const { user } = useAuth();
  const canViewPastDays = useCanViewPastDays();
  const storageKey = `${STORAGE_PREFIX}:${user?.id ?? 'anonymous'}:${reportKey}`;

  const [values, setValues] = useState<ReportFilterValues>(() => readStoredFilters(storageKey, earliestReportDate(canViewPastDays)) ?? defaultReportFilterValues());
  const [applied, setApplied] = useState(values);
  const pendingApply = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  // Same test writeStoredFilters uses: a range equal to the default when it was set is the default.
  const datesAreDefault = useRef(isSameRange(values.range, defaultReportDateRange()));
  const moveDefaultDatesToToday = useRef<() => void>(() => {});

  useEffect(() => () => clearTimeout(pendingApply.current), []);

  function commit(next: ReportFilterValues, delayMs: number) {
    setValues(next);
    clearTimeout(pendingApply.current);
    const apply = () => {
      setApplied(next);
      onApply?.();
    };
    if (delayMs > 0) pendingApply.current = setTimeout(apply, delayMs);
    else apply();
  }

  moveDefaultDatesToToday.current = () => {
    const today = defaultReportDateRange();
    // Worked out now, not at the last render, which on a page left open can be days ago.
    const outOfReach = !isSameRange(values.range, limitDateRange(values.range, earliestReportDate(canViewPastDays)));
    if ((!datesAreDefault.current && !outOfReach) || isSameRange(values.range, today)) return;
    const next = { ...values, range: today };
    writeStoredFilters(storageKey, next);
    commit(next, 0);
  };

  useEffect(() => onAccountsRefresh(() => moveDefaultDatesToToday.current()), []);

  function setRange(picked: ReportDateRange) {
    const range = limitDateRange(picked, earliestReportDate(canViewPastDays));
    datesAreDefault.current = isSameRange(range, defaultReportDateRange());
    const next = { ...values, range };
    writeStoredFilters(storageKey, next);
    commit(next, TYPING_APPLY_DELAY_MS);
  }

  function setFilters(filters: ProfitReportFilterState) {
    const next = { ...values, filters };
    writeStoredFilters(storageKey, next);
    commit(next, filters.search === values.filters.search ? 0 : TYPING_APPLY_DELAY_MS);
  }

  function reset() {
    datesAreDefault.current = true;
    clearStoredFilters(storageKey);
    commit(defaultReportFilterValues(), 0);
  }

  return {
    range: values.range,
    filters: values.filters,
    appliedRange: applied.range,
    appliedFilters: applied.filters,
    setRange,
    setFilters,
    reset,
  };
}
