import { lazy, Suspense } from 'react';
import { createBrowserRouter, Navigate, type RouteObject } from 'react-router-dom';
import { RouteErrorPage } from '../components/RouteErrorPage';
import { ProtectedRoute } from '../features/auth/ProtectedRoute';
import { RequirePermission } from '../features/auth/RequirePermission';
import { RequirePermissionRoute } from '../features/auth/RequirePermissionRoute';
import { RequireFeatureRoute } from '../features/auth/RequireFeatureRoute';
import { BlockedForRoles } from '../features/auth/BlockedForRoles';
import { RequireSuperAdminRoute } from '../features/auth/RequireSuperAdminRoute';
import { RequireReferenceDataAccess } from '../features/auth/RequireReferenceDataAccess';
import { RequireAnyPermissionRoute } from '../features/auth/RequireAnyPermissionRoute';
import { ACTIVITY_LOG_SWITCH, ALL_REFERENCE_DATA_SWITCHES, ALL_SETTINGS_SWITCHES, REFERENCE_DATA_SWITCHES, SETTINGS_SWITCHES } from '../features/auth/superAdminSwitches';
import { RequireMasterEntityAccess } from '../features/auth/RequireMasterEntityAccess';
import { RequireHrCardRoute } from '../features/hr/RequireHrCardRoute';
import { RequireAccountsReportRoute } from '../features/reports/components/RequireAccountsReportRoute';
import { AccountsCategoryRoute } from '../features/reports/components/AccountsCategoryRoute';
import {
  ACCOUNTS_CATEGORIES,
  accountsPath,
  LEGACY_ACCOUNTS_REDIRECTS,
  subTabPath,
  type AccountsCategoryConfig,
  type AccountsTab,
  type AccountsTabId,
  type OpReportKey,
} from '../features/reports/accountsCategories';
import { PlatformProtectedRoute } from '../features/platformAuth/PlatformProtectedRoute';
import { PlaceholderPage } from '../pages/PlaceholderPage';
import { getAllLeaves, RECEPTION_BILLING_PATH } from '../config/navigation';

