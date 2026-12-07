import { useMemo } from 'react';
import type { SearchableSelectOption } from '@/components/ui/searchable-select';
import { useAllDiagnosticServicesQuery } from './useDiagnosticServices';
import { useDiagnosticCategoriesQuery } from './useDiagnosticCategoriesQuery';

/**
 * The scan categories (Digital X-ray, Cardiology, Ultrasound…) as Category dropdown options
 * (`{ value: categoryId, label: name }`): the Diagnostic Categories that hold a radiology service,
 * in the Price List's order — by their first scan's list order (ADR-154), then by name. Shared by
 * the Radiology OP Report's filter (ADR-200) and the Radiology page's list (ADR-210).
 * `isSettled` turns true once both lists have loaded or failed, so a page waiting to pick a
 * default category knows when to stop waiting.
 */
export function useScanCategoryOptions(): { options: SearchableSelectOption[]; isSettled: boolean } {
  const services = useAllDiagnosticServicesQuery('Radiology');
  const categories = useDiagnosticCategoriesQuery({ pageSize: 200, sort: 'name' });

  const options = useMemo(() => {
    const firstOrder = new Map<string, number>();
    for (const service of services.data ?? []) {
      const order = service.sortOrder ?? Number.MAX_SAFE_INTEGER;
      firstOrder.set(service.categoryId, Math.min(firstOrder.get(service.categoryId) ?? Number.MAX_SAFE_INTEGER, order));
    }
    return (categories.data?.items ?? [])
      .filter((category) => firstOrder.has(category.id))
      .sort((a, b) => (firstOrder.get(a.id) ?? 0) - (firstOrder.get(b.id) ?? 0) || a.name.localeCompare(b.name))
      .map((category) => ({ value: category.id, label: category.name }));
  }, [services.data, categories.data]);

  return { options, isSettled: !services.isPending && !categories.isPending };
}
