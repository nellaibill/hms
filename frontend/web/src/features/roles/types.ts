export type RoleStatus = 'Active' | 'Inactive';

export const PERMISSION_ACTIONS = ['view', 'create', 'edit', 'delete'] as const;
export type PermissionAction = (typeof PERMISSION_ACTIONS)[number];

export const PERMISSION_ACTION_LABELS: Record<PermissionAction, string> = {
  view: 'View',
  create: 'Create',
  edit: 'Edit',
  delete: 'Delete',
};

export interface RoleModule {
  id: string;
  label: string;
  /** The actions this module has in the permission catalog; every one of PERMISSION_ACTIONS
   * when not set. The matrix shows a dash for the others. */
  actions?: readonly PermissionAction[];
  /** A short line under the label: what the module's switches unlock. */
  hint?: string;
}

export interface Role {
  id: string;
  name: string;
  description: string;
  status: RoleStatus;
  /** Every permission key the role holds (ADR-234) — kept whole, so a key the page doesn't
   * show is saved back unchanged rather than dropped. */
  permissionKeys: string[];
  /** Sidebar menus turned off for this role, by path (ADR-128). */
  hiddenMenus: string[];
  createdAt: string;
  updatedAt: string;
}

export interface RoleFormValues {
  name: string;
  description: string;
  status: RoleStatus;
  permissionKeys: string[];
  /** Sidebar menus (ADR-128) and Accounts tabs (ADR-233) turned off for this role. */
  hiddenMenus: string[];
}

export interface RoleListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  status?: RoleStatus;
}
