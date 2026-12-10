import { ShieldAlert } from 'lucide-react';
import { Outlet } from 'react-router-dom';
import { useAuth } from './AuthContext';

/**
 * Route gate for pages only the hospital's Super Admin may open: Roles & Permissions and Users
 * (ADR-236 — the other Settings pages, the Activity Log and profit have their own Roles page
 * switches now). Checks the sign-in itself (role 'superAdmin'), not a permission, so a role that
 * was given identity-administration permissions for another reason still can't reach them. The same Access Denied message as
 * RequirePermissionRoute, so a direct URL visit is clearly refused rather than looking broken.
 */
export function RequireSuperAdminRoute() {
  const { user } = useAuth();

  if (user?.role !== 'superAdmin') {
    return (
      <div className="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center">
        <ShieldAlert className="h-8 w-8 text-destructive" />
        <p className="font-medium text-foreground">Only a Super Admin can open this page.</p>
        <p className="text-sm text-muted-foreground">Sign in as the hospital's Super Admin to open it.</p>
      </div>
    );
  }

  return <Outlet />;
}
