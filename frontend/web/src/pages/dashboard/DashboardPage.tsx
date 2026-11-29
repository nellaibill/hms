import { LayoutDashboard } from 'lucide-react';
import { PageBanner } from '@/components/PageBanner';
import { FrontDeskDashboard } from '@/features/dashboard/components/FrontDeskDashboard';
import { TodayProfitCard } from '@/features/dashboard/components/TodayProfitCard';
import { useCanViewProfit } from '@/features/auth/useCanViewProfit';
import { MiniCalendarCard } from '@/features/dashboard/components/MiniCalendarCard';
import { MonthlyCensusChart } from '@/features/dashboard/components/MonthlyCensusChart';
import { NotificationsCard } from '@/features/dashboard/components/NotificationsCard';
import { PresentHrCard } from '@/features/dashboard/components/PresentHrCard';
import {
  MonthlyRevenueChart,
  RevenueByServiceChart,
} from '@/features/dashboard/components/RevenueCharts';
import { SectionHeader } from '@/features/dashboard/components/SectionHeader';
import { useAuth } from '@/features/auth/AuthContext';
import { serverNow } from '@/lib/hospitalTime';

// Today in India by the server's clock (ADR-147), worked out when the page draws.
const todayLabel = () =>
  serverNow().toLocaleDateString('en-IN', {
    weekday: 'long',
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  });

export default function DashboardPage() {
  const { hasPermission, hasFeature, user } = useAuth();
  // ADR-129: a receptionist's sign-in (validated against their role at login) gets today's
  // front-desk figures instead of the monthly executive charts.
  const isFrontDesk = user?.role === 'receptionist';
  const canViewPatients = hasPermission('patient-management.view');
  // IP admissions come from the IPD module — only shown to viewers who can see IPD.
  const canViewIpd = hasPermission('clinical-care.view') && hasFeature('ipd');
  const canViewFinance = hasPermission('finance-billing.view');
  // Today's Profit is the Super Admin's alone (ADR-157), whatever finance permissions a role has.
  const canViewProfit = useCanViewProfit();
  // Present HR reads the HR Dashboard's figures, which a Platform Admin can switch off (ADR-145).
  const canViewWorkforce = hasPermission('workforce-admin.view') && hasFeature('hr.dashboard');
  return (
    <div className="flex flex-1 flex-col">
      <PageBanner
        icon={LayoutDashboard}
        title={isFrontDesk ? 'Front Desk Dashboard' : 'Executive Dashboard'}
        subtitle={
          isFrontDesk
            ? "Today's patients, doctors' queues, bills and collections."
            : 'Live overview across every department, updated in real time.'
        }
        rightActions={
          <span className="hidden rounded-full bg-page-banner-foreground/15 px-3 py-1 text-xs font-medium sm:inline-block">
            {todayLabel()}
          </span>
        }
      />

      {isFrontDesk ? (
        <FrontDeskDashboard />
      ) : (
        <div className="flex flex-1 flex-col gap-8 p-6 lg:p-8">
          {/* Section 1 — Statistical Data (patient census — hidden without patient-management.view) */}
          {canViewPatients && (
            <section>
              <SectionHeader
                title="Statistical Data"
                description={canViewIpd ? 'Monthly patient OP/IP census' : 'Monthly OP census'}
              />
              <div className="grid grid-cols-12 gap-5">
                <div className="col-span-12">
                  <MonthlyCensusChart showIp={canViewIpd} />
                </div>
              </div>
            </section>
          )}

          {/* ADR-142: today's OP profit by charge head, with a link to the Day-wise Profit report. */}
          {canViewFinance && canViewProfit && (
            <section>
              <SectionHeader title="Today's Profit" description="Today's OP and Emergency bills by charge head — revenue, consultant share, running cost and hospital profit" />
              <TodayProfitCard />
            </section>
          )}

          {/* Sections 2-3 — Finance charts, hidden without finance-billing.view (e.g. a Doctor
          shouldn't see hospital-wide revenue/expense figures on their landing page). */}
          {canViewFinance && (
            <section>
              <SectionHeader
                title="Revenue by Service"
                description="This month's billed revenue by service"
              />
              <div className="grid grid-cols-12 gap-5">
                <div className="col-span-12">
                  <RevenueByServiceChart />
                </div>
              </div>
            </section>
          )}

          {canViewFinance && (
            <section>
              <SectionHeader
                title="Month-wise Revenue"
                description="Hospital-wide billed revenue trend"
              />
              <div className="grid grid-cols-12 gap-5">
                <div className="col-span-12">
                  <MonthlyRevenueChart />
                </div>
              </div>
            </section>
          )}

          {/* Section 4 — Calendar, Notifications and Events (always visible — general-purpose, no module-specific permission) */}
          <section>
            <SectionHeader
              title="Calendar – Notifications and Events"
              description="This month's schedule and the latest alerts"
            />
            <div className="grid grid-cols-12 gap-5">
              <div className="col-span-12 lg:col-span-6">
                <MiniCalendarCard />
              </div>
              <div className="col-span-12 lg:col-span-6">
                <NotificationsCard />
              </div>
            </div>
          </section>

          {/* Section 5 — Present HR, hidden without workforce-admin.view */}
          {canViewWorkforce && (
            <section>
              <SectionHeader title="Present HR" description="Staff attendance today" />
              <div className="grid grid-cols-12 gap-5">
                <div className="col-span-12">
                  <PresentHrCard />
                </div>
              </div>
            </section>
          )}
        </div>
      )}
    </div>
  );
}
