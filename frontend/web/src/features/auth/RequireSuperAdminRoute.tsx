import { ShieldAlert } from 'lucide-react';
import { Outlet } from 'react-router-dom';
import { useAuth } from './AuthContext';
import { roleDefinitions } from './roleDefinitions';
import type { Role } from './types';

interface RequireSuperAdminRouteProps {
  /** Other sign-ins (login types) that may open the page too — the Receptionist for the Price
   * List (ADR-174), which then hides what only the Super Admin may see. */
  alsoAllow?: readonly Role[];
}

/**
 * Route gate for pages only the hospital's Super Admin may open: Settings and everything under
 * it, and the Activity Log (ADR-150), and the Price List, which shows profit (ADR-157) — and,
 * where a page allows it, another sign-in too (the Receptionist on the Price List, ADR-174). Checks the sign-in itself (role 'superAdmin'),
 * not a permission, so a doctor or receptionist role that was given Settings permissions for
 * another reason still can't reach them. The same Access Denied message as
 * RequirePermissionRoute, so a direct URL visit is clearly refused rather than looking broken.
 */
export function RequireSuperAdminRoute({ alsoAllow = [] }: RequireSuperAdminRouteProps = {}) {
  const { user } = useAuth();

  if (user?.role !== 'superAdmin' && !(user && alsoAllow.includes(user.role))) {
    const allowed = ['superAdmin', ...alsoAllow].map((role) => roleDefinitions.find((definition) => definition.id === role)?.label ?? role).join(' or ');
    return (
      <div className="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center">
        <ShieldAlert className="h-8 w-8 text-destructive" />
        <p className="font-medium text-foreground">Only a {allowed} can open this page.</p>
        <p className="text-sm text-muted-foreground">Sign in as the hospital's {allowed} to open it.</p>
      </div>
    );
  }

  return <Outlet />;
}
