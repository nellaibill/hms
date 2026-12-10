/**
 * ADR-236: what used to be the Super Admin's sign-in alone, each now a switch on the Roles page.
 * Mirrors Identity's PermissionSeedData. A Super Admin's sign-in holds all of them
 * (effectivePermissionKeys), also in a session signed in before they existed. Roles & Permissions
 * and Users stay the Super Admin's alone, with no switch.
 */
export const SETTINGS_SWITCHES = {
  referenceData: 'identity-administration.reference-data',
  branding: 'identity-administration.branding',
  reportsVisibility: 'identity-administration.reports-visibility',
  patientFields: 'identity-administration.patient-fields',
  billingApprovals: 'identity-administration.billing-approvals',
  backup: 'identity-administration.backup',
} as const;

/** Opens the Activity Log. */
export const ACTIVITY_LOG_SWITCH = 'identity-administration.activity-log';

/** Shows profit and margins: the profit Accounts tabs, Today's Profit, and the pricing screens'
 * profit columns (was ADR-157's Super Admin only). */
export const VIEW_PROFIT_SWITCH = 'finance-billing.view-profit';

/** Every Settings page's switch — any one of them opens Settings. */
export const ALL_SETTINGS_SWITCHES: readonly string[] = Object.values(SETTINGS_SWITCHES);

/** Every ADR-236 key, which a Super Admin's sign-in always holds. */
export const SUPER_ADMIN_SWITCH_KEYS: readonly string[] = [...ALL_SETTINGS_SWITCHES, ACTIVITY_LOG_SWITCH, VIEW_PROFIT_SWITCH];
