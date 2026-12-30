import { useAuth } from './AuthContext';
import { isLegacyAdmin } from './billingPermissions';

/**
 * Whether the signed-in user may see earlier days in Accounts and Finance: its reports, bill lists
 * and Patient Reports (ADR-280). Only a Super Admin and an Admin (the "admin" login type, or a role
 * named "Admin") may; every other role sees today only. The API holds them to today as well
 * (ClaimsPrincipalExtensions.CanViewPastDays); this keeps the pages' dates in step with it.
 */
export function useCanViewPastDays(): boolean {
  const { user } = useAuth();
  return Boolean(user && (user.role === 'superAdmin' || isLegacyAdmin(user)));
}
