import type { RoleModule } from './types';

/**
 * The permission-catalog modules (PermissionSeedData) by name — what the Menus list says a menu
 * needs ("Not shown: no Pharmacy view permission"). The Roles page's switches themselves come
 * from permissionCatalog.ts (ADR-234), which lists every key.
 */
export const ROLE_MODULES: RoleModule[] = [
  { id: 'patient-management', label: 'Patient Management' },
  { id: 'clinical-care', label: 'Clinical Care' },
  { id: 'diagnostics', label: 'Diagnostics and Ancillary' },
  { id: 'laboratory', label: 'Laboratory Workflow' },
  { id: 'pharmacy', label: 'Pharmacy' },
  { id: 'support-services', label: 'Support Services' },
  { id: 'finance-billing', label: 'Billing' },
  { id: 'records-compliance', label: 'Records and Compliance' },
  { id: 'workforce-admin', label: 'Workforce and Administration' },
  { id: 'engagement', label: 'Engagement' },
  { id: 'reports-analytics', label: 'Reports and Analytics' },
  { id: 'identity-administration', label: 'Roles, Users and Settings' },
];

export { countGrantedPermissions } from './permissionCatalog';
