import type { BillingType } from '@/features/billing/types';
import { SUPER_ADMIN_SWITCH_KEYS } from './superAdminSwitches';
import type { AuthUser } from './types';

/**
 * ADR-232: Billing's permissions beyond view/create/edit/delete, switched per role on the Roles
 * page's Billing section. Mirrors HMS.Modules.Billing.Endpoints.BillingPermissions and Identity's
 * PermissionSeedData.
 */
export const BILLING_PERMISSIONS = {
  view: 'finance-billing.view',
  create: 'finance-billing.create',
  recordPayment: 'finance-billing.edit',
  voidInvoice: 'finance-billing.delete',
  approveDiscounts: 'finance-billing.discount-approve',
  edit: 'finance-billing.bill-edit',
  editAnyDay: 'finance-billing.bill-edit-any-day',
  cancel: 'finance-billing.bill-cancel',
  cancelAnyDay: 'finance-billing.bill-cancel-any-day',
  approveCancellations: 'finance-billing.cancel-approve',
} as const;

/** The permission a counter line of each service needs. */
export const BILLING_TYPE_PERMISSIONS: Record<BillingType, string> = {
  Consultation: 'finance-billing.bill-consultation',
  File: 'finance-billing.bill-file',
  Radiology: 'finance-billing.bill-radiology',
  Laboratory: 'finance-billing.bill-laboratory',
  Procedure: 'finance-billing.bill-procedure',
  Injection: 'finance-billing.bill-injection',
};

/** Every key added by ADR-232 — a Super Admin always holds them, as the API reads it. */
const BILLING_DETAIL_KEYS: readonly string[] = [
  ...Object.values(BILLING_TYPE_PERMISSIONS),
  BILLING_PERMISSIONS.edit,
  BILLING_PERMISSIONS.editAnyDay,
  BILLING_PERMISSIONS.cancel,
  BILLING_PERMISSIONS.cancelAnyDay,
  BILLING_PERMISSIONS.approveCancellations,
];

/** What finance-billing.create allowed before the split: every service, and today's edit and cancel. */
const LEGACY_CREATE_KEYS: readonly string[] = [...Object.values(BILLING_TYPE_PERMISSIONS), BILLING_PERMISSIONS.edit, BILLING_PERMISSIONS.cancel];

/** ADR-228's Admin: the "admin" login type, or a role literally named "Admin". */
export function isLegacyAdmin(user: Pick<AuthUser, 'role' | 'roleName'>): boolean {
  return user.role === 'admin' || user.roleName.trim().toLowerCase() === 'admin';
}

/**
 * The permission keys the signed-in user holds, as the API reads them (BillingClaims.
 * HasBillingPermission). A Super Admin holds every Billing detail key, Approve discounts and every
 * ADR-236 switch (Settings pages, Activity Log, See profit). A session signed in before
 * ADR-232 (no permissionsVersion — sessions never expire, ADR-131) holds what its old keys
 * allowed: with finance-billing.create every service plus today's Edit Bill and Cancel Bill, and
 * as an Admin any day's edit and cancel.
 */
export function effectivePermissionKeys(user: Pick<AuthUser, 'role' | 'roleName' | 'permissionKeys' | 'permissionsVersion'>): Set<string> {
  const keys = new Set(user.permissionKeys);
  if (user.role === 'superAdmin') {
    BILLING_DETAIL_KEYS.forEach((key) => keys.add(key));
    keys.add(BILLING_PERMISSIONS.approveDiscounts);
    SUPER_ADMIN_SWITCH_KEYS.forEach((key) => keys.add(key));
  } else if (!user.permissionsVersion) {
    if (keys.has(BILLING_PERMISSIONS.create)) LEGACY_CREATE_KEYS.forEach((key) => keys.add(key));
    if (isLegacyAdmin(user)) {
      keys.add(BILLING_PERMISSIONS.editAnyDay);
      keys.add(BILLING_PERMISSIONS.cancelAnyDay);
    }
  }
  return keys;
}
