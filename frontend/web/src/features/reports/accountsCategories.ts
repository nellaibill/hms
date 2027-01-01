import type { AccountCategory } from '@hms/shared';
import { BedDouble, FlaskConical, Pill, Stethoscope, Users, type LucideIcon } from 'lucide-react';
import type { AccountsReport } from '@/features/branding/types';

/**
 * Accounts and Finance is split into categories (ADR-134): its landing page is a hub of one
 * card per category, and each category has its own tab bar. This file is the single source for
 * the cards, the tab bars and the routes (routes.tsx builds one route per tab from it).
 */
export type AccountsCategoryKey = 'op' | 'ip' | 'pharmacy' | 'lab' | 'patients';

/** Every page a tab can open — routes.tsx maps each one to its page component. */
export type AccountsTabId =
  | 'recentBills'
  | 'allInvoices'
  | 'revertRequests'
  | 'discountRequests'
  | 'incomeExpense'
  | 'opReport'
  | 'dayWiseProfit'
  | 'collectionSummary'
  | 'cancelledBills'
  | 'consultant'
  | 'pharmacyBills'
  | 'pharmacyReport'
  | 'laboratory'
  | 'labCollection'
  | 'radiology'
  | 'patientReports';

/** OP Report's sub-reports (ADR-155): every OP service together, or one kind of service. */
export type OpReportKey = 'all' | 'consultation' | 'laboratory' | 'radiology' | 'procedure' | 'injection' | 'file';

/** One entry of a tab's sub-menu — its own route under the tab's path. */
export interface AccountsSubTab {
  key: OpReportKey;
  /** Path under the tab's own path; '' is the tab's landing sub-report. */
  path: string;
  label: string;
}

export interface AccountsTab {
  id: AccountsTabId;
  /** Path under the category's own base path; '' is the category's landing tab. When the landing
   * tab is hidden (ADR-151), the category opens on its first tab that shows. */
  path: string;
  label: string;
  /** Shown only once Settings → Reports Visibility turns it on (ADR-120; bill lists and
   * approval queues since ADR-151). */
  report?: AccountsReport;
  /** Shows the pending approvals count on the tab. */
  pendingCount?: 'revert' | 'discount';
  /** A second row of tabs under this one, each its own page (OP Report's, Profit Report's and OP
   * Collection Summary's sub-reports, ADR-155/160/164). */
  subTabs?: readonly AccountsSubTab[];
  /** Shows profit (a profit or hospital share, a margin, a net): offered to the Super Admin's
   * sign-in only (ADR-157), on top of any Reports Visibility switch. */
  showsProfit?: boolean;
}

/** OP Report's sub-menu (ADR-155), which Profit Report shares (ADR-160): All Services keeps the
 * report's old address; each kind of service has its own sub-report below it. Lab comes after
 * the other services (ADR-159), File right after Lab (ADR-258), and All Services last of all
 * (ADR-244). The tab opens on the first of them, Consultation (ADR-245; see tabLandingPath). */
export const OP_REPORT_SUB_TABS: readonly AccountsSubTab[] = [
  { key: 'consultation', path: 'consultation', label: 'Consultation' },
  { key: 'radiology', path: 'radiology', label: 'Radiology' },
  { key: 'procedure', path: 'procedure', label: 'Procedure' },
  { key: 'injection', path: 'injection', label: 'Injection' },
  { key: 'laboratory', path: 'lab', label: 'Lab' },
  { key: 'file', path: 'file', label: 'File' },
  { key: 'all', path: '', label: 'All Services' },
];

/** A sub-tab's path under its category: the tab's own path, plus the sub-tab's. */
export function subTabPath(tab: Pick<AccountsTab, 'path'>, subTab: Pick<AccountsSubTab, 'path'>): string {
  return subTab.path ? `${tab.path}/${subTab.path}` : tab.path;
}

/** Where a tab opens, under its category: a tab with sub-reports opens on its first one
 * (ADR-245), any other tab on its own path. */
export function tabLandingPath(tab: Pick<AccountsTab, 'path' | 'subTabs'>): string {
  const firstSubTab = tab.subTabs?.[0];
  return firstSubTab ? subTabPath(tab, firstSubTab) : tab.path;
}

export interface AccountsCategoryConfig {
  key: AccountsCategoryKey;
  /** Card and banner title, e.g. "OP Accounts". */
  label: string;
  /** Short name used in headings, e.g. "Recent OP Bills". */
  shortLabel: string;
  description: string;
  icon: LucideIcon;
  /** Tenant module the category needs; the card and its pages are hidden without it. */
  feature?: string;
  /** The bill-list filter for this category. Pharmacy has none: its bills aren't invoices (ADR-094). */
  invoiceCategory?: AccountCategory;
  /** Whether its bill lists offer New Invoice. IP bills come from the discharge final bill. */
  canCreateInvoice: boolean;
  /** Encounter types its Collection Summary counts (OP's: OP and Emergency visits, ADR-146). */
  collectionEncounterTypes?: readonly string[];
  tabs: AccountsTab[];
}

