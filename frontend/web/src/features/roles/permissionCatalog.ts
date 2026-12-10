import { BILLING_PERMISSIONS, BILLING_TYPE_PERMISSIONS } from '@/features/auth/billingPermissions';
import type { PermissionAction } from './types';

/**
 * The Roles page's sections (ADR-234): every key of Identity's permission catalog
 * (PermissionSeedData), each once, grouped the way the hospital works rather than by module.
 * Saving a role sends the keys switched on here, so a key missing from this list could never be
 * granted from the page, and before ADR-234 saving silently dropped such keys
 * (pharmacy.view-cost, discharge-summary.*, finance-billing.discount-approve,
 * patient-management.import). `ALL_CATALOG_KEYS` is the whole list.
 * ADR-235 leaves out the six keys nothing checks (reports-analytics.*, support-services.delete,
 * pharmacy.delete); a role that holds them keeps them, since saving keeps keys the page doesn't list.
 */

/** One on/off permission, with what it lets the role do. */
export interface PermissionSwitch {
  key: string;
  label: string;
  hint?: string;
  /** Another switch this one does nothing without (ADR-235); the page says so while it's off. */
  requires?: { key: string; label: string };
}

/** Edit Bill / Cancel Bill: Off, today's bills, or any day's (ADR-232). "Any day" holds both keys. */
export interface ScopeSwitch {
  label: string;
  hint: string;
  todayKey: string;
  anyDayKey: string;
  todayLabel: string;
  anyDayLabel: string;
}

/** A module's view/create/edit/delete row (and any extra actions it has), as the old matrix showed it. */
export interface ModuleRow {
  module: string;
  label: string;
  hint?: string;
  /** Column → key; a missing action shows a dash. */
  keys: Partial<Record<PermissionAction, string>>;
  /** Extra actions beyond the four columns, shown as switches under the row. */
  extras?: PermissionSwitch[];
}

export type PermissionGroup =
  | { kind: 'switches'; title: string; description?: string; requires?: { key: string; label: string }; switches: PermissionSwitch[] }
  | { kind: 'scopes'; title: string; description?: string; requires?: { key: string; label: string }; scopes: ScopeSwitch[] }
  | { kind: 'modules'; title: string; description?: string; rows: ModuleRow[] };

export type RoleSectionId = 'patients' | 'billing' | 'accounts' | 'clinical' | 'diagnostics' | 'pharmacy' | 'other' | 'menus';

export interface RoleSection {
  id: RoleSectionId;
  label: string;
  description: string;
  /** Permission groups; Accounts and Menus have their own panels instead. */
  groups: PermissionGroup[];
}

function moduleRow(module: string, label: string, hint?: string, extras?: PermissionSwitch[]): ModuleRow {
  return {
    module,
    label,
    hint,
    keys: { view: `${module}.view`, create: `${module}.create`, edit: `${module}.edit`, delete: `${module}.delete` },
    extras,
  };
}

