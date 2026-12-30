import { useMemo } from 'react';
import { useMasterOptionsQuery, type MasterRecord } from '@/features/masters';
import type { BillingService } from '../billingCatalog';

function listOrderOf(record: MasterRecord): number {
  return typeof record.sortOrder === 'number' ? record.sortOrder : Number.MAX_SAFE_INTEGER;
}

/**
 * Procedure/Injection/File Billing's Service dropdown (Radiology/Laboratory have since moved to
 * the newer typed DiagnosticService catalog — see useDiagnosticServices), backed by the real
 * DiagnosticTest master data. Filters the shared diagnosticTest catalog down to one service type
 * and active records client-side — there's no per-field filter on the generic Masters list
 * endpoint, and the full catalog is only ~300 rows, so fetching once and filtering in memory is
 * simplest.
 *
 * Injections are listed by their List order, as on the Price List, those without one last
 * (ADR-266). Procedures and files stay A to Z.
 */
export function useDiagnosticTestServices(
  serviceType: 'Laboratory' | 'Radiology' | 'Procedure' | 'Injection' | 'File',
): { services: BillingService[]; isLoading: boolean } {
  const { data, isLoading } = useMasterOptionsQuery('diagnosticTest');

  const services = useMemo<BillingService[]>(
    () =>
      (data ?? [])
        .filter((record) => record.isActive && record.serviceType === serviceType)
        .sort(
          (a, b) =>
            (serviceType === 'Injection' ? listOrderOf(a) - listOrderOf(b) : 0) || String(a.name).localeCompare(String(b.name)),
        )
        .map((record) => ({
          id: String(record.id),
          name: String(record.name),
          price: Number(record.price ?? 0),
          // ADR-161: only procedures carry the switch; the API keeps it off for everything else.
          doctorChargeAtBilling: record.doctorChargeAtBilling === true,
        })),
    [data, serviceType],
  );

  return { services, isLoading };
}