export const ACCOUNTS_HUB_PATH = '/finance/accounts';

/** The encounter types listed under IP Accounts — the ones that get an IP No (ADR-104). Mirrors
 * HMS.Modules.Billing.Domain.AccountCategoryRules. */
export const IP_ENCOUNTER_TYPES = ['IP', 'DayCare', 'Observation'] as const;

/** The encounter types OP Accounts' reports count — OP Report, Collection Summary, Profit
 * Report and the dashboard's Today's Profit (ADR-146: casualty patients are seen and billed at
 * the OP counter, so their money belongs with OP's). Mirrors AccountCategoryRules' Op rule,
 * except that a bill whose visit type is unknown is left out of the reports. */
export const OP_ENCOUNTER_TYPES = ['OP', 'Emergency'] as const;

export const ACCOUNTS_CATEGORIES: readonly AccountsCategoryConfig[] = [
  {
    key: 'op',
    label: 'OP Accounts',
    shortLabel: 'OP',
    description: 'Outpatient and emergency bills, approvals, OP Report, collections and consultant shares.',
    icon: Stethoscope,
    invoiceCategory: 'Op',
    canCreateInvoice: true,
    collectionEncounterTypes: OP_ENCOUNTER_TYPES,
    tabs: [
      { id: 'recentBills', path: '', label: 'Recent Bills', report: 'recentBills' },
      // OP bill cancellation requests (ADR-106) — the Super Admin's approval queue.
      { id: 'revertRequests', path: 'revert-requests', label: 'Cancellation Requests', pendingCount: 'revert', report: 'cancellationRequests' },
      // Bill discount requests (ADR-109) — only OP charges can be discounted.
      { id: 'discountRequests', path: 'discount-requests', label: 'Discount Requests', pendingCount: 'discount', report: 'discountRequests' },
      // Profit reports are the Super Admin's alone (ADR-157).
      { id: 'incomeExpense', path: 'reports', label: 'Income & Expense', report: 'incomeExpense', showsProfit: true },
      // OP Report shows no profit since ADR-166 (Hospital Cost = billed − doctor's part, the same
      // split as Collection Summary), so the front desk sees it too (ADR-168).
      { id: 'opReport', path: 'reports/profit', label: 'OP Report', subTabs: OP_REPORT_SUB_TABS },
      // Was "Day-wise Profit"; same address, with OP Report's sub-reports (ADR-160), laid out like OP Report (ADR-163).
      { id: 'dayWiseProfit', path: 'reports/day-wise', label: 'Profit Report', subTabs: OP_REPORT_SUB_TABS, showsProfit: true },
      // Money received by payment date (ADR-125) — always shows, like OP Report, with its sub-reports (ADR-164).
      { id: 'collectionSummary', path: 'reports/collection', label: 'Collection Summary', subTabs: OP_REPORT_SUB_TABS },
      // Every OP bill cancelled in a period (ADR-188) — only OP bills can be cancelled (ADR-106).
      { id: 'cancelledBills', path: 'reports/cancelled', label: 'Cancelled Bills', report: 'cancelledBills' },
      // All Invoices sits after Cancelled Bills (ADR-244).
      { id: 'allInvoices', path: 'invoices', label: 'All Invoices', report: 'allInvoices' },
      { id: 'consultant', path: 'reports/consultant', label: 'Consultant', report: 'consultant', showsProfit: true },
    ],
  },
  {
    key: 'ip',
    label: 'IP Accounts',
    shortLabel: 'IP',
    description: 'Inpatient, day care and observation bills, including discharge final bills, and their collections.',
    icon: BedDouble,
    feature: 'ipd',
    invoiceCategory: 'Ip',
    canCreateInvoice: false,
    collectionEncounterTypes: IP_ENCOUNTER_TYPES,
    tabs: [
      { id: 'recentBills', path: '', label: 'Recent Bills', report: 'recentBills' },
      { id: 'allInvoices', path: 'invoices', label: 'All Invoices', report: 'allInvoices' },
      { id: 'collectionSummary', path: 'reports/collection', label: 'Collection Summary' },
    ],
  },
  {
    key: 'pharmacy',
    label: 'Pharmacy Accounts',
    shortLabel: 'Pharmacy',
    description: 'Pharmacy counter bills, balances due and returns, with day-wise sales, GST and margin.',
    icon: Pill,
    feature: 'pharmacy',
    canCreateInvoice: false,
    tabs: [
      // Pharmacy bills are the pharmacy's own documents (ADR-094), never hospital invoices.
      { id: 'pharmacyBills', path: '', label: 'Pharmacy Bills' },
      { id: 'pharmacyReport', path: 'reports', label: 'Pharmacy Report', report: 'pharmacy' },
    ],
  },
  {
    key: 'lab',
    label: 'Lab Accounts',
    shortLabel: 'Lab',
    description: 'Every bill with a lab test, with the lab and radiology reports.',
    icon: FlaskConical,
    invoiceCategory: 'Lab',
    canCreateInvoice: true,
    tabs: [
      { id: 'recentBills', path: '', label: 'Recent Bills', report: 'recentBills' },
      { id: 'allInvoices', path: 'invoices', label: 'All Invoices', report: 'allInvoices' },
      { id: 'laboratory', path: 'reports/laboratory', label: 'Laboratory', report: 'laboratory', showsProfit: true },
      // Each test's total split between the hospital and the labs, one column per outside lab (ADR-286).
      { id: 'labCollection', path: 'reports/lab-collection', label: 'Lab Collection', report: 'labCollection', showsProfit: true },
      { id: 'radiology', path: 'reports/radiology', label: 'Radiology', report: 'radiology', showsProfit: true },
    ],
  },
  {
    // Patient Reports moved here from its own sidebar menu (ADR-151). Shown only once Settings →
    // Reports Visibility turns it on; with it off the card isn't offered at all.
    key: 'patients',
    label: 'Patient Reports',
    shortLabel: 'Patients',
    description: 'Patient registrations and visits for a period, with Excel export and print.',
    icon: Users,
    feature: 'reports',
    canCreateInvoice: false,
    tabs: [{ id: 'patientReports', path: '', label: 'Patient Reports', report: 'patientReports' }],
  },
];

