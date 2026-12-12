import { Loader2 } from 'lucide-react';
import { Navigate, Outlet } from 'react-router-dom';
import { useAuth } from '@/features/auth/AuthContext';
import { useCanViewProfit } from '@/features/auth/useCanViewProfit';
import { accountsPath, isAccountsTabHiddenForRole, isAccountsTabShown, tabLandingPath, visibleAccountsTabs, type AccountsTab } from '../accountsCategories';
import { useAccountsReportVisibility } from '../useAccountsReportVisibility';
import { useAccountsCategory } from '../useAccountsCategory';

interface RequireAccountsReportRouteProps {
  tab: Pick<AccountsTab, 'id' | 'report' | 'showsProfit'>;
}

/**
 * Route guard for an Accounts & Finance tab that not everyone is offered: one the Reports
 * visibility setting can hide (ADR-120), one that shows profit, which only the Super Admin
 * sees (ADR-157), or one the user's role has turned off (ADR-233, every tab). Outlet-based, like RequireFeatureRoute. A hidden tab's URL (an old bookmark,
 * a pasted link) goes to its category's first tab that shows (ADR-134/151), rather than to a
 * "not available" message, because the tab bar no longer offers that tab either. The reports
 * are built in the browser from the invoice list, so this guard is the whole boundary: there
 * is no per-report endpoint to lock.
 */
export function RequireAccountsReportRoute({ tab }: RequireAccountsReportRouteProps) {
  const { isLoading, isVisible } = useAccountsReportVisibility();
  const canViewProfit = useCanViewProfit();
  const category = useAccountsCategory();
  const hiddenMenus = useAuth().user?.hiddenMenus ?? [];

  if (isLoading) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading…
      </div>
    );
  }

  if (!isAccountsTabShown(tab, isVisible, canViewProfit, isAccountsTabHiddenForRole(category, tab, hiddenMenus))) {
    // The category's first tab that shows — not its landing tab, which can be hidden too since
    // ADR-151 (Recent Bills), and sending a hidden landing tab to itself would loop.
    const firstShown = visibleAccountsTabs(category, isVisible, canViewProfit, hiddenMenus)[0];
    if (!firstShown) {
      return (
        <div className="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center">
          <p className="font-medium text-foreground">Nothing is switched on for {category.label}.</p>
          <p className="text-sm text-muted-foreground">
            A Super Admin can turn its tabs on in Settings → Reports Visibility, or for your role in Settings → Roles.
          </p>
        </div>
      );
    }
    return <Navigate to={accountsPath(category.key, tabLandingPath(firstShown))} replace />;
  }

  return <Outlet />;
}
