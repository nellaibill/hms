import { useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { departmentsApi } from '@/services/apiClient';
import type { ServiceConsultant } from '../billingCatalog';

/** A radiology department by its name — LHS calls it "Radiology & Sonology". */
const RADIOLOGY_DEPARTMENT = /radiolog/i;

/**
 * ADR-239: Radiology Billing's Consultant box lists the radiology doctors (consultants in a
 * radiology department) first, then everyone else, each group keeping the usual order (Priority,
 * then name). Only Radiology Billing uses this; every other Consultant box is unchanged. Shares
 * the department list's query with DepartmentSelect, so it costs no extra request.
 */
export function useRadiologyConsultantsFirst(consultants: ServiceConsultant[]): ServiceConsultant[] {
  const { data } = useQuery({
    queryKey: ['departments', 'select-list'],
    queryFn: () => departmentsApi.getDepartments({ pageSize: 100, isActive: true }),
  });

  return useMemo(() => {
    const radiologyIds = new Set((data?.items ?? []).filter((department) => RADIOLOGY_DEPARTMENT.test(department.name)).map((department) => department.id));
    if (radiologyIds.size === 0) return consultants;

    const isRadiology = (consultant: ServiceConsultant) => Boolean(consultant.departmentId && radiologyIds.has(consultant.departmentId));
    return [...consultants.filter(isRadiology), ...consultants.filter((consultant) => !isRadiology(consultant))];
  }, [consultants, data]);
}