// Route-level code splitting (docs/FrontendArchitecture.md §4). AppLayout (sidebar/top
// header/breadcrumbs) is included here too, even though it's a layout rather than a page —
// it used to be a static import, which put its whole subtree in the eager main bundle that
// /login pays for despite never rendering it.
const AppLayout = lazy(() => import('../layouts/AppLayout').then((m) => ({ default: m.AppLayout })));
const LoginPage = lazy(() => import('../pages/auth/LoginPage'));
const ChangePasswordPage = lazy(() => import('../pages/auth/ChangePasswordPage'));
const DashboardPage = lazy(() => import('../pages/dashboard/DashboardPage'));
const SettingsPage = lazy(() => import('../pages/settings/SettingsPage'));
const ActivityLogPage = lazy(() => import('../pages/activityLog/ActivityLogPage'));
const CloudSyncPage = lazy(() => import('../pages/cloudSync/CloudSyncPage'));
const UsersListPage = lazy(() => import('../pages/users/UsersListPage'));
const UserCreatePage = lazy(() => import('../pages/users/UserCreatePage'));
const UserViewPage = lazy(() => import('../pages/users/UserViewPage'));
const UserEditPage = lazy(() => import('../pages/users/UserEditPage'));
const PatientRegistrationHubPage = lazy(() => import('../pages/patients/PatientRegistrationHubPage'));
const PatientsListPage = lazy(() => import('../pages/patients/PatientsListPage'));
const PatientReportsPage = lazy(() => import('../pages/reports/PatientReportsPage'));
const PatientRegistrationCreatePage = lazy(() => import('../pages/patients/PatientRegistrationCreatePage'));
const PatientViewPage = lazy(() => import('../pages/patients/PatientViewPage'));
const PatientEditPage = lazy(() => import('../pages/patients/PatientEditPage'));
const PatientRecordVisitPage = lazy(() => import('../pages/patients/PatientRecordVisitPage'));
const PatientBulkImportPage = lazy(() => import('../pages/patients/PatientBulkImportPage'));
const PatientImportHistoryPage = lazy(() => import('../pages/patients/PatientImportHistoryPage'));
const RolesListPage = lazy(() => import('../pages/roles/RolesListPage'));
const RoleFormPage = lazy(() => import('../pages/roles/RoleFormPage'));
const BrandingSettingsPage = lazy(() => import('../pages/settings/BrandingSettingsPage'));
const BackupSettingsPage = lazy(() => import('../pages/settings/BackupSettingsPage'));
const ReportVisibilitySettingsPage = lazy(() => import('../pages/settings/ReportVisibilitySettingsPage'));
const PatientFieldSettingsPage = lazy(() => import('../pages/settings/PatientFieldSettingsPage'));
const BillingApprovalSettingsPage = lazy(() => import('../pages/settings/BillingApprovalSettingsPage'));
const MastersHubPage = lazy(() => import('../pages/masters/MastersHubPage'));
const MasterListPage = lazy(() => import('../pages/masters/MasterListPage'));
const MasterFormPage = lazy(() => import('../pages/masters/MasterFormPage'));
const ProductsListPage = lazy(() => import('../pages/products/ProductsListPage'));
const ProductCreatePage = lazy(() => import('../pages/products/ProductCreatePage'));
const ProductViewPage = lazy(() => import('../pages/products/ProductViewPage'));
const ProductEditPage = lazy(() => import('../pages/products/ProductEditPage'));
const AccountsHubPage = lazy(() => import('../pages/finance/AccountsHubPage'));
const InvoiceLedgerPage = lazy(() => import('../pages/finance/InvoiceLedgerPage'));
const PharmacyBillsPage = lazy(() => import('../pages/finance/PharmacyBillsPage'));
const AllInvoicesPage = lazy(() => import('../pages/finance/AllInvoicesPage'));
const RevertRequestsPage = lazy(() => import('../pages/finance/RevertRequestsPage'));
const CancelledBillsReportPage = lazy(() => import('../pages/finance/CancelledBillsReportPage'));
const DiscountRequestsPage = lazy(() => import('../pages/finance/DiscountRequestsPage'));
const InvoiceDetailPage = lazy(() => import('../pages/finance/InvoiceDetailPage'));
const InvoiceCreatePage = lazy(() => import('../pages/finance/InvoiceCreatePage'));
const IncomeExpenseReportPage = lazy(() => import('../pages/finance/IncomeExpenseReportPage'));
const ProfitReportPage = lazy(() => import('../pages/finance/ProfitReportPage'));
const CollectionSummaryReportPage = lazy(() => import('../pages/finance/CollectionSummaryReportPage'));
const LaboratoryReportPage = lazy(() => import('../pages/finance/LaboratoryReportPage'));
const LabCollectionReportPage = lazy(() => import('../pages/finance/LabCollectionReportPage'));
const RadiologyReportPage = lazy(() => import('../pages/finance/RadiologyReportPage'));
const ConsultantReportPage = lazy(() => import('../pages/finance/ConsultantReportPage'));
const DayWiseProfitReportPage = lazy(() => import('../pages/finance/DayWiseProfitReportPage'));
const PharmacyFinanceReportPage = lazy(() => import('../pages/finance/PharmacyReportPage'));
const HrHubPage = lazy(() => import('../pages/hr/HrHubPage'));
const ShiftsListPage = lazy(() => import('../pages/hr/ShiftsListPage'));
const ShiftCreatePage = lazy(() => import('../pages/hr/ShiftCreatePage'));
const ShiftViewPage = lazy(() => import('../pages/hr/ShiftViewPage'));
const ShiftEditPage = lazy(() => import('../pages/hr/ShiftEditPage'));
const StaffAvailabilityListPage = lazy(() => import('../pages/hr/StaffAvailabilityListPage'));
const StaffAvailabilityCreatePage = lazy(() => import('../pages/hr/StaffAvailabilityCreatePage'));
const StaffAvailabilityViewPage = lazy(() => import('../pages/hr/StaffAvailabilityViewPage'));
const StaffAvailabilityEditPage = lazy(() => import('../pages/hr/StaffAvailabilityEditPage'));
const WeeklyRostersListPage = lazy(() => import('../pages/hr/WeeklyRostersListPage'));
const WeeklyRosterCreatePage = lazy(() => import('../pages/hr/WeeklyRosterCreatePage'));
const WeeklyRosterViewPage = lazy(() => import('../pages/hr/WeeklyRosterViewPage'));
const WeeklyRosterEditPage = lazy(() => import('../pages/hr/WeeklyRosterEditPage'));
const ShiftAssignmentsListPage = lazy(() => import('../pages/hr/ShiftAssignmentsListPage'));
const ShiftAssignmentCreatePage = lazy(() => import('../pages/hr/ShiftAssignmentCreatePage'));
const ShiftAssignmentViewPage = lazy(() => import('../pages/hr/ShiftAssignmentViewPage'));
const ShiftAssignmentEditPage = lazy(() => import('../pages/hr/ShiftAssignmentEditPage'));
const ShiftSwapRequestsListPage = lazy(() => import('../pages/hr/ShiftSwapRequestsListPage'));
const ShiftSwapRequestCreatePage = lazy(() => import('../pages/hr/ShiftSwapRequestCreatePage'));
const ShiftSwapRequestViewPage = lazy(() => import('../pages/hr/ShiftSwapRequestViewPage'));
const ShiftSwapRequestEditPage = lazy(() => import('../pages/hr/ShiftSwapRequestEditPage'));
const MonthlyRosterCalendarPage = lazy(() => import('../pages/hr/MonthlyRosterCalendarPage'));
const HrDashboardPage = lazy(() => import('../pages/hr/HrDashboardPage'));
const EmployeesListPage = lazy(() => import('../pages/hr/EmployeesListPage'));
const EmployeeCreatePage = lazy(() => import('../pages/hr/EmployeeCreatePage'));
const EmployeeViewPage = lazy(() => import('../pages/hr/EmployeeViewPage'));
const EmployeeEditPage = lazy(() => import('../pages/hr/EmployeeEditPage'));
const AttendanceListPage = lazy(() => import('../pages/hr/AttendanceListPage'));
const LeaveTypesListPage = lazy(() => import('../pages/hr/LeaveTypesListPage'));
const LeaveRequestsListPage = lazy(() => import('../pages/hr/LeaveRequestsListPage'));
const CalendarEventsPage = lazy(() => import('../pages/calendar/CalendarEventsPage'));
const MessagesAndNotificationsPage = lazy(() => import('../pages/messaging/MessagesAndNotificationsPage'));
const DocumentManagementPage = lazy(() => import('../pages/documents/DocumentManagementPage'));
const OpdPage = lazy(() => import('../pages/opd/OpdPage'));
const OpdConsultationPage = lazy(() => import('../pages/opd/OpdConsultationPage'));
const IpdDashboardPage = lazy(() => import('../pages/ipd/IpdDashboardPage'));
const WardsListPage = lazy(() => import('../pages/ipd/WardsListPage'));
const WardCreatePage = lazy(() => import('../pages/ipd/WardCreatePage'));
const WardEditPage = lazy(() => import('../pages/ipd/WardEditPage'));
const BedsListPage = lazy(() => import('../pages/ipd/BedsListPage'));
const BedCreatePage = lazy(() => import('../pages/ipd/BedCreatePage'));
const BedEditPage = lazy(() => import('../pages/ipd/BedEditPage'));
const BedOccupancyPage = lazy(() => import('../pages/ipd/BedOccupancyPage'));
const AdmissionsListPage = lazy(() => import('../pages/ipd/AdmissionsListPage'));
const AdmissionCreatePage = lazy(() => import('../pages/ipd/AdmissionCreatePage'));
const AdmissionViewPage = lazy(() => import('../pages/ipd/AdmissionViewPage'));
const PharmacyDashboardPage = lazy(() => import('../pages/pharmacy/PharmacyDashboardPage'));
const PharmacyCurrentStockPage = lazy(() => import('../pages/pharmacy/CurrentStockPage'));
const PharmacyReportsPage = lazy(() => import('../pages/pharmacy/ReportsPage'));
const StockReceiptsListPage = lazy(() => import('../pages/pharmacy/StockReceiptsListPage'));
const StockReceiptCreatePage = lazy(() => import('../pages/pharmacy/StockReceiptCreatePage'));
const DispensesListPage = lazy(() => import('../pages/pharmacy/DispensesListPage'));
const DispenseCreatePage = lazy(() => import('../pages/pharmacy/DispenseCreatePage'));
const StockLedgerPage = lazy(() => import('../pages/pharmacy/StockLedgerPage'));
const StoresPage = lazy(() => import('../pages/pharmacy/StoresPage'));
const PurchasesListPage = lazy(() => import('../pages/pharmacy/PurchasesListPage'));
const PurchaseEntryPage = lazy(() => import('../pages/pharmacy/PurchaseEntryPage'));
const PurchaseDetailPage = lazy(() => import('../pages/pharmacy/PurchaseDetailPage'));
const PharmacyImportPage = lazy(() => import('../pages/pharmacy/ImportPage'));
const PharmacySetupPage = lazy(() => import('../pages/pharmacy/SetupPage'));
const PharmacyCounterPage = lazy(() => import('../pages/pharmacy/CounterPage'));
const PharmacySalesListPage = lazy(() => import('../pages/pharmacy/SalesListPage'));
const PharmacySaleDetailPage = lazy(() => import('../pages/pharmacy/SaleDetailPage'));
const PharmacySettingsPage = lazy(() => import('../pages/pharmacy/SettingsPage'));
const PharmacyReorderPage = lazy(() => import('../pages/pharmacy/ReorderPage'));
const PharmacyPurchaseOrdersListPage = lazy(() => import('../pages/pharmacy/PurchaseOrdersListPage'));
const PharmacyPurchaseOrderPage = lazy(() => import('../pages/pharmacy/PurchaseOrderPage'));
const PharmacyPurchaseReturnsListPage = lazy(() => import('../pages/pharmacy/PurchaseReturnsListPage'));
const PharmacyPurchaseReturnEntryPage = lazy(() => import('../pages/pharmacy/PurchaseReturnEntryPage'));
const PharmacySupplierAccountsPage = lazy(() => import('../pages/pharmacy/SupplierAccountsPage'));
const PharmacyPrescriptionQueuePage = lazy(() => import('../pages/pharmacy/PrescriptionQueuePage'));
const PharmacyIndentsPage = lazy(() => import('../pages/pharmacy/IndentsPage'));
const PharmacyIndentEntryPage = lazy(() => import('../pages/pharmacy/IndentEntryPage'));
const PharmacyStockAdjustmentsPage = lazy(() => import('../pages/pharmacy/StockAdjustmentsPage'));
const PharmacyStockTransfersPage = lazy(() => import('../pages/pharmacy/StockTransfersPage'));
const PharmacyStockCountPage = lazy(() => import('../pages/pharmacy/StockCountPage'));
const PharmacyExpiryPage = lazy(() => import('../pages/pharmacy/ExpiryPage'));
const PharmacyRegistersPage = lazy(() => import('../pages/pharmacy/RegistersPage'));
const CentralLaboratoryHubPage = lazy(() => import('../pages/diagnostics/CentralLaboratoryHubPage'));
const DiagnosticCategoriesListPage = lazy(() => import('../pages/diagnostics/DiagnosticCategoriesListPage'));
const ExternalLabsListPage = lazy(() => import('../pages/diagnostics/ExternalLabsListPage'));
const DiagnosticServiceCreatePage = lazy(() => import('../pages/diagnostics/DiagnosticServiceCreatePage'));
const DiagnosticServiceEditPage = lazy(() => import('../pages/diagnostics/DiagnosticServiceEditPage'));
const DiagnosticPackageCreatePage = lazy(() => import('../pages/diagnostics/DiagnosticPackageCreatePage'));
const LabPackageDetailPage = lazy(() => import('../pages/diagnostics/LabPackageDetailPage'));
const PriceListPage = lazy(() => import('../pages/diagnostics/PriceListPage'));
const ProcedureFormPage = lazy(() => import('../pages/diagnostics/ProcedureFormPage'));
const LabDashboardPage = lazy(() => import('../pages/diagnostics/LabDashboardPage'));
const LabWorklistPage = lazy(() => import('../pages/diagnostics/LabWorklistPage'));
const LabReferenceRangesPage = lazy(() => import('../pages/diagnostics/LabReferenceRangesPage'));
const LabOrderDetailPage = lazy(() => import('../pages/diagnostics/LabOrderDetailPage'));
const RadiologyPage = lazy(() => import('../pages/diagnostics/RadiologyPage'));
const DischargeSummaryEditPage = lazy(() => import('../pages/dischargeSummary/DischargeSummaryEditPage'));
const DischargeSummaryViewPage = lazy(() => import('../pages/dischargeSummary/DischargeSummaryViewPage'));

