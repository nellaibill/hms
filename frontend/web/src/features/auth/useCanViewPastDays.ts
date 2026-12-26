import { addDaysToDate, hospitalToday } from '@/lib/hospitalTime';
import { useAuth } from './AuthContext';
import { isLegacyAdmin } from './billingPermissions';

/**
 * Whether the signed-in user may see earlier days in Accounts and Finance: its reports, bill lists
 * and Patient Reports (ADR-280). Only a Super Admin and an Admin (the "admin" login type, or a role
 * named "Admin") may; every other role sees yesterday and today only (ADR-281). The API holds them
 * to it as well (ClaimsPrincipalExtensions.CanViewPastDays); this keeps the pages' dates in step.
 */
export function useCanViewPastDays(): boolean {
  const { user } = useAuth();
  return Boolean(user && (user.role === 'superAdmin' || isLegacyAdmin(user)));
}

/** The first date such a user may pick there: yesterday (hospital date) as of now, or undefined for
 * an Admin or a Super Admin, who may pick any (ADR-281). */
export function earliestReportDate(canViewPastDays: boolean): string | undefined {
  return canViewPastDays ? undefined : addDaysToDate(hospitalToday(), -1);
}

/** earliestReportDate for the signed-in user, as of this render. */
export function useEarliestReportDate(): string | undefined {
  return earliestReportDate(useCanViewPastDays());
}
