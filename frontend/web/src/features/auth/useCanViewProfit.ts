import { useAuth } from './AuthContext';

/**
 * Whether the signed-in user may see profit: a report's profit or hospital share, a margin, a
 * profit %. Only the hospital's Super Admin may (ADR-157), never a receptionist or a consultant,
 * whatever permissions their role holds. Like Settings (ADR-150), it checks the sign-in itself
 * (role 'superAdmin'), so an owner who is also a doctor sees profit by signing in as Super Admin.
 */
export function useCanViewProfit(): boolean {
  const { user } = useAuth();
  return user?.role === 'superAdmin';
}
