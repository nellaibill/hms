import {
  LayoutDashboard,
  ClipboardList,
  UserSearch,
  Stethoscope,
  BedDouble,
  Scissors,
  FlaskConical,
  ScanLine,
  Droplet,
  Pill,
  Truck,
  Boxes,
  Wallet,
  FileBadge,
  FolderOpen,
  UsersRound,
  History,
  CloudCog,
  Settings,
  CalendarDays,
  MessageSquare,
  type LucideIcon,
} from 'lucide-react';
import type { Role } from '@/features/auth/types';
import { ACTIVITY_LOG_SWITCH, ALL_SETTINGS_SWITCHES } from '@/features/auth/superAdminSwitches';
// Flat, two-section Primary Navigation model — Dashboard stands alone at the
// top, everything else lives directly under a "Clinical" or "Administrative"
// section with no further nesting. This file is the single source of truth
// the Sidebar and route table are both generated from.

export interface NavLeaf {
  type: 'leaf';
  label: string;
  path: string;
  icon: LucideIcon;
  /** Tailwind text-color class for this leaf's sidebar icon when not the active route — a
   * distinct accent per module so the sidebar is visually scannable at a glance, rather than
   * every icon inheriting the same muted-foreground token. Deliberately NOT applied to the
   * active route's icon (SidebarNav.tsx keeps that on the existing theme-driven
   * `text-sidebar-active-foreground` token instead) — this app's Theme & Branding system lets
   * a hospital set a custom brand color, and the active highlight's own background is derived
   * from that brand color, so a hardcoded per-module hue could end up low-contrast or clashing
   * against a color no one chose it against. Restricting the fixed palette to the inactive
   * state (white/light sidebar background in every theme so far) keeps it safe. */
  iconColor: string;
  description: string;
  /** Backend permission-catalog module (e.g. "patient-management") whose
   * `.view` key gates this leaf's visibility — see docs behind
   * filterNavigationForPermissions below. Omitted (e.g. Dashboard) means
   * visible to every authenticated user regardless of permissions. */
  permission?: string;
  /** Shown only to a Super Admin's sign-in (ADR-150), whatever permissions other roles hold —
   * Settings and the Activity Log — unless the role holds one of `switchKeys`. */
  superAdminOnly?: boolean;
  /** ADR-236: a role holding any of these keys (Roles → Settings) sees this Super-Admin-only leaf
   * too, without the leaf's own `permission`. */
  switchKeys?: readonly string[];
  /** Hidden for these sign-ins (login types), whatever their permissions (ADR-150) — e.g.
   * Reception and Registration for a doctor, who doesn't register patients. */
  hiddenForRoles?: readonly Role[];
  /** FeatureCatalog key (e.g. "hr") this leaf's schema-level module requires — Tenant
   * Feature/Module Management, distinct from `permission` (RBAC). Only set on leaves backed
   * by an optional module's real pages; omitted means visible regardless of tenant features
   * (mandatory modules, or leaves with no real page yet). A leaf shows only when BOTH this
   * feature is enabled AND the RBAC `permission` (if any) is held — see
   * filterNavigationForPermissions below. */
  feature?: string;
  /** Section header rendered above this item in the sidebar — top-level items only. */
  section?: string;
}

export type NavNode = NavLeaf;