// Platform Portal — entirely separate from the hospital app above (own login, own
// session, own protected-route gate). Not nested under AppLayout: it has no hospital
// sidebar/nav, since a Platform Admin isn't scoped to any one hospital.
const PlatformLoginPage = lazy(() => import('../pages/platform/PlatformLoginPage'));
const PlatformDashboardPage = lazy(() => import('../pages/platform/PlatformDashboardPage'));
const PlatformSecuritySettingsPage = lazy(() => import('../pages/platform/PlatformSecuritySettingsPage'));
const CreateHospitalPage = lazy(() => import('../pages/platform/CreateHospitalPage'));
const PlatformBackupsPage = lazy(() => import('../pages/platform/PlatformBackupsPage'));
const HospitalFeaturesPage = lazy(() => import('../pages/platform/HospitalFeaturesPage'));

const shellFallback = (
  <div className="flex min-h-screen items-center justify-center text-sm text-muted-foreground">Loading…</div>
);

const withSuspense = (element: React.ReactNode) => <Suspense fallback={shellFallback}>{element}</Suspense>;

// Dashboard, Settings, Reception & Registration, and Patient Enquiry are the
// nav leaves with a real page — every other leaf renders the shared
// PlaceholderPage generated from the nav config, keeping that config the
// single source of truth for the sidebar.
const specialPages: Record<string, React.ReactNode> = {
  '/dashboard': withSuspense(<DashboardPage />),
  // Not a doctor's sign-in: patients are registered at the front desk (ADR-150).
  '/patients/registration': <BlockedForRoles roles={['doctor']}>{withSuspense(<PatientRegistrationHubPage />)}</BlockedForRoles>,
  '/patients/enquiry': withSuspense(<PatientsListPage />),
  '/support/inventory': withSuspense(<ProductsListPage />),
  '/admin/hr': withSuspense(<HrHubPage />),
  '/clinical/opd': withSuspense(<OpdPage />),
  '/clinical/ipd': withSuspense(<IpdDashboardPage />),
  '/pharmacy': withSuspense(<PharmacyDashboardPage />),
  '/diagnostics/lab': withSuspense(<CentralLaboratoryHubPage />),
};

// '/finance/accounts' is deliberately excluded from specialPages above and handled by
// financeRoutes' own RequirePermissionRoute-wrapped entry instead — see financeRoutes'
// comment for why (it used to leak through here with no permission gate). '/diagnostics/
// lab/dashboard' (this nav leaf's own path) is excluded the same way, handled by
// labWorkflowRoutes' own RequireFeatureRoute/RequirePermissionRoute-wrapped entry below —
// unlike the pre-existing hub pages (e.g. '/diagnostics/lab', '/pharmacy'), which rely on
// nav-level filtering alone with no route-level guard, every Laboratory Workflow page
// (dashboard included) gets a real guard since this is a brand-new module surface.
// '/documents' and '/reports' joined this set in ADR-074's security-review follow-up — both
// previously relied on nav-level filtering alone, and '/reports' specifically exposed a full
// patient PII export (Excel/PDF) with zero permission gate at all. See documentsRoutes/
// patientReportsRoutes below.
// '/admin/settings', '/engagement/programmes' and '/engagement/messages' joined in ADR-123, so
// a role without those menus (e.g. Receptionist) can't reach them by URL either — see
// adminAndEngagementRoutes below.
const routeGatedLeafPaths = new Set([
  '/finance/accounts',
  '/diagnostics/lab/dashboard',
  '/diagnostics/radiology',
  '/documents',
  '/admin/activity-log',
  '/admin/cloud-sync',
  '/admin/settings',
  '/engagement/programmes',
  '/engagement/messages',
]);

// Document Management — no longer a sidebar item; reachable from TopHeader's Documents icon. Route-gated via
// RequirePermissionRoute using the nav leaf's own permission ('records-compliance',
// config/navigation.ts), matching DocumentsController's actual server-side check
// ('records-compliance.view') — previously relied on nav-level filtering alone.
const documentsRoutes = [
  {
    element: <RequirePermissionRoute permission="records-compliance.view" />,
    children: [{ path: 'documents', element: withSuspense(<DocumentManagementPage />) }],
  },
];

// Patient Reports moved into Accounts and Finance (ADR-151): see accountsTabPages below. Its old
// '/reports' address redirects there (LEGACY_ACCOUNTS_REDIRECTS).

// Activity Log (HMS.Modules.ActivityLog) — read-only audit trail. Route-gated at
// 'identity-administration.view', matching ActivityLogsController's actual server-side check.
const activityLogRoutes = [
  {
    // ADR-236 (was ADR-150's Super Admin sign-in only): the role's Activity Log switch, which a
    // Super Admin's sign-in always holds — the same rule as ActivityLogsController.
    element: <RequirePermissionRoute permission={ACTIVITY_LOG_SWITCH} />,
    children: [{ path: 'admin/activity-log', element: withSuspense(<ActivityLogPage />) }],
  },
];

// Cloud Sync (HMS.Modules.Sync, ADR-133) — monitoring of the local server's offline-first sync
// to the cloud. Route-gated at 'identity-administration.view', matching SyncMonitorController's
// server-side read check; its actions additionally need '.edit' on the server. Also behind the
// "cloud-sync" tenant feature (ADR-145) a Platform Admin can switch off.
const cloudSyncRoutes = [
  {
    element: <RequirePermissionRoute permission="identity-administration.view" />,
    children: [featureRoutes('cloud-sync', [{ path: 'admin/cloud-sync', element: withSuspense(<CloudSyncPage />) }])],
  },
];