/** ADR-233: how a role's "Accounts and reports" switch for one tab is kept among the role's hidden
 * menus (ADR-128), e.g. "/finance/accounts/op#collectionSummary". The tab's id rather than its
 * URL, so the landing tab (path '') isn't mistaken for the whole category. */
export function accountsTabMenuKey(categoryKey: AccountsCategoryKey, tabId: AccountsTabId): string {
  return `${ACCOUNTS_HUB_PATH}/${categoryKey}#${tabId}`;
}

/** Whether a tab shows: its Reports Visibility switch, if it has one, is on (ADR-120/151), a
 * tab that shows profit is offered to the Super Admin only (ADR-157), and the user's role hasn't
 * turned it off (ADR-233). */
export function isAccountsTabShown(
  tab: Pick<AccountsTab, 'report' | 'showsProfit'>,
  isVisible: (report: AccountsReport) => boolean,
  canViewProfit: boolean,
  hiddenForRole = false,
): boolean {
  return !hiddenForRole && (!tab.report || isVisible(tab.report)) && (!tab.showsProfit || canViewProfit);
}

/** Whether the role turned this tab off in its "Accounts and reports" switches (ADR-233). */
export function isAccountsTabHiddenForRole(category: Pick<AccountsCategoryConfig, 'key'>, tab: Pick<AccountsTab, 'id'>, hiddenMenus: readonly string[]): boolean {
  return hiddenMenus.includes(accountsTabMenuKey(category.key, tab.id));
}

/** A category's tabs the signed-in user is offered (see isAccountsTabShown). */
export function visibleAccountsTabs(
  category: AccountsCategoryConfig,
  isVisible: (report: AccountsReport) => boolean,
  canViewProfit: boolean,
  hiddenMenus: readonly string[] = [],
): AccountsTab[] {
  return category.tabs.filter((tab) => isAccountsTabShown(tab, isVisible, canViewProfit, isAccountsTabHiddenForRole(category, tab, hiddenMenus)));
}

export function getAccountsCategory(key: AccountsCategoryKey): AccountsCategoryConfig {
  return ACCOUNTS_CATEGORIES.find((category) => category.key === key)!;
}

/** The URL of one of a category's tabs, or of the category itself when `tabPath` is ''. */
export function accountsPath(key: AccountsCategoryKey, tabPath = ''): string {
  return tabPath ? `${ACCOUNTS_HUB_PATH}/${key}/${tabPath}` : `${ACCOUNTS_HUB_PATH}/${key}`;
}

/** Where each Accounts URL from before the categories now lives, so bookmarks and old links
 * keep working. */
export const LEGACY_ACCOUNTS_REDIRECTS: readonly (readonly [from: string, to: string])[] = [
  ['/finance/accounts/invoices', accountsPath('op', 'invoices')],
  ['/finance/accounts/revert-requests', accountsPath('op', 'revert-requests')],
  ['/finance/accounts/discount-requests', accountsPath('op', 'discount-requests')],
  ['/finance/accounts/reports', accountsPath('op', 'reports')],
  ['/finance/accounts/reports/profit', accountsPath('op', 'reports/profit')],
  ['/finance/accounts/reports/collection', accountsPath('op', 'reports/collection')],
  ['/finance/accounts/reports/consultant', accountsPath('op', 'reports/consultant')],
  ['/finance/accounts/reports/laboratory', accountsPath('lab', 'reports/laboratory')],
  ['/finance/accounts/reports/radiology', accountsPath('lab', 'reports/radiology')],
  ['/finance/accounts/reports/pharmacy', accountsPath('pharmacy', 'reports')],
  // Patient Reports' own menu went away (ADR-151): its old address opens it in Accounts and Finance.
  ['/reports', accountsPath('patients')],
];
