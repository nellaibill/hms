import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from '@/features/auth/AuthContext';
import { hiddenHrCardFor } from './hrHubCards';

/** ADR-241: an HR page whose card is turned off for the role goes back to the HR hub. */
export function RequireHrCardRoute() {
  const { user } = useAuth();
  const { pathname } = useLocation();
  if (user?.role !== 'superAdmin' && hiddenHrCardFor(pathname, user?.hiddenMenus ?? [])) return <Navigate to="/admin/hr" replace />;
  return <Outlet />;
}