export const navigationTree: NavNode[] = [
  {
    type: 'leaf',
    label: 'Dashboard',
    path: '/dashboard',
    icon: LayoutDashboard,
    iconColor: 'text-blue-500',
    description: 'Executive overview — census, income & expense, HR presence, and plans/projects status.',
  },
  {
    type: 'leaf',
    label: 'Patient Enquiry',
    path: '/patients/enquiry',
    icon: UserSearch,
    iconColor: 'text-sky-500',
    description: 'Find an existing patient by name, UHID, or phone to view or update their registration.',
    permission: 'patient-management',
    feature: 'patients',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Reception and Registration',
    path: '/patients/registration',
    icon: ClipboardList,
    iconColor: 'text-indigo-500',
    description: 'Register a new patient or find an existing one to update their registration.',
    permission: 'patient-management',
    // A doctor doesn't register patients; they still open a patient's own page (ADR-150).
    hiddenForRoles: ['doctor'],
    feature: 'patients',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Out Patient Department (OPD)',
    path: '/clinical/opd',
    icon: Stethoscope,
    iconColor: 'text-teal-500',
    description: 'Outpatient consultant queues, consultations, prescriptions, and investigation orders.',
    permission: 'clinical-care',
    feature: 'opd',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'In Patient Department (IPD)',
    path: '/clinical/ipd',
    icon: BedDouble,
    iconColor: 'text-violet-500',
    description: 'Inpatient bed/ward management, admissions, nursing charting, and discharge workflows.',
    permission: 'clinical-care',
    feature: 'ipd',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Operation Theatre (OT)',
    path: '/clinical/ot',
    icon: Scissors,
    iconColor: 'text-rose-500',
    description: 'OT scheduling, consent management, surgical team assignment, and operative notes.',
    permission: 'clinical-care',
    feature: 'ot',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Pharmacy',
    path: '/pharmacy',
    icon: Pill,
    iconColor: 'text-emerald-500',
    description: 'Prescription fulfillment queue, drug master, and stock/batch/expiry tracking.',
    permission: 'pharmacy',
    feature: 'pharmacy',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Central Laboratory',
    path: '/diagnostics/lab',
    icon: FlaskConical,
    iconColor: 'text-cyan-500',
    description: 'Test order queue, sample tracking, and result entry with critical value flagging.',
    permission: 'diagnostics',
    feature: 'central-laboratory',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Radiology',
    path: '/diagnostics/radiology',
    icon: ScanLine,
    iconColor: 'text-fuchsia-500',
    description: 'Modality worklist, study review, and radiology report entry and release.',
    permission: 'diagnostics',
    feature: 'radiology',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Blood Bank',
    path: '/diagnostics/blood-bank',
    icon: Droplet,
    iconColor: 'text-red-500',
    description: 'Donor management, blood unit inventory, and issue/crossmatch tracking.',
    permission: 'diagnostics',
    feature: 'blood-bank',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Ambulance',
    path: '/support/ambulance',
    icon: Truck,
    iconColor: 'text-orange-500',
    description: 'Dispatch requests, trip logs, and ambulance billing.',
    permission: 'support-services',
    feature: 'ambulance',
    section: 'Clinical',
  },
  {
    type: 'leaf',
    label: 'Accounts and Finance',
    path: '/finance/accounts',
    icon: Wallet,
    iconColor: 'text-amber-500',
    description: 'Unified invoice ledger, payments & refunds, insurance/TPA claims, and financial reports.',
    permission: 'finance-billing',
    feature: 'finance',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Records and Certificates',
    path: '/records/certificates',
    icon: FileBadge,
    iconColor: 'text-lime-500',
    description: 'Certificate issuance and medical records department (MRD) retrieval.',
    permission: 'records-compliance',
    feature: 'records-and-certificates',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Human Resource Management (HR)',
    path: '/admin/hr',
    icon: UsersRound,
    iconColor: 'text-pink-500',
    description: 'Staff directory, roster/shift assignment, leave management, and credentialing.',
    permission: 'workforce-admin',
    feature: 'hr',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Activity Log',
    path: '/admin/activity-log',
    icon: History,
    iconColor: 'text-slate-500',
    description: 'System-wide, read-only audit trail of every module\'s write transactions.',
    permission: 'identity-administration',
    superAdminOnly: true,
    switchKeys: [ACTIVITY_LOG_SWITCH],
    feature: 'activity-log',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Cloud Sync',
    path: '/admin/cloud-sync',
    icon: CloudCog,
    iconColor: 'text-sky-500',
    description: 'Delivery of patient changes from this local server to the cloud: status, failures and retries.',
    permission: 'identity-administration',
    feature: 'cloud-sync',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Hospital Inventory Management',
    path: '/support/inventory',
    icon: Boxes,
    iconColor: 'text-yellow-500',
    description: 'Item master, stock ledger, reorder alerts, and vendor purchase orders.',
    permission: 'support-services',
    feature: 'products',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Programmes and Calendar',
    path: '/engagement/programmes',
    icon: CalendarDays,
    iconColor: 'text-green-500',
    description: 'Hospital events, health camps, and programme scheduling.',
    permission: 'engagement',
    feature: 'calendar',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Messages and Notifications',
    path: '/engagement/messages',
    icon: MessageSquare,
    iconColor: 'text-zinc-500',
    description: 'Notification center covering clinical, operational, administrative, and financial alerts.',
    permission: 'engagement',
    feature: 'messages-and-notifications',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'E-MRD',
    path: '/records/emrd',
    icon: FolderOpen,
    iconColor: 'text-stone-500',
    description: 'Digital document repository for scanned and archived patient records.',
    permission: 'records-compliance',
    feature: 'e-mrd',
    section: 'Administrative',
  },
  {
    type: 'leaf',
    label: 'Settings',
    path: '/admin/settings',
    icon: Settings,
    iconColor: 'text-gray-500',
    description: 'Roles & permissions, master data, and system configuration.',
    permission: 'identity-administration',
    superAdminOnly: true,
    switchKeys: ALL_SETTINGS_SWITCHES,
    feature: 'identity',
    section: 'Administrative',
  },
];

