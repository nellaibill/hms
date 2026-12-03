import { Loader2, ShieldAlert } from 'lucide-react';
import { Outlet } from 'react-router-dom';
import { useAuth } from './AuthContext';
import { useReceptionistReferenceData } from './useReceptionistReferenceData';

interface RequireReferenceDataAccessProps {
  /** The card this page is (e.g. "price-list"). Omitted for the pages that lead to the cards —
   * Settings and the Hospital Reference Data hub — which open when any card is switched on. */
  item?: string;
}

/**
 * Route gate for Settings and its Hospital Reference Data pages (ADR-150, ADR-176): the Super
 * Admin's sign-in always; a Receptionist's sign-in only where the Super Admin switched the card
 * on (Settings → Hospital Reference Data); every other sign-in never. Like RequireSuperAdminRoute
 * it checks the sign-in, not a permission, and a refused URL gets a clear message.
 */
export function RequireReferenceDataAccess({ item }: RequireReferenceDataAccessProps) {
  const { user } = useAuth();
  const { keys, isPending } = useReceptionistReferenceData();

  if (user?.role === 'superAdmin') return <Outlet />;

  if (user?.role === 'receptionist') {
    if (isPending) {
      return (
        <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" />
          Loading…
        </div>
      );
    }
    if (item ? keys.includes(item) : keys.length > 0) return <Outlet />;
    return (
      <Refused
        message="The Super Admin hasn't switched this on for the Receptionist."
        hint="The hospital's Super Admin can switch it on under Settings → Hospital Reference Data."
      />
    );
  }

  return <Refused message="Only a Super Admin can open this page." hint="Sign in as the hospital's Super Admin to open it." />;
}

function Refused({ message, hint }: { message: string; hint: string }) {
  return (
    <div className="flex flex-1 flex-col items-center justify-center gap-2 p-6 text-center">
      <ShieldAlert className="h-8 w-8 text-destructive" />
      <p className="font-medium text-foreground">{message}</p>
      <p className="text-sm text-muted-foreground">{hint}</p>
    </div>
  );
}