export const ROLE_SECTIONS: readonly RoleSection[] = [
  {
    id: 'patients',
    label: 'Patient Management',
    description: 'Finding, registering and updating patients.',
    groups: [
      {
        kind: 'switches',
        title: 'Patients',
        switches: [
          { key: 'patient-management.view', label: 'View patients', hint: 'Patient Enquiry, the patient page, Reception and Registration.' },
          { key: 'patient-management.create', label: 'Register new patients', hint: 'New Patient Registration.' },
          { key: 'patient-management.edit', label: 'Edit patients and record visits', hint: 'Edit Patient, Old Patient Registration (new visit), allergies, contacts.' },
          { key: 'patient-management.delete', label: 'Delete patients', hint: "Delete a patient, and a patient's documents." },
          { key: 'patient-management.import', label: 'Bulk patient import', hint: 'Import patients from an Excel file.' },
        ],
      },
    ],
  },
  {
    id: 'billing',
    label: 'Billing',
    description: 'OPD Billing Entry, saved bills, and who may change or cancel them.',
    groups: [
      {
        kind: 'switches',
        title: 'Bills',
        switches: [
          { key: BILLING_PERMISSIONS.view, label: 'Open billing and bills', hint: 'Billing pages, bills, Accounts and Finance.' },
          { key: BILLING_PERMISSIONS.create, label: 'Make bills and collect payment', hint: 'Save a bill, collect its payment, ask for a discount.' },
          { key: BILLING_PERMISSIONS.recordPayment, label: 'Record payment on a pending line', hint: "Pay one unpaid line on a bill's page." },
          { key: BILLING_PERMISSIONS.voidInvoice, label: 'Void an unpaid bill', hint: 'Void Invoice on a bill with no payment.' },
        ],
      },
      {
        kind: 'switches',
        title: 'Bill these services',
        description: 'Each service shows on OPD Billing Entry only when it is on. File sits inside Consultation Billing.',
        requires: { key: BILLING_PERMISSIONS.create, label: 'Make bills and collect payment' },
        switches: [
          { key: BILLING_TYPE_PERMISSIONS.Consultation, label: 'Consultation' },
          { key: BILLING_TYPE_PERMISSIONS.File, label: 'File' },
          { key: BILLING_TYPE_PERMISSIONS.Radiology, label: 'Radiology' },
          { key: BILLING_TYPE_PERMISSIONS.Laboratory, label: 'Laboratory' },
          { key: BILLING_TYPE_PERMISSIONS.Procedure, label: 'Procedure' },
          { key: BILLING_TYPE_PERMISSIONS.Injection, label: 'Injection' },
        ],
      },
      {
        kind: 'scopes',
        title: 'Change a saved bill',
        requires: { key: BILLING_PERMISSIONS.create, label: 'Make bills and collect payment' },
        scopes: [
          {
            label: 'Edit Bill',
            hint: 'Change the consultant or patient, or an unpaid bill\'s lines. "Any day" also edits past a completed scan.',
            todayKey: BILLING_PERMISSIONS.edit,
            anyDayKey: BILLING_PERMISSIONS.editAnyDay,
            todayLabel: "Today's bills",
            anyDayLabel: 'Any day',
          },
          {
            label: 'Cancel Bill',
            hint: 'Today\'s bills follow Settings → Billing Approvals. "Any day" cancels at once, past a completed scan too.',
            todayKey: BILLING_PERMISSIONS.cancel,
            anyDayKey: BILLING_PERMISSIONS.cancelAnyDay,
            todayLabel: "Today's bills",
            anyDayLabel: 'Any day',
          },
        ],
      },
      {
        kind: 'switches',
        title: 'Approvals and overrides',
        description: 'Bill discounts are approved by the Super Admin, or by the consultant for their own fee.',
        switches: [
          {
            key: BILLING_PERMISSIONS.approveCancellations,
            label: 'Approve cancellation requests',
            hint: "Approve or reject others' Cancel Bill requests; they show in the Tasks menu.",
            requires: { key: BILLING_PERMISSIONS.view, label: 'Open billing and bills' },
          },
          {
            key: BILLING_PERMISSIONS.approveDiscounts,
            label: 'Issue IP No without an advance',
            hint: 'Admit on cashless insurance or a waived deposit.',
          },
        ],
      },
    ],
  },
  { id: 'accounts', label: 'Accounts and Reports', description: 'Which Accounts and Finance tabs this role sees.', groups: [] },
  {
    id: 'clinical',
    label: 'Clinical Care',
    description: 'OPD, IPD, OT and discharge summaries.',
    groups: [
      {
        kind: 'modules',
        title: 'Modules',
        rows: [
          moduleRow('clinical-care', 'Clinical Care', 'OPD queues and consultations, IPD admissions, OT. Consult needs Edit.'),
          {
            module: 'discharge-summary',
            label: 'Discharge Summary',
            hint: 'Finalize locks the summary for printing.',
            keys: { view: 'discharge-summary.view', create: 'discharge-summary.create', edit: 'discharge-summary.edit' },
            extras: [{ key: 'discharge-summary.finalize', label: 'Finalize' }],
          },
        ],
      },
    ],
  },
  {
    id: 'diagnostics',
    label: 'Diagnostics and Lab',
    description: 'Laboratory, radiology, blood bank and their price lists.',
    groups: [
      {
        kind: 'modules',
        title: 'Modules',
        rows: [
          moduleRow('diagnostics', 'Diagnostics and Ancillary', 'View opens the lab and radiology lists. Create/Edit also change tests, packages and prices.'),
          {
            module: 'laboratory',
            label: 'Laboratory Workflow',
            hint: 'Create: collect samples, enter results. Edit: verify, reports, reference ranges. Needs Diagnostics View.',
            keys: { create: 'laboratory.create', edit: 'laboratory.edit' },
          },
        ],
      },
    ],
  },
  {
    id: 'pharmacy',
    label: 'Pharmacy',
    description: 'Pharmacy counter, stock and purchases.',
    groups: [
      {
        kind: 'modules',
        title: 'Modules',
        // ADR-235: no Delete — nothing in the pharmacy checks pharmacy.delete.
        rows: [
          {
            module: 'pharmacy',
            label: 'Pharmacy',
            keys: { view: 'pharmacy.view', create: 'pharmacy.create', edit: 'pharmacy.edit' },
            extras: [{ key: 'pharmacy.view-cost', label: 'See purchase cost and margin' }],
          },
        ],
      },
    ],
  },
  {
    id: 'other',
    label: 'Other Modules',
    description: 'Records, HR, inventory, engagement, reports and administration.',
    groups: [
      {
        kind: 'modules',
        title: 'Modules',
        rows: [
          moduleRow('records-compliance', 'Records and Compliance', 'Records and Certificates, E-MRD, documents.'),
          moduleRow('workforce-admin', 'Workforce and Administration', 'Human Resource Management.'),
          // ADR-235: no Delete — nothing checks support-services.delete. Reports and Analytics has
          // no row: none of its four keys is checked anywhere (reports follow Billing and the
          // Accounts tabs). Roles that hold these keys keep them on save.
          {
            module: 'support-services',
            label: 'Support Services',
            hint: 'Ambulance, Hospital Inventory.',
            keys: { view: 'support-services.view', create: 'support-services.create', edit: 'support-services.edit' },
          },
          moduleRow('engagement', 'Engagement', 'Programmes and Calendar, Messages.'),
          moduleRow('identity-administration', 'Roles, Users and Settings', 'Roles, users, masters and settings pages.'),
        ],
      },
    ],
  },
  { id: 'menus', label: 'Menus', description: 'Sidebar menus this role sees.', groups: [] },
];

/** Every key a group in this section holds. */
export function sectionKeys(section: RoleSection): string[] {
  return section.groups.flatMap((group) => {
    if (group.kind === 'switches') return group.switches.map((item) => item.key);
    if (group.kind === 'scopes') return group.scopes.flatMap((scope) => [scope.todayKey, scope.anyDayKey]);
    return group.rows.flatMap((row) => [...Object.values(row.keys), ...(row.extras ?? []).map((item) => item.key)]);
  });
}

/** Every permission key the page can switch — the whole catalog less the six keys nothing checks (58 keys, ADR-235). */
export const ALL_CATALOG_KEYS: readonly string[] = ROLE_SECTIONS.flatMap(sectionKeys);

/** Granted keys out of every key on the page. */
export function countGrantedPermissions(permissionKeys: readonly string[]): { granted: number; total: number } {
  const granted = new Set(permissionKeys);
  return { granted: ALL_CATALOG_KEYS.filter((key) => granted.has(key)).length, total: ALL_CATALOG_KEYS.length };
}
