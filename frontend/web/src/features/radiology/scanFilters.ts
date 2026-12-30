import type { SearchableSelectOption } from '@/components/ui/searchable-select';

/** The Radiology list's filters (ADR-210). `categoryId` '' is "All categories"; undefined means
 * the default (Ultrasound) hasn't been picked yet — the list waits for the category list to load
 * rather than showing every scan for a moment first. `consultantId` '' is "All consultants". */
export interface RadiologyScanFilters {
  search: string;
  categoryId: string | undefined;
  consultantId: string;
}

export const initialRadiologyScanFilters: RadiologyScanFilters = { search: '', categoryId: undefined, consultantId: '' };

/** The category the list opens on (ADR-210): Ultrasound — matched by name, since each hospital
 * names its own categories ("Ultrasound", "ULTRA SOUND", "USG"). Undefined when there's none. */
export function defaultScanCategory(options: readonly SearchableSelectOption[]): SearchableSelectOption | undefined {
  return options.find((option) => /ultra\s*-?\s*sound|\busg\b/i.test(option.label));
}