// Settings, Programmes & Calendar, and Messages & Notifications (ADR-123) — each gated on its
// own nav leaf's permission, so they now match the sidebar instead of opening for anyone with
// the URL. The header's Notifications bell is separate and stays open to every user.
const adminAndEngagementRoutes = [
  {
    // ADR-150: Settings is a Super Admin's sign-in — and, since ADR-176, a Receptionist's once the
    // Super Admin shows them a Hospital Reference Data card (they then see only that card here).
    // ADR-236: also a role with any Settings page's switch, which sees those pages' cards only.
    element: <RequireReferenceDataAccess switchKeys={ALL_SETTINGS_SWITCHES} />,
    children: [
      {
        element: <RequireAnyPermissionRoute permissions={['identity-administration.view', ...ALL_SETTINGS_SWITCHES]} />,
        children: [{ path: 'admin/settings', element: withSuspense(<SettingsPage />) }],
      },
    ],
  },
  {
    element: <RequirePermissionRoute permission="engagement.view" />,
    children: [
      { path: 'engagement/programmes', element: withSuspense(<CalendarEventsPage />) },
      { path: 'engagement/messages', element: withSuspense(<MessagesAndNotificationsPage />) },
    ],
  },
];

// ADR-235: each of these menu pages also checks its menu's feature and '.view' permission — the
// rules the sidebar already uses — so an address typed where the menu isn't shown (OPD, HR, IPD,
// Pharmacy, Hospital Inventory, the Central Laboratory hub…) says "not available" or "no
// permission" instead of opening the page frame with every request refused.
// Hospital Inventory's product list is read on pharmacy.view (ProductsController), and Pharmacy
// Setup links to it, so that page checks pharmacy.view rather than its menu's support-services.view.
const leafPagePermission: Record<string, string> = { '/support/inventory': 'pharmacy.view' };
const moduleRoutes: RouteObject[] = getAllLeaves()
  .filter((leaf) => !routeGatedLeafPaths.has(leaf.path))
  .map((leaf): RouteObject => {
    let route: RouteObject = {
      path: leaf.path.slice(1),
      element: specialPages[leaf.path] ?? <PlaceholderPage title={leaf.label} description={leaf.description} icon={leaf.icon} />,
    };
    const permission = leafPagePermission[leaf.path] ?? (leaf.permission && `${leaf.permission}.view`);
    if (permission) route = { element: <RequirePermissionRoute permission={permission} />, children: [route] };
    if (leaf.feature) route = { element: <RequireFeatureRoute feature={leaf.feature} />, children: [route] };
    return route;
  });

// Users (HMS.Modules.Identity) is the one reference module with a real,
// API-integrated UI — reachable from the Settings page ("User Accounts"),
// rendered inside the same AppLayout shell as every other module.
const userRoutes = [
  { path: 'users', element: withSuspense(<UsersListPage />) },
  { path: 'users/new', element: withSuspense(<UserCreatePage />) },
  { path: 'users/:id', element: withSuspense(<UserViewPage />) },
  { path: 'users/:id/edit', element: withSuspense(<UserEditPage />) },
];

// Patients (HMS.Modules.Patients) — New Patient Registration, the MVP core-form slice of
// docs/PatientRegistrationModule.md (see docs/DecisionLog.md for what's deferred). The
// landing hub ('patients/registration') and 'patients/enquiry' are already wired via
// specialPages above; these cover the create/view/edit sub-routes, mirroring userRoutes' shape.
const patientRoutes = [
  { path: 'patients/registration/new', element: <BlockedForRoles roles={['doctor']}>{withSuspense(<PatientRegistrationCreatePage />)}</BlockedForRoles> },
  // ADR-235: a patient's own pages need patient-management.view, so without it they say "no
  // permission" rather than waiting on "Loading patient…" for a patient the server won't send.
  {
    element: <RequirePermissionRoute permission="patient-management.view" />,
    children: [
      { path: 'patients/registration/:id', element: withSuspense(<PatientViewPage />) },
      { path: 'patients/registration/:id/edit', element: withSuspense(<PatientEditPage />) },
      { path: 'patients/registration/:id/visits/new', element: withSuspense(<PatientRecordVisitPage />) },
    ],
  },
  // Bulk Excel import (Super Admin only — gated in-page via RequirePermission, same as every
  // other patients/* route here; entry point lives on PatientRegistrationHubPage, not the main
  // sidebar). ':batchId' is optional in effect (two routes, one element) so a fresh upload and
  // viewing an existing batch from Import History share the same review screen.
  // Also behind the "patients.bulk-import" tenant feature (ADR-145) a Platform Admin can switch off.
  featureRoutes('patients.bulk-import', [
    { path: 'patients/import', element: withSuspense(<PatientBulkImportPage />) },
    { path: 'patients/import/:batchId', element: withSuspense(<PatientBulkImportPage />) },
    { path: 'patients/import-history', element: withSuspense(<PatientImportHistoryPage />) },
  ]),
];

// Roles Management (UI-only, mock data — no backend module yet) — reachable from the
// Settings page ("Roles & Permissions"), mirroring how Users is wired in above.
const roleRoutes = [
  { path: 'admin/roles', element: withSuspense(<RolesListPage />) },
  { path: 'admin/roles/new', element: withSuspense(<RoleFormPage mode="create" />) },
  { path: 'admin/roles/:id', element: withSuspense(<RoleFormPage mode="view" />) },
  { path: 'admin/roles/:id/edit', element: withSuspense(<RoleFormPage mode="edit" />) },
];

// Theme & Branding — reachable from the Settings page ("System Configuration"). Route-gated
// via RequirePermissionRoute since ProtectedRoute alone only checks authentication, not
// permission — mirrors mastersRoutes' exact reasoning/permission choice below (both are
// Settings-page items reusing 'identity-administration', config/navigation.ts's "Roles,
// Users & Settings" category). The backend's PUT/logo-upload actions independently require
// 'identity-administration.edit' (BrandingController.cs, ADR-074) — this route guard is the
// same view-grain hint mastersRoutes uses, not the real enforcement boundary.
// Each Settings page is also behind its own tenant feature (ADR-145), so a Platform Admin can
// switch it off for a hospital; the backend refuses its save endpoint too.
// ADR-236 (was ADR-150's Super Admin sign-in only): each page opens with its own switch on the
// Roles page, which a Super Admin's sign-in always holds; the switch also lets the role save it
// (the backend takes the switch or identity-administration.edit).
const brandingRoutes = [
  {
    element: <RequirePermissionRoute permission={SETTINGS_SWITCHES.branding} />,
    children: [
      featureRoutes('settings.branding', [
        { path: 'admin/settings/branding', element: withSuspense(<BrandingSettingsPage />) },
      ]),
    ],
  },
  {
    // Reports visibility (ADR-120) — stored on the same branding row.
    element: <RequirePermissionRoute permission={SETTINGS_SWITCHES.reportsVisibility} />,
    children: [
      featureRoutes('settings.reports-visibility', [
        { path: 'admin/settings/reports-visibility', element: withSuspense(<ReportVisibilitySettingsPage />) },
      ]),
    ],
  },
  {
    // Patient Registration Fields (ADR-135) — stored by the Patients module.
    element: <RequirePermissionRoute permission={SETTINGS_SWITCHES.patientFields} />,
    children: [
      featureRoutes('settings.patient-fields', [
        { path: 'admin/settings/patient-registration-fields', element: withSuspense(<PatientFieldSettingsPage />) },
      ]),
    ],
  },
  {
    // Billing Approvals (ADR-136) — stored by the Billing module.
    element: <RequirePermissionRoute permission={SETTINGS_SWITCHES.billingApprovals} />,
    children: [
      featureRoutes('settings.billing-approvals', [
        { path: 'admin/settings/billing-approvals', element: withSuspense(<BillingApprovalSettingsPage />) },
      ]),
    ],
  },
];