/** Permission- and feature-driven — a leaf shows only when BOTH the signed-in user holds
 * that leaf's `${permission}.view` key (RBAC) AND, if the leaf names a `feature`, the
 * tenant has that module enabled at all (Tenant Feature/Module Management). Leaves with no
 * `permission`/`feature` are always visible, e.g. Dashboard. Replaces the old hardcoded
 * role-name allowlist: an admin can now grant/revoke sidebar access purely by editing a
 * role's permissions, without a frontend code change; a Platform Admin controls module
 * availability independently via the Platform Portal. */
export function filterNavigationForPermissions(
  hasPermission: (key: string) => boolean,
  hasFeature: (key: string) => boolean,
  hiddenMenus: readonly string[] = [],
  role?: Role,
  /** Super-Admin-only menus this sign-in may see after all — Settings for a Receptionist the
   * Super Admin has shown a Hospital Reference Data card to (ADR-176). */
  alsoShownMenus: readonly string[] = [],
): NavNode[] {
  return navigationTree.filter((node) => {
    const bySwitch = node.switchKeys?.some((key) => hasPermission(key)) ?? false;
    return (
      (!node.permission || hasPermission(`${node.permission}.view`) || bySwitch) &&
      (!node.superAdminOnly || role === 'superAdmin' || bySwitch || alsoShownMenus.includes(node.path)) &&
      !(role && node.hiddenForRoles?.includes(role)) &&
      (!node.feature || hasFeature(node.feature)) &&
      !isHiddenMenu(node.path, hiddenMenus)
    );
  });
}

/** Menus a role can never turn off (ADR-128): Dashboard is every user's landing page, and
 * Settings holds Roles & Permissions — hiding it from an admin role would lock them out of the
 * screen that turns it back on. Both still follow their permissions as before. */
const ALWAYS_SHOWN_MENUS = new Set(['/dashboard', '/admin/settings']);

/** The menus a role's "Menus" list offers (ADR-128), in sidebar order. */
export function getHideableMenus(): NavLeaf[] {
  // A Super-Admin-only menu (ADR-150) never shows for another role, so there's nothing to hide.
  return navigationTree.filter((leaf) => !ALWAYS_SHOWN_MENUS.has(leaf.path) && !leaf.superAdminOnly);
}

function isHiddenMenu(path: string, hiddenMenus: readonly string[]): boolean {
  return !ALWAYS_SHOWN_MENUS.has(path) && hiddenMenus.includes(path);
}

/** The hidden menu a page belongs to, if any — the menu's own path or any page under it
 * (e.g. "/clinical/ipd/admissions/123" belongs to "/clinical/ipd"). */
export function findHiddenMenuForPath(pathname: string, hiddenMenus: readonly string[]): NavLeaf | undefined {
  if (hiddenMenus.length === 0) return undefined;
  return navigationTree.find(
    (leaf) => isHiddenMenu(leaf.path, hiddenMenus) && (pathname === leaf.path || pathname.startsWith(`${leaf.path}/`)),
  );
}

/** Reception & Registration's Billing card opens the OPD billing page here, not at
 * /finance/accounts/new, so the sidebar keeps Reception and Registration highlighted while the
 * front desk bills (ADR-180). Same page, same finance-billing.view gate. */
export const RECEPTION_BILLING_PATH = '/patients/registration/billing';

/** Every leaf route in the tree — the single source routes.tsx generates pages from. */
export function getAllLeaves(): NavLeaf[] {
  return navigationTree;
}
