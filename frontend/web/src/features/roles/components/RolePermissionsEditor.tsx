import { useState } from 'react';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { VIEW_PROFIT_SWITCH } from '@/features/auth/superAdminSwitches';
import { cn } from '@/lib/utils';
import { ROLE_SECTIONS, sectionKeys, type RoleSection, type RoleSectionId } from '../permissionCatalog';
import { hideableMenuPaths, switchableAccountsTabKeys, useAccountsCategoriesForRoles } from '../roleVisibility';
import { AccountsTabsList } from './AccountsTabsList';
import { HrCardsList } from './HrCardsList';
import { ALL_HR_CARD_MENU_KEYS } from '@/features/hr/hrHubCards';
import { MenuVisibilityList } from './MenuVisibilityList';
import { PermissionGroupView } from './PermissionGroups';

interface RolePermissionsEditorProps {
  permissionKeys: readonly string[];
  hiddenMenus: readonly string[];
  onPermissionKeysChange: (keys: string[]) => void;
  onHiddenMenusChange: (hiddenMenus: string[]) => void;
  readOnly?: boolean;
}

/**
 * The Roles page's permissions (ADR-234): a list of sections on the left — Patient Management,
 * Billing, Accounts and Reports, Clinical Care, Diagnostics and Lab, Pharmacy, Other Modules,
 * Menus — each with how much of it is on, and the chosen section's switches on the right,
 * across the page's full width.
 */
export function RolePermissionsEditor({ permissionKeys, hiddenMenus, onPermissionKeysChange, onHiddenMenusChange, readOnly }: RolePermissionsEditorProps) {
  const [activeId, setActiveId] = useState<RoleSectionId>('patients');
  const granted = new Set(permissionKeys);
  const hidden = new Set(hiddenMenus);
  const accountsKeys = switchableAccountsTabKeys(useAccountsCategoriesForRoles());
  const menuPaths = hideableMenuPaths();
  const active = ROLE_SECTIONS.find((section) => section.id === activeId) ?? ROLE_SECTIONS[0];

  function setKeys(on: readonly string[], off: readonly string[]) {
    const next = new Set(granted);
    off.forEach((key) => next.delete(key));
    on.forEach((key) => next.add(key));
    onPermissionKeysChange([...next]);
  }

  function setShown(keys: readonly string[], shown: boolean) {
    const next = new Set(hidden);
    keys.forEach((key) => (shown ? next.delete(key) : next.add(key)));
    onHiddenMenusChange([...next]);
  }

  /** On / total for a section's switches, for the list on the left. */
  function count(section: RoleSection): { on: number; total: number } {
    const keys = sectionKeys(section);
    const own = { on: keys.filter((key) => granted.has(key)).length, total: keys.length };
    // Accounts' tabs and the Menus are kept as hidden menus, beside any switches of their own.
    if (section.id === 'accounts') return { on: own.on + accountsKeys.filter((key) => !hidden.has(key)).length, total: own.total + accountsKeys.length };
    if (section.id === 'hr') return { on: ALL_HR_CARD_MENU_KEYS.filter((key) => !hidden.has(key)).length, total: ALL_HR_CARD_MENU_KEYS.length };
    if (section.id === 'menus') return { on: own.on + menuPaths.filter((path) => !hidden.has(path)).length, total: own.total + menuPaths.length };
    return own;
  }

  function setAll(section: RoleSection, on: boolean) {
    if (section.id === 'accounts') setShown(accountsKeys, on);
    else if (section.id === 'menus') setShown(menuPaths, on);
    else if (section.id === 'hr') setShown(ALL_HR_CARD_MENU_KEYS, on);
    if (on) setKeys(sectionKeys(section), []);
    else setKeys([], sectionKeys(section));
  }

  return (
    <div className="grid items-start gap-5 lg:grid-cols-[260px_minmax(0,1fr)]">
      <Card className="lg:sticky lg:top-4">
        <CardContent className="p-2">
          <nav aria-label="Permission sections" className="flex flex-row gap-1 overflow-x-auto lg:flex-col">
            {ROLE_SECTIONS.map((section) => {
              const { on, total } = count(section);
              const isActive = section.id === active.id;
              return (
                <button
                  key={section.id}
                  type="button"
                  onClick={() => setActiveId(section.id)}
                  aria-current={isActive ? 'page' : undefined}
                  className={cn(
                    'flex shrink-0 items-center justify-between gap-3 rounded-md px-3 py-2 text-left text-sm transition-colors',
                    isActive ? 'bg-sidebar-active font-semibold text-sidebar-active-foreground' : 'text-foreground hover:bg-muted',
                  )}
                >
                  <span>{section.label}</span>
                  <span className={cn('rounded-full px-2 py-0.5 text-xs tabular-nums', on > 0 ? 'bg-primary/10 text-primary' : 'bg-muted text-muted-foreground')}>
                    {on}/{total}
                  </span>
                </button>
              );
            })}
          </nav>
        </CardContent>
      </Card>

      <Card>
        <CardHeader className="flex flex-row flex-wrap items-start justify-between gap-3 space-y-0">
          <div>
            <CardTitle className="text-base">{active.label}</CardTitle>
            <CardDescription>{active.description}</CardDescription>
          </div>
          {!readOnly && (
            <div className="flex gap-2">
              <Button type="button" size="sm" variant="outline" onClick={() => setAll(active, true)}>
                Turn all on
              </Button>
              <Button type="button" size="sm" variant="outline" onClick={() => setAll(active, false)}>
                Turn all off
              </Button>
            </div>
          )}
        </CardHeader>
        <CardContent className="flex flex-col gap-6">
          {active.groups.map((group) => (
            <PermissionGroupView
              key={group.title}
              group={group}
              granted={granted}
              onToggle={(key, on) => (on ? setKeys([key], []) : setKeys([], [key]))}
              onSetKeys={setKeys}
              readOnly={readOnly}
            />
          ))}
          {active.id === 'accounts' && (
            <AccountsTabsList
              hiddenMenus={hiddenMenus}
              seesProfit={granted.has(VIEW_PROFIT_SWITCH)}
              onChange={(key, shown) => setShown([key], shown)}
              readOnly={readOnly}
            />
          )}
          {active.id === 'hr' && <HrCardsList hiddenMenus={hiddenMenus} onChange={setShown} readOnly={readOnly} />}
          {active.id === 'menus' && (
            <MenuVisibilityList permissionKeys={permissionKeys} hiddenMenus={hiddenMenus} onChange={(path, shown) => setShown([path], shown)} readOnly={readOnly} />
          )}
        </CardContent>
      </Card>
    </div>
  );
}
