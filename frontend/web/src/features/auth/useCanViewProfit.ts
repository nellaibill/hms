import { useAuth } from './AuthContext';
import { VIEW_PROFIT_SWITCH } from './superAdminSwitches';

/**
 * Whether the signed-in user may see profit: a report's profit or hospital share, a margin, a
 * profit %. ADR-157 kept it to the Super Admin's sign-in; since ADR-236 it is the role's "See
 * profit" switch (Roles → Billing), which a Super Admin's sign-in always holds.
 */
export function useCanViewProfit(): boolean {
  const { hasPermission } = useAuth();
  return hasPermission(VIEW_PROFIT_SWITCH);
}