// Database Backup — its own switch, like brandingRoutes above; TenantBackupsController checks
// the same switch (or a Super Admin's sign-in) on every action, so this guard matches it.
const backupRoutes = [
  {
    // ADR-236: the role's Backup switch (TenantBackupsController checks the same).
    element: <RequirePermissionRoute permission={SETTINGS_SWITCHES.backup} />,
    children: [featureRoutes('settings.backup', [{ path: 'admin/settings/backup', element: withSuspense(<BackupSettingsPage />) }])],
  },
];

// Masters (Reference Data) — reachable from the Settings page ("Master Data"). One generic
// list/form pair driven by an :entityKey route param covers all ~16 entities from
// docs/03_Masters_ERD instead of per-entity page code. Route-gated via RequirePermissionRoute
// (mirrors hrRoutes/ipdRoutes' reasoning below) since Settings' own nav-level permission
// filter only hides the sidebar link — it doesn't stop a direct URL visit from reaching
// reference-data CRUD. Uses Settings' own leaf permission ('identity-administration',
// config/navigation.ts — "Roles & permissions, master data, and system configuration").
// The hub itself is also behind the "settings.reference-data" tenant feature (ADR-145). The
// entity pages are not: other modules open them directly (a consultant from the Price List or
// the doctor search, suppliers from Pharmacy Setup), and the masters APIs feed dropdowns all
// over the app, so switching the hub off hides the browse-everything screen, not those flows.
const mastersRoutes = [
  {
    // ADR-236: or the role's Hospital Reference Data switch.
    element: <RequireAnyPermissionRoute permissions={['identity-administration.view', ...ALL_REFERENCE_DATA_SWITCHES]} />,
    children: [
      // The hub is a Settings page: a Super Admin's sign-in (ADR-150), a Receptionist's for the
      // cards the Super Admin switches on for them (ADR-176), and a role with the Hospital
      // Reference Data switch, which sees every card (ADR-236).
      { element: <RequireReferenceDataAccess switchKeys={ALL_REFERENCE_DATA_SWITCHES} />, children: [featureRoutes('settings.reference-data', [{ path: 'admin/masters', element: withSuspense(<MastersHubPage />) }])] },
      {
        // ADR-240: each master opens with its own card's switch.
        element: <RequireMasterEntityAccess />,
        children: [
          { path: 'admin/masters/:entityKey', element: withSuspense(<MasterListPage />) },
          { path: 'admin/masters/:entityKey/new', element: withSuspense(<MasterFormPage mode="create" />) },
          { path: 'admin/masters/:entityKey/:id', element: withSuspense(<MasterFormPage mode="view" />) },
          { path: 'admin/masters/:entityKey/:id/edit', element: withSuspense(<MasterFormPage mode="edit" />) },
        ],
      },
    ],
  },
];

// Products (HMS.Modules.Products) — core Product CRUD, reachable from the "Hospital
// Inventory Management" nav leaf ('support/inventory', wired via specialPages above). Sub-
// resources (batches, barcodes, images, prices, tax mappings) are a future pass — see
// ProductDetails.tsx's "coming soon" section. Mirrors userRoutes' shape. Route-gated via
// RequireFeatureRoute (Tenant Feature/Module Management) since the nav-level feature filter
// alone doesn't block direct URL access — mirrors hrRoutes'/ipdRoutes' own reasoning below.
const productRoutes = [
  {
    element: <RequireFeatureRoute feature="products" />,
    children: [
      { path: 'support/inventory/new', element: withSuspense(<ProductCreatePage />) },
      { path: 'support/inventory/:id', element: withSuspense(<ProductViewPage />) },
      { path: 'support/inventory/:id/edit', element: withSuspense(<ProductEditPage />) },
    ],
  },
];

// Finance & Billing — backed by the real HMS.Modules.Billing module (mock-data era is over;
// this comment used to say otherwise). Route-gated via RequirePermissionRoute (mirrors
// hrRoutes/ipdRoutes' reasoning below), using the nav leaf's own permission ('finance-billing',
// config/navigation.ts). Includes the landing hub ('finance/accounts') itself, unlike
// hrRoutes/ipdRoutes — that path used to be wired through specialPages/moduleRoutes with no
// guard at all, so it's defined here instead (see routeGatedLeafPaths above) rather than left
// exposed the way HR's/IPD's own hub pages still are.
//
// The landing page is a hub of Accounts categories (ADR-134) — OP, IP, Pharmacy and Lab — and
// every tab of every category is its own route, built from accountsCategories.ts so the tab
// bars and the routes can't drift apart. A category behind a tenant module (IP, Pharmacy) is
// also wrapped in RequireFeatureRoute. A report Settings → Reports Visibility can hide (ADR-120)
// is wrapped in RequireAccountsReportRoute; a hidden one's URL lands on its category's first
// tab. The URLs from before the categories redirect to their new homes.
const accountsTabPages: Record<AccountsTabId, React.ReactNode> = {
  recentBills: <InvoiceLedgerPage />,
  allInvoices: <AllInvoicesPage />,
  revertRequests: <RevertRequestsPage />,
  discountRequests: <DiscountRequestsPage />,
  incomeExpense: <IncomeExpenseReportPage />,
  opReport: <ProfitReportPage />,
  dayWiseProfit: <DayWiseProfitReportPage />,
  collectionSummary: <CollectionSummaryReportPage />,
  cancelledBills: <CancelledBillsReportPage />,
  consultant: <ConsultantReportPage />,
  pharmacyBills: <PharmacyBillsPage />,
  pharmacyReport: <PharmacyFinanceReportPage />,
  laboratory: <LaboratoryReportPage />,
  labCollection: <LabCollectionReportPage />,
  radiology: <RadiologyReportPage />,
  // Its API needs patient-management.view (PatientsController), which a finance-only role may lack.
  patientReports: (
    <RequirePermission permission="patient-management.view">
      <PatientReportsPage />
    </RequirePermission>
  ),
};

/** The page of each sub-report of a tab with a sub-menu: OP Report's (ADR-155), Profit
 * Report's (ADR-160) and OP Collection Summary's (ADR-164). */
const accountsSubReportPages: Partial<Record<AccountsTabId, (subReport: OpReportKey) => React.ReactNode>> = {
  opReport: (subReport) => <ProfitReportPage key={subReport} subReport={subReport} />,
  dayWiseProfit: (subReport) => <DayWiseProfitReportPage key={subReport} subReport={subReport} />,
  collectionSummary: (subReport) => <CollectionSummaryReportPage key={subReport} subReport={subReport} />,
};

/** A tab with a sub-menu gets one route per sub-report. The key gives each its own page state
 * (the page number, the folded rows), since React would otherwise reuse one page across them. */
