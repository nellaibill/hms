import { getHideableMenus } from '@/config/navigation';
import { useAuth } from '@/features/auth/AuthContext';
import { accountsTabMenuKey, ACCOUNTS_CATEGORIES, type AccountsCategoryConfig } from '@/features/reports/accountsCategories';

/** The Accounts and Finance categories this hospital has (a category behind a module it lacks is left out). */
export function useAccountsCategoriesForRoles(): readonly AccountsCategoryConfig[] {
  const { hasFeature } = useAuth();
  return ACCOUNTS_CATEGORIES.filter((category) => !category.feature || hasFeature(category.feature));
}

/** The Accounts tab keys a role can switch (ADR-233), profit tabs included (ADR-236). */
export function switchableAccountsTabKeys(categories: readonly AccountsCategoryConfig[]): string[] {
  // ADR-236: the profit tabs too — they also need the role's "See profit" switch.
  return categories.flatMap((category) => category.tabs.map((tab) => accountsTabMenuKey(category.key, tab.id)));
}

/** The sidebar menus a role can turn off (ADR-128). */
export function hideableMenuPaths(): string[] {
  return getHideableMenus().map((menu) => menu.path);
}
