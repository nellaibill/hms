import { Link, matchPath, NavLink, useLocation } from 'react-router-dom';
import { useAuth } from '@/features/auth/AuthContext';
import { useCanViewProfit } from '@/features/auth/useCanViewProfit';
import { usePendingDiscountCountQuery, usePendingRevertCountQuery } from '@/features/billing';
import { cn } from '@/lib/utils';
import { accountsPath, subTabPath, tabLandingPath, visibleAccountsTabs } from '../accountsCategories';
import { useAccountsReportVisibility } from '../useAccountsReportVisibility';
import { useAccountsCategory } from '../useAccountsCategory';

/** The tab bar of one Accounts and Finance category (ADR-134) — OP, IP, Pharmacy or Lab, read
 * from the route the page sits under. Each tab is its own route, so any of them can be linked
 * or bookmarked directly. A report tab shows only once Settings → Reports Visibility turns it on
 * (ADR-120), and a tab that shows profit only to the Super Admin (ADR-157). `end` on NavLink so the landing tab doesn't stay highlighted on the tabs below it
 * (they share its path prefix); `flex-wrap` so a long bar doesn't clip on narrow widths.
 *
 * A tab with a sub-menu (OP Report's and Profit Report's sub-reports, ADR-155/160) stays highlighted on every page of
 * it, and while one of them is open its sub-menu shows as a second row of pill buttons. */
export function AccountsNavTabs() {
  const category = useAccountsCategory();
  const { pathname } = useLocation();
  const { isVisible } = useAccountsReportVisibility();
  const canViewProfit = useCanViewProfit();
  const { user } = useAuth();
  const tabs = visibleAccountsTabs(category, isVisible, canViewProfit, user?.hiddenMenus);
  const showsRevert = tabs.some((tab) => tab.pendingCount === 'revert');
  const showsDiscount = tabs.some((tab) => tab.pendingCount === 'discount');
  const { data: pendingRevertCount = 0 } = usePendingRevertCountQuery(showsRevert);
  const { data: pendingDiscountCount = 0 } = usePendingDiscountCountQuery(showsDiscount);
  const pendingCounts = { revert: pendingRevertCount, discount: pendingDiscountCount };
  const openTabWithSubTabs = tabs.find((tab) => tab.subTabs && matchPath({ path: accountsPath(category.key, tab.path), end: false }, pathname));

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-1 overflow-x-auto border-b border-border">
        {tabs.map((tab) => {
          const pending = tab.pendingCount ? pendingCounts[tab.pendingCount] : 0;
          const tabClassName = (isActive: boolean) =>
            cn(
              'inline-flex shrink-0 items-center whitespace-nowrap rounded-t-md border-b-2 px-3 py-2.5 text-sm font-medium transition-colors',
              // Same tokens TabsTrigger (components/ui/tabs.tsx) and SidebarNav's active nav
              // item use — both admin-configurable via Theme & Branding — so this bar's
              // active-tab color always matches the rest of the app's tabs.
              isActive
                ? 'border-primary bg-sidebar-active text-sidebar-active-foreground'
                : 'border-transparent text-muted-foreground hover:bg-accent/50 hover:text-foreground',
            );
          const content = (
            <>
              {tab.label}
              {pending > 0 && (
                <span className="ml-1.5 rounded-full bg-warning px-1.5 text-xs font-semibold text-warning-foreground" aria-label={`${pending} pending`}>
                  {pending}
                </span>
              )}
            </>
          );
          // A tab with sub-reports links to its first one (ADR-245), so NavLink's own match on
          // that link would miss the others: it is highlighted on every page under its path.
          if (tab.subTabs) {
            const isActive = tab.id === openTabWithSubTabs?.id;
            return (
              <Link key={tab.id} to={accountsPath(category.key, tabLandingPath(tab))} aria-current={isActive ? 'page' : undefined} className={tabClassName(isActive)}>
                {content}
              </Link>
            );
          }
          return (
            <NavLink key={tab.id} to={accountsPath(category.key, tab.path)} end className={({ isActive }) => tabClassName(isActive)}>
              {content}
            </NavLink>
          );
        })}
      </div>
      {openTabWithSubTabs?.subTabs && (
        <nav aria-label={`${openTabWithSubTabs.label} sub-reports`} className="flex flex-wrap items-center gap-2">
          {openTabWithSubTabs.subTabs.map((subTab) => (
            <NavLink
              key={subTab.key}
              to={accountsPath(category.key, subTabPath(openTabWithSubTabs, subTab))}
              end
              className={({ isActive }) =>
                cn(
                  'inline-flex shrink-0 items-center whitespace-nowrap rounded-full border px-3.5 py-1.5 text-sm font-medium transition-colors',
                  isActive
                    ? 'border-primary bg-primary text-primary-foreground shadow-sm'
                    : 'border-border bg-card text-muted-foreground hover:border-primary/50 hover:text-foreground',
                )
              }
            >
              {subTab.label}
            </NavLink>
          ))}
        </nav>
      )}
    </div>
  );
}
