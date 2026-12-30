export type Role =
  | 'superAdmin'
  | 'admin'
  | 'receptionist'
  | 'doctor'
  | 'nurse'
  | 'labTechnician'
  | 'radiologist'
  | 'pharmacist'
  | 'hr'
  | 'accounts'
  /** A role that matches none of the above, e.g. "OP Staff" (ADR-213) — signs in with no
   * role-specific extras, only what the role's permissions allow. */
  | 'staff';

export interface RoleDefinition {
  id: Exclude<Role, 'staff'>;
  label: string;
  description: string;
}

/** The signed-in principal, derived from HMS.Modules.Identity.Contracts.LoginUserResponse. */
export interface AuthUser {
  id: string;
  name: string;
  /** The login type the server worked out from the role chosen at sign-in (ADR-213). */
  role: Role;
  username: string;
  email: string;
  /** The freeform Role name from the Roles module (e.g. "Doctor / Consultant") — display only. */
  roleName: string;
  /** Permission keys (e.g. "patient-management.create") attached to the user's role — same
   * set the backend checks via [RequirePermission(...)]. UI-only hinting: the backend is the
   * real enforcement boundary, this just avoids showing actions the user can't complete. */
  permissionKeys: string[];
  /** FeatureCatalog keys enabled for this tenant (Tenant Feature/Module Management) — which
   * schema-level modules the hospital has at all, independent of this user's own permissions.
   * UI-only hinting like permissionKeys: the backend's FeatureAuthorizationHandler checks
   * live tenant state, never this snapshot. */
  featureKeys: string[];
  /** Sidebar menus turned off for this user's role, by path (e.g. "/clinical/ipd") — ADR-128.
   * The sidebar leaves them out and HiddenMenuGuard blocks their pages. UI-only, like
   * permissionKeys; optional because a session stored before ADR-128 doesn't carry it. */
  hiddenMenus?: string[];
  /** ADR-232: the permission catalog version of permissionKeys; missing for a session signed in
   * before the billing permissions were split (see effectivePermissionKeys). */
  permissionsVersion?: number;
  /** True when this user's current password was set by someone else (admin reset, or the
   * initial password chosen during hospital registration) — mirrors
   * HMS.Modules.Identity.Contracts.LoginUserResponse.MustChangePassword. ProtectedRoute's
   * redirect to /change-password is switched off (ADR-214), so today nothing acts on it. */
  mustChangePassword: boolean;
  /** Optional link to a Masters Consultant record, independent of role — mirrors
   * HMS.Modules.Identity.Contracts.LoginUserResponse.ConsultantId. Prefer
   * AuthContextValue.scopedConsultantId over reading this directly: that one already
   * combines it with roleName the same way the backend's GetScopedConsultantId does. */
  consultantId?: string | null;
}
