import { useBrandingQuery } from '@/features/branding/hooks/useBrandingQuery';
import { useAuth } from './AuthContext';

/**
 * The Hospital Reference Data cards the Super Admin has switched on for the Receptionist
 * (ADR-176) — "price-list", "department"… Empty for every other sign-in, and while branding loads.
 */
export function useReceptionistReferenceData(): { keys: readonly string[]; isPending: boolean } {
  const { user } = useAuth();
  const { data, isPending } = useBrandingQuery();
  if (user?.role !== 'receptionist') return { keys: [], isPending: false };
  return { keys: data?.receptionistAccess.visibleReferenceData ?? [], isPending };
}