function accountsTabRoutes(category: AccountsCategoryConfig, tab: AccountsTab): RouteObject[] {
  const subReportPage = accountsSubReportPages[tab.id];
  if (!tab.subTabs || !subReportPage) return [{ path: accountsPath(category.key, tab.path).slice(1), element: withSuspense(accountsTabPages[tab.id]) }];
  return tab.subTabs.map((subTab) => ({
    path: accountsPath(category.key, subTabPath(tab, subTab)).slice(1),
    element: withSuspense(subReportPage(subTab.key)),
  }));
}

const accountsCategoryRoutes: RouteObject[] = ACCOUNTS_CATEGORIES.map((category) => {
  const categoryRoute: RouteObject = {
    element: <AccountsCategoryRoute category={category.key} />,
    children: category.tabs.map((tab): RouteObject => {
      // Every tab has the guard since a role can turn any of them off (ADR-233).
      return { element: <RequireAccountsReportRoute tab={tab} />, children: accountsTabRoutes(category, tab) };
    }),
  };
  return category.feature ? { element: <RequireFeatureRoute feature={category.feature} />, children: [categoryRoute] } : categoryRoute;
});

const financeRoutes: RouteObject[] = [
  {
    element: <RequirePermissionRoute permission="finance-billing.view" />,
    children: [
      { path: 'finance/accounts', element: withSuspense(<AccountsHubPage />) },
      ...accountsCategoryRoutes,
      ...LEGACY_ACCOUNTS_REDIRECTS.map(([from, to]) => ({ path: from.slice(1), element: <Navigate to={to} replace /> })),
      { path: 'finance/accounts/new', element: withSuspense(<InvoiceCreatePage />) },
      // The same billing page opened from Reception & Registration's Billing card, under
      // Reception's own address so the sidebar keeps Reception highlighted (RECEPTION_BILLING_PATH).
      { path: RECEPTION_BILLING_PATH.slice(1), element: withSuspense(<InvoiceCreatePage />) },
      { path: 'finance/accounts/:id', element: withSuspense(<InvoiceDetailPage />) },
    ],
  },
];

// Human Resource Management — Duty Roster (HMS.Modules.HR), reachable from the '/admin/hr'
// nav leaf (wired via specialPages above). Route-gated via RequirePermissionRoute since the
// nav-level permission filter alone doesn't block direct URL access — mirrors the nav leaf's
// own 'workforce-admin' permission (config/navigation.ts). Nested inside RequireFeatureRoute
// (Tenant Feature/Module Management) so a tenant without the "hr" module can't reach these
// routes either, even with the right RBAC permission — combines both checks, outer-to-inner.
/** Routes behind one tenant feature (ADR-145) — e.g. one HR area a Platform Admin can switch off
 * on its own. Like RequireFeatureRoute everywhere else, a hint: the API enforces it too. */
function featureRoutes(feature: string, children: RouteObject[]): RouteObject {
  return { element: <RequireFeatureRoute feature={feature} />, children };
}

const hrRoutes = [
  {
    element: <RequireFeatureRoute feature="hr" />,
    children: [
      {
        element: <RequirePermissionRoute permission="workforce-admin.view" />,
        children: [
          // ADR-241: an HR card turned off for the role (Roles page → HR) closes its pages too.
          {
            element: <RequireHrCardRoute />,
            children: [
          featureRoutes('hr.shifts', [
            { path: 'admin/hr/shifts', element: withSuspense(<ShiftsListPage />) },
            { path: 'admin/hr/shifts/new', element: withSuspense(<ShiftCreatePage />) },
            { path: 'admin/hr/shifts/:id', element: withSuspense(<ShiftViewPage />) },
            { path: 'admin/hr/shifts/:id/edit', element: withSuspense(<ShiftEditPage />) },
          ]),
          featureRoutes('hr.staff-availability', [
            { path: 'admin/hr/staff-availability', element: withSuspense(<StaffAvailabilityListPage />) },
            { path: 'admin/hr/staff-availability/new', element: withSuspense(<StaffAvailabilityCreatePage />) },
            { path: 'admin/hr/staff-availability/:id', element: withSuspense(<StaffAvailabilityViewPage />) },
            { path: 'admin/hr/staff-availability/:id/edit', element: withSuspense(<StaffAvailabilityEditPage />) },
          ]),
          featureRoutes('hr.weekly-rosters', [
            { path: 'admin/hr/weekly-rosters', element: withSuspense(<WeeklyRostersListPage />) },
            { path: 'admin/hr/weekly-rosters/new', element: withSuspense(<WeeklyRosterCreatePage />) },
            { path: 'admin/hr/weekly-rosters/:id', element: withSuspense(<WeeklyRosterViewPage />) },
            { path: 'admin/hr/weekly-rosters/:id/edit', element: withSuspense(<WeeklyRosterEditPage />) },
          ]),
          featureRoutes('hr.shift-assignments', [
            { path: 'admin/hr/shift-assignments', element: withSuspense(<ShiftAssignmentsListPage />) },
            { path: 'admin/hr/shift-assignments/new', element: withSuspense(<ShiftAssignmentCreatePage />) },
            { path: 'admin/hr/shift-assignments/:id', element: withSuspense(<ShiftAssignmentViewPage />) },
            { path: 'admin/hr/shift-assignments/:id/edit', element: withSuspense(<ShiftAssignmentEditPage />) },
          ]),
          featureRoutes('hr.shift-swap-requests', [
            { path: 'admin/hr/shift-swap-requests', element: withSuspense(<ShiftSwapRequestsListPage />) },
            { path: 'admin/hr/shift-swap-requests/new', element: withSuspense(<ShiftSwapRequestCreatePage />) },
            { path: 'admin/hr/shift-swap-requests/:id', element: withSuspense(<ShiftSwapRequestViewPage />) },
            { path: 'admin/hr/shift-swap-requests/:id/edit', element: withSuspense(<ShiftSwapRequestEditPage />) },
          ]),
          featureRoutes('hr.monthly-calendar', [
            { path: 'admin/hr/monthly-calendar', element: withSuspense(<MonthlyRosterCalendarPage />) },
          ]),
          featureRoutes('hr.dashboard', [{ path: 'admin/hr/dashboard', element: withSuspense(<HrDashboardPage />) }]),
          featureRoutes('hr.employees', [
            { path: 'admin/hr/employees', element: withSuspense(<EmployeesListPage />) },
            { path: 'admin/hr/employees/new', element: withSuspense(<EmployeeCreatePage />) },
            { path: 'admin/hr/employees/:id', element: withSuspense(<EmployeeViewPage />) },
            { path: 'admin/hr/employees/:id/edit', element: withSuspense(<EmployeeEditPage />) },
          ]),
          featureRoutes('hr.attendance', [{ path: 'admin/hr/attendance', element: withSuspense(<AttendanceListPage />) }]),
          featureRoutes('hr.leave-types', [{ path: 'admin/hr/leave-types', element: withSuspense(<LeaveTypesListPage />) }]),
          featureRoutes('hr.leave-requests', [
            { path: 'admin/hr/leave-requests', element: withSuspense(<LeaveRequestsListPage />) },
          ]),
            ],
          },
        ],
      },
    ],
  },
];

