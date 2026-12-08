import type { DiagnosticPackage } from '@hms/shared';
import type { SearchableSelectOption } from '@/components/ui/searchable-select';
import type { BillingServiceOption } from '@/features/diagnostics';
import { formatCurrency } from './billingCalculations';

/** `svc:<id>` / `pkg:<id>` — one flat picker of lab tests and packages tells the two apart by
 * this prefix (ADR-195). */
export function toLabOptionValue(itemType: 'service' | 'package', itemId: string): string {
  return `${itemType === 'package' ? 'pkg' : 'svc'}:${itemId}`;
}

export function parseLabOptionValue(value: string): { itemType: 'service' | 'package'; itemId: string } | null {
  if (value.startsWith('svc:')) return { itemType: 'service', itemId: value.slice(4) };
  if (value.startsWith('pkg:')) return { itemType: 'package', itemId: value.slice(4) };
  return null;
}

export function labItemPrice(services: BillingServiceOption[], packages: DiagnosticPackage[], itemType: 'service' | 'package', itemId: string): number {
  if (itemType === 'package') return packages.find((p) => p.id === itemId)?.totalPrice ?? 0;
  return services.find((s) => s.id === itemId)?.price ?? 0;
}

/** One list for both (ADR-195): tests first in their own order, then packages marked
 * "(Package)", so typing "package" lists them all. */
export function labItemOptions(services: BillingServiceOption[], packages: DiagnosticPackage[]): SearchableSelectOption[] {
  return [
    ...services.map((service) => ({
      value: toLabOptionValue('service', service.id),
      label: `${service.name} — ${formatCurrency(service.price)}`,
      keywords: `${service.name} test`,
    })),
    ...packages.map((pkg) => ({
      value: toLabOptionValue('package', pkg.id),
      label: `${pkg.name} (Package) — ${formatCurrency(pkg.totalPrice)}`,
      keywords: `${pkg.name} package`,
    })),
  ];
}
