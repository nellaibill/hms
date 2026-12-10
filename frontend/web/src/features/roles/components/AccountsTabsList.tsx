import { Switch } from '@/components/ui/switch';
import { accountsTabMenuKey } from '@/features/reports/accountsCategories';
import { useAccountsReportVisibility } from '@/features/reports/useAccountsReportVisibility';
import { cn } from '@/lib/utils';
import { useAccountsCategoriesForRoles } from '../roleVisibility';

interface AccountsTabsListProps {
  hiddenMenus: readonly string[];
  /** Whether the role holds "See profit" (ADR-236), which the profit tabs also need. */
  seesProfit: boolean;
  onChange: (key: string, shown: boolean) => void;
  readOnly?: boolean;
}

/**
 * ADR-233: each Accounts and Finance tab, one switch per category's tab, kept among the role's
 * hidden menus. Tabs that show profit also need the role's "See profit" switch (ADR-236; they were
 * the Super Admin's alone under ADR-157), and say so while it's off.
 * A report Settings → Reports Visibility keeps off for the whole hospital says so: the role's
 * switch can't show it.
 */
export function AccountsTabsList({ hiddenMenus, seesProfit, onChange, readOnly }: AccountsTabsListProps) {
  const categories = useAccountsCategoriesForRoles();
  const { isVisible } = useAccountsReportVisibility();
  const hidden = new Set(hiddenMenus);

  return (
    <div className="flex flex-col gap-5">
      <p className="text-xs text-muted-foreground">
        Accounts and Finance also needs Billing → "Open billing and bills". A tab that is off for the whole hospital in Settings → Reports
        Visibility stays hidden whatever this switch says.
      </p>
      <div className="grid gap-x-8 gap-y-5 lg:grid-cols-2 2xl:grid-cols-3">
        {categories.map((category) => {
          const Icon = category.icon;
          return (
            <section key={category.key} className="flex flex-col">
              <h3 className="flex items-center gap-2 border-b border-border pb-2 text-sm font-semibold text-foreground">
                <Icon className="h-4 w-4 text-primary" />
                {category.label}
              </h3>
              {category.tabs.map((tab) => {
                const key = accountsTabMenuKey(category.key, tab.id);
                const offForHospital = tab.report !== undefined && !isVisible(tab.report);
                const needsProfit = Boolean(tab.showsProfit) && !seesProfit;
                return (
                  <div key={tab.id} className="flex items-center justify-between gap-3 border-b border-border py-2">
                    <div className="min-w-0">
                      <p className={cn('text-sm font-medium', offForHospital || needsProfit ? 'text-muted-foreground' : 'text-foreground')}>{tab.label}</p>
                      {offForHospital && <p className="text-xs text-muted-foreground">Off for the hospital in Reports Visibility</p>}
                      {needsProfit && !hidden.has(key) && (
                        <p className="mt-0.5 text-xs font-medium text-amber-700">Needs "See profit" above — without it this tab stays hidden.</p>
                      )}
                    </div>
                    <Switch
                      checked={!hidden.has(key)}
                      onCheckedChange={(value) => onChange(key, value)}
                      disabled={readOnly}
                      aria-label={`Show ${category.label} — ${tab.label}`}
                      className="shrink-0"
                    />
                  </div>
                );
              })}
            </section>
          );
        })}
      </div>
    </div>
  );
}