// In Patient Department (HMS.Modules.IPD), reachable from the '/clinical/ipd' nav leaf
// (wired via specialPages above). Route-gated via RequirePermissionRoute since the nav-level
// permission filter alone doesn't block direct URL access — mirrors hrRoutes' reasoning, using
// IPD's own nav leaf permission ('clinical-care', config/navigation.ts). Nested inside
// RequireFeatureRoute (Tenant Feature/Module Management) the same way hrRoutes is.
const ipdRoutes = [
  {
    element: <RequireFeatureRoute feature="ipd" />,
    children: [
      {
        element: <RequirePermissionRoute permission="clinical-care.view" />,
        children: [
          { path: 'clinical/ipd/wards', element: withSuspense(<WardsListPage />) },
          { path: 'clinical/ipd/wards/new', element: withSuspense(<WardCreatePage />) },
          { path: 'clinical/ipd/wards/:id/edit', element: withSuspense(<WardEditPage />) },
          { path: 'clinical/ipd/beds', element: withSuspense(<BedsListPage />) },
          { path: 'clinical/ipd/beds/new', element: withSuspense(<BedCreatePage />) },
          { path: 'clinical/ipd/beds/:id/edit', element: withSuspense(<BedEditPage />) },
          { path: 'clinical/ipd/bed-occupancy', element: withSuspense(<BedOccupancyPage />) },
          { path: 'clinical/ipd/admissions', element: withSuspense(<AdmissionsListPage />) },
          { path: 'clinical/ipd/admissions/new', element: withSuspense(<AdmissionCreatePage />) },
          { path: 'clinical/ipd/admissions/:id', element: withSuspense(<AdmissionViewPage />) },
        ],
      },
    ],
  },
];

// Pharmacy (HMS.Modules.Pharmacy), reachable from the '/pharmacy' nav leaf (wired via
// specialPages above). Route-gated via RequirePermissionRoute since the nav-level
// permission filter alone doesn't block direct URL access — mirrors ipdRoutes' reasoning,
// using Pharmacy's own nav leaf permission ('pharmacy', config/navigation.ts). Nested inside
// RequireFeatureRoute (Tenant Feature/Module Management) the same way ipdRoutes is. No
// PUT/DELETE anywhere on the backend — every list is append-only history, so no edit routes.
const pharmacyRoutes = [
  {
    element: <RequireFeatureRoute feature="pharmacy" />,
    children: [
      // Raising an indent is ward work: it needs clinical-care rights, not pharmacy ones, so
      // it sits outside the pharmacy.view gate. The API checks the permission itself.
      { path: 'pharmacy/indents/new', element: withSuspense(<PharmacyIndentEntryPage />) },
      {
        element: <RequirePermissionRoute permission="pharmacy.view" />,
        children: [
          { path: 'pharmacy/stock-receipts', element: withSuspense(<StockReceiptsListPage />) },
          { path: 'pharmacy/stock-receipts/new', element: withSuspense(<StockReceiptCreatePage />) },
          { path: 'pharmacy/dispenses', element: withSuspense(<DispensesListPage />) },
          { path: 'pharmacy/dispenses/new', element: withSuspense(<DispenseCreatePage />) },
          { path: 'pharmacy/stock-ledger', element: withSuspense(<StockLedgerPage />) },
          { path: 'pharmacy/stores', element: withSuspense(<StoresPage />) },
          { path: 'pharmacy/purchases', element: withSuspense(<PurchasesListPage />) },
          { path: 'pharmacy/purchases/new', element: withSuspense(<PurchaseEntryPage />) },
          { path: 'pharmacy/purchases/:id', element: withSuspense(<PurchaseDetailPage />) },
          { path: 'pharmacy/import', element: withSuspense(<PharmacyImportPage />) },
          { path: 'pharmacy/setup', element: withSuspense(<PharmacySetupPage />) },
          { path: 'pharmacy/counter', element: withSuspense(<PharmacyCounterPage />) },
          { path: 'pharmacy/sales', element: withSuspense(<PharmacySalesListPage />) },
          { path: 'pharmacy/sales/:id', element: withSuspense(<PharmacySaleDetailPage />) },
          { path: 'pharmacy/settings', element: withSuspense(<PharmacySettingsPage />) },
          { path: 'pharmacy/reorder', element: withSuspense(<PharmacyReorderPage />) },
          { path: 'pharmacy/purchase-orders', element: withSuspense(<PharmacyPurchaseOrdersListPage />) },
          { path: 'pharmacy/purchase-orders/new', element: withSuspense(<PharmacyPurchaseOrderPage />) },
          { path: 'pharmacy/purchase-orders/:id', element: withSuspense(<PharmacyPurchaseOrderPage />) },
          { path: 'pharmacy/purchase-returns', element: withSuspense(<PharmacyPurchaseReturnsListPage />) },
          { path: 'pharmacy/purchase-returns/new', element: withSuspense(<PharmacyPurchaseReturnEntryPage />) },
          { path: 'pharmacy/suppliers', element: withSuspense(<PharmacySupplierAccountsPage />) },
          { path: 'pharmacy/prescriptions', element: withSuspense(<PharmacyPrescriptionQueuePage />) },
          { path: 'pharmacy/indents', element: withSuspense(<PharmacyIndentsPage />) },
          { path: 'pharmacy/adjustments', element: withSuspense(<PharmacyStockAdjustmentsPage />) },
          { path: 'pharmacy/transfers', element: withSuspense(<PharmacyStockTransfersPage />) },
          { path: 'pharmacy/stock-counts', element: withSuspense(<PharmacyStockCountPage />) },
          { path: 'pharmacy/stock-counts/:id', element: withSuspense(<PharmacyStockCountPage />) },
          { path: 'pharmacy/expiry', element: withSuspense(<PharmacyExpiryPage />) },
          { path: 'pharmacy/registers', element: withSuspense(<PharmacyRegistersPage />) },
          { path: 'pharmacy/stock', element: withSuspense(<PharmacyCurrentStockPage />) },
          { path: 'pharmacy/reports', element: withSuspense(<PharmacyReportsPage />) },
        ],
      },
    ],
  },
];

// Central Laboratory (HMS.Modules.Masters' Diagnostic* entities), reachable from the
// '/diagnostics/lab' nav leaf (wired via specialPages above — the hub itself). Route-gated via
// RequirePermissionRoute since the nav-level permission filter alone doesn't block direct URL
// access — mirrors pharmacyRoutes' reasoning, using the nav leaf's own permission
// ('diagnostics', config/navigation.ts) at the '.view' grain the controllers actually check.
// Nested inside RequireFeatureRoute (Tenant Feature/Module Management) the same way
// pharmacyRoutes is, using the nav leaf's own feature ('central-laboratory').
const diagnosticsRoutes = [
  {
    element: <RequireFeatureRoute feature="central-laboratory" />,
    children: [
      {
        element: <RequirePermissionRoute permission="diagnostics.view" />,
        children: [
          { path: 'diagnostics/lab/categories', element: withSuspense(<DiagnosticCategoriesListPage />) },
          { path: 'diagnostics/lab/external-labs', element: withSuspense(<ExternalLabsListPage />) },
          // ADR-140: the Price List replaced the separate services and packages lists — the old
          // addresses open its matching tab, so bookmarks keep working.
          { path: 'diagnostics/lab/services', element: <Navigate to="/diagnostics/price-list?tab=lab" replace /> },
          { path: 'diagnostics/lab/services/new', element: withSuspense(<DiagnosticServiceCreatePage />) },
          { path: 'diagnostics/lab/services/:id/edit', element: withSuspense(<DiagnosticServiceEditPage />) },
          { path: 'diagnostics/lab/packages', element: <Navigate to="/diagnostics/price-list?tab=packages" replace /> },
          { path: 'diagnostics/lab/packages/new', element: withSuspense(<DiagnosticPackageCreatePage />) },
          { path: 'diagnostics/lab/packages/:id', element: withSuspense(<LabPackageDetailPage />) },
          // ADR-169: a procedure's own screen (doctor's share, running cost, profit), from the
          // Price List's Procedures tab.
          { path: 'diagnostics/procedures/new', element: withSuspense(<ProcedureFormPage mode="create" />) },
          { path: 'diagnostics/procedures/:id/edit', element: withSuspense(<ProcedureFormPage mode="edit" />) },
          // ADR-140: every billable service's price and profit, in one place. The Super Admin sees
          // it all; the Receptionist — when the Super Admin has switched its card on (ADR-176) —
          // sees prices and doctor's shares only, read-only, no running cost or profit (ADR-174).
          { element: <RequireReferenceDataAccess item="price-list" switchKeys={[REFERENCE_DATA_SWITCHES['price-list']]} />, children: [{ path: 'diagnostics/price-list', element: withSuspense(<PriceListPage />) }] },
        ],
      },
    ],
  },
];

