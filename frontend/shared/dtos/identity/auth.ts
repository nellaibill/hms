/** Mirrors HMS.Modules.Identity.Contracts.LoginRequest. The hospital itself is identified
 * by the X-Hospital-Code header (see AuthApi.login), not a body field. Send `roleId` — the
 * role chosen under "Sign in as" (ADR-213); `loginType` is the older fixed value, still
 * accepted when `roleId` is absent. */
export interface LoginRequest {
  roleId?: string;
  loginType?: string;
  username: string;
  password: string;
}

/** Mirrors HMS.Modules.Identity.Contracts.SignInRoleResponse — one active role of the hospital,
 * as listed under the login page's "Sign in as" (ADR-213). */
export interface SignInRoleResponse {
  id: string;
  name: string;
  description?: string | null;
}

/** Mirrors HMS.Modules.Identity.Contracts.LoginUserResponse. */
export interface LoginUserResponse {
  id: string;
  username: string;
  firstName: string;
  lastName: string;
  email: string;
  roleId: string;
  roleName: string;
  /** Optional link to a Masters Consultant record, independent of role — used to lock the
   * Department/Consultant filters on clinical list screens (OPD, Admissions, etc.) to this
   * user's own consultant when their role is Consultant/Doctor. */
  consultantId?: string | null;
  loginType: string;
  profilePhotoUrl?: string | null;
  permissionKeys: string[];
  /** FeatureCatalog keys enabled for this tenant (Tenant Feature/Module Management) — UI/
   * nav-gating convenience only, a login-time snapshot. The backend never trusts this for
   * authorization; it always checks live tenant state instead. */
  featureKeys: string[];
  /** Sidebar menus turned off for this user's role, by path (ADR-128) — a login-time snapshot.
   * Optional because a session saved before this field existed won't have it. */
  hiddenMenus?: string[];
  /** ADR-232: the permission catalog version permissionKeys come from (PermissionClaims.
   * CurrentVersion). Optional because a session saved before it existed won't have it — the
   * app then reads its keys the old way, as the API does. */
  permissionsVersion?: number;
  mustChangePassword: boolean;
}

/** Mirrors HMS.Modules.Identity.Contracts.LoginResponse. */
export interface LoginResponse {
  /** Has no expiry — valid until the user signs out (ADR-131). */
  token: string;
  user: LoginUserResponse;
}

/** Mirrors HMS.Modules.Identity.Contracts.CurrentFeaturesResponse — the hospital's feature keys,
 * read live (ADR-145) so a feature a Platform Admin switches off disappears without a re-login. */
export interface CurrentFeaturesResponse {
  featureKeys: string[];
}

/** Mirrors HMS.Modules.Identity.Contracts.ChangePasswordRequest. */
export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}
