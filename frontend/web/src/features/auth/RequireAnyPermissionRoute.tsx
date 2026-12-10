import { Outlet } from 'react-router-dom';
import { ShieldAlert } from 'lucide-react';
import { useAuth } from './AuthContext';

interface RequireAnyPermissionRouteProps {
  permissions: readonly string[];
}

/**
 * RequirePermissionRoute's any-of form: the route opens when the signed-in user holds at least
 * one of the keys. ADR-236 uses it where a page is reached either by its old permission or by a
 * Settings switch (Settings itself, Hospital Reference Data). Frontend-only hinting: the
 * backend's own checks remain the real boundary.
 */
export function RequireAnyPermissionRoute({ permissions }: RequireAnyPermissionRouteProps) {
  const { hasPermission } = useAuth();

  if (!permissions.some((permission) => hasPermission(permission))) {
    return (
      <div className="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center">
        <ShieldAlert className="h-8 w-8 text-destructive" />
        <p className="font-medium text-foreground">You don't have permission to access this.</p>
        <p className="text-sm text-muted-foreground">Contact an administrator if you believe this is a mistake.</p>
      </div>
    );
  }

  return <Outlet />;
}
