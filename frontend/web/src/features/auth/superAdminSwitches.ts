/**
 * ADR-236: what used to be the Super Admin's sign-in alone, each now a switch on the Roles page.
 * Mirrors Identity's PermissionSeedData. A Super Admin's sign-in holds all of them
 * (effectivePermissionKeys), also in a session signed in before they existed. Roles & Permissions
 * and Users stay the Super Admin's alone, with no switch.
 */
export const SETTINGS_SWITCHES = {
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

/**
 * ADR-240: Hospital Reference Data, one switch per card on the Hospital and HR tabs (by the hub's
 * card key), and one for each of the Pharmacy & Inventory and Finance tabs.
 */
export const REFERENCE_DATA_SWITCHES = {
  department: 'identity-administration.ref-departments',
  consultant: 'identity-administration.ref-consultants',
  appointmentType: 'identity-administration.ref-appointment-types',
  consultationType: 'identity-administration.ref-consultation-types',
  diagnosis: 'identity-administration.ref-diagnoses',
  'price-list': 'identity-administration.ref-price-list',
  'diagnostic-categories': 'identity-administration.ref-diagnostic-categories',
  'diagnostic-external-labs': 'identity-administration.ref-external-labs',
  employees: 'identity-administration.ref-employees',
  designation: 'identity-administration.ref-designations',
  pharmacyInventory: 'identity-administration.ref-pharmacy-inventory',
  finance: 'identity-administration.ref-finance',
} as const;

/** The switch for a hub card: its own on the Hospital and HR tabs, its tab's otherwise. The
 * hidden Diagnostic Tests master (injections and files) belongs to the Price List. */
export function referenceDataSwitchFor(cardKey: string, section?: string): string | undefined {
  if (section === 'Pharmacy & Inventory') return REFERENCE_DATA_SWITCHES.pharmacyInventory;
  if (section === 'Finance') return REFERENCE_DATA_SWITCHES.finance;
  if (cardKey === 'diagnosticTest') return REFERENCE_DATA_SWITCHES['price-list'];
  return (REFERENCE_DATA_SWITCHES as Record<string, string>)[cardKey];
}

/** Every reference data switch — any one of them opens the Hospital Reference Data hub. */
export const ALL_REFERENCE_DATA_SWITCHES: readonly string[] = Object.values(REFERENCE_DATA_SWITCHES);

/** Every Settings page's switch — any one of them opens Settings. */
export const ALL_SETTINGS_SWITCHES: readonly string[] = [...Object.values(SETTINGS_SWITCHES), ...ALL_REFERENCE_DATA_SWITCHES];

/** Every ADR-236 key, which a Super Admin's sign-in always holds. */
export const SUPER_ADMIN_SWITCH_KEYS: readonly string[] = [...ALL_SETTINGS_SWITCHES, ACTIVITY_LOG_SWITCH, VIEW_PROFIT_SWITCH];
