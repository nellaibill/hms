import { Outlet, useParams } from 'react-router-dom';
import { getMasterConfig } from '@/features/masters';
import { useAuth } from './AuthContext';
import { RequirePermissionRoute } from './RequirePermissionRoute';
import { referenceDataSwitchFor } from './superAdminSwitches';

/**
 * ADR-237: a master's list and form open for the Super Admin and a role with
 * identity-administration.view (as before), or a role holding that card's switch.
 */
export function RequireMasterEntityAccess() {
  const { entityKey } = useParams();
  const { user, hasPermission } = useAuth();
  if (user?.role === 'superAdmin' || hasPermission('identity-administration.view')) return <Outlet />;
  const config = getMasterConfig(entityKey);
  const switchKey = config ? referenceDataSwitchFor(config.key, config.section) : undefined;
  return <RequirePermissionRoute permission={switchKey ?? 'identity-administration.view'} />;
}