// Laboratory Workflow (HMS.Modules.Laboratory) — sample collection through result entry,
// verification, and report generation/release. Reachable from the '/diagnostics/lab/dashboard'
// nav leaf above and from a card on CentralLaboratoryHubPage. Route-gated via
// RequirePermissionRoute using the nav leaf's own permission ('diagnostics', config/
// navigation.ts) at the '.view' grain the controller actually checks — mirrors
// diagnosticsRoutes' own reasoning. Nested inside RequireFeatureRoute using the nav leaf's own
// feature ('laboratory') — deliberately a distinct key from diagnosticsRoutes' own
// 'central-laboratory': that one gates Masters' pre-existing diagnostics-admin catalog pages, a
// separate concern from this real backend workflow module (see FeatureCatalog.cs's own doc
// comment on the two keys).
const labWorkflowRoutes = [
  {
    element: <RequireFeatureRoute feature="laboratory" />,
    children: [
      {
        element: <RequirePermissionRoute permission="diagnostics.view" />,
        children: [
          { path: 'diagnostics/lab/dashboard', element: withSuspense(<LabDashboardPage />) },
          { path: 'diagnostics/lab/worklist', element: withSuspense(<LabWorklistPage />) },
          { path: 'diagnostics/lab/reference-ranges', element: withSuspense(<LabReferenceRangesPage />) },
          { path: 'diagnostics/lab/orders/:id', element: withSuspense(<LabOrderDetailPage />) },
        ],
      },
    ],
  },
];

// Radiology (HMS.Modules.Radiology) — patient X-ray images with an AI-drafted read, reached from
// the '/diagnostics/radiology' nav leaf. Guarded like labWorkflowRoutes: the 'radiology' tenant
// feature, then 'diagnostics.view' matching RadiologyAiController's server-side check.
const radiologyRoutes = [
  {
    element: <RequireFeatureRoute feature="radiology" />,
    children: [
      {
        element: <RequirePermissionRoute permission="diagnostics.view" />,
        children: [{ path: 'diagnostics/radiology', element: withSuspense(<RadiologyPage />) }],
      },
    ],
  },
];

// Discharge Summary (HMS.Modules.DischargeSummary) — reached from the Admission page's
// "Discharge Summary" action once Admission.Status is Discharged (AdmissionViewPage.tsx), not
// from a top-level nav item (no nav leaf exists for this MVP — see config/navigation.ts).
// Route-gated via RequirePermissionRoute using this module's own '.view' permission, nested
// inside RequireFeatureRoute (Tenant Feature/Module Management) using its own feature key
// ('discharge-summary') — mirrors ipdRoutes'/pharmacyRoutes' reasoning below.
const dischargeSummaryRoutes = [
  {
    element: <RequireFeatureRoute feature="discharge-summary" />,
    children: [
      {
        element: <RequirePermissionRoute permission="discharge-summary.view" />,
        children: [
          { path: 'clinical/ipd/admissions/:admissionId/discharge-summary', element: withSuspense(<DischargeSummaryViewPage />) },
          { path: 'clinical/ipd/admissions/:admissionId/discharge-summary/edit', element: withSuspense(<DischargeSummaryEditPage />) },
        ],
      },
    ],
  },
];

// OPD Consultation (HMS.Modules.OpdConsultation) — reached from the OPD Patient List's
// "Consult" action (OpdPatientListTable.tsx), not from a top-level nav item. No
// RequireFeatureRoute wrapper: unlike DischargeSummary, this module is Mandatory (see
// FeatureCatalog.Mandatory's own comment) since the existing "Consult" button now depends on
// it unconditionally, with no more placeholder fallback. Uses the same 'clinical-care'
// permission the OPD nav leaf itself already declares — this is additive clinical
// documentation for the same workflow, not a separate RBAC concern.
const opdConsultationRoutes = [
  {
    element: <RequirePermissionRoute permission="clinical-care.view" />,
    children: [{ path: 'clinical/opd/consultations/:consultationId', element: withSuspense(<OpdConsultationPage />) }],
  },
];

/** Every top-level route gets the friendly error screen, so an error anywhere below — including
 * a page file that went missing in a deploy (lib/staleBuild.ts) — lands on RouteErrorPage. */
function withRouteErrorPage(routes: RouteObject[]): RouteObject[] {
  return routes.map((route) => ({ errorElement: <RouteErrorPage />, ...route }));
}

export const router = createBrowserRouter(
  withRouteErrorPage([
    {
      path: '/login',
      element: withSuspense(<LoginPage />),
    },
    {
      path: '/platform/login',
      element: withSuspense(<PlatformLoginPage />),
    },
    {
      element: <PlatformProtectedRoute />,
      children: [
        { path: '/platform/dashboard', element: withSuspense(<PlatformDashboardPage />) },
        { path: '/platform/hospitals/new', element: withSuspense(<CreateHospitalPage />) },
        { path: '/platform/hospitals/:id/features', element: withSuspense(<HospitalFeaturesPage />) },
        { path: '/platform/security', element: withSuspense(<PlatformSecuritySettingsPage />) },
        { path: '/platform/backups', element: withSuspense(<PlatformBackupsPage />) },
      ],
    },
    {
      element: <ProtectedRoute />,
      children: [
        { path: '/change-password', element: withSuspense(<ChangePasswordPage />) },
        {
          path: '/',
          element: withSuspense(<AppLayout />),
          children: [
            { index: true, element: <Navigate to="/dashboard" replace /> },
            ...moduleRoutes,
            // Roles & Permissions and Users: a Super Admin's sign-in only (ADR-150, ADR-236).
            { element: <RequireSuperAdminRoute />, children: [...userRoutes, ...roleRoutes] },
            // The other Settings pages: each its own switch (ADR-236).
            ...brandingRoutes,
            ...backupRoutes,
            ...patientRoutes,
            ...mastersRoutes,
            ...productRoutes,
            ...financeRoutes,
            ...hrRoutes,
            ...ipdRoutes,
            ...pharmacyRoutes,
            ...diagnosticsRoutes,
            ...labWorkflowRoutes,
            ...radiologyRoutes,
            ...dischargeSummaryRoutes,
            ...opdConsultationRoutes,
            ...documentsRoutes,
            ...activityLogRoutes,
            ...cloudSyncRoutes,
            ...adminAndEngagementRoutes,
          ],
        },
      ],
    },
    {
      path: '*',
      element: <Navigate to="/dashboard" replace />,
    },
  ]),
  // Matches Vite's configured `base` (see vite.config.ts) — '/' locally, '/<repo>/' on
  // GitHub Pages — so route paths don't need the subpath baked into every href.
  { basename: import.meta.env.BASE_URL },
);
