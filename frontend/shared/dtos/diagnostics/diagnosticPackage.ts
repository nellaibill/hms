/** Mirrors HMS.Modules.Masters.Contracts.DiagnosticPackageItemResponse. */
export interface DiagnosticPackageItem {
  id: string;
  serviceId: string;
}

/** Mirrors HMS.Modules.Masters.Contracts.DiagnosticPackageResponse. See diagnosticCategory.ts
 * for why this lives outside dtos/masters. */
export interface DiagnosticPackage {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  /** A deliberate bundle-discount price — independent of the sum of the package's item
   * prices, never auto-computed. */
  totalPrice: number;
  /** The package's own running cost — 0 when not yet costed. Profit reports then fall back to
   * the sum of its tests' running costs (see referenceCache.ts's resolveDiagnosticPackageCostPrice). */
  costPrice: number;
  isActive: boolean;
  items: DiagnosticPackageItem[];
  /** Where it sits in the Price List — lower first; null when not placed yet (ADR-154). */
  sortOrder?: number | null;
  /** The hospital's fixed part of the package price, 0 to 100 percent; the lab gets the rest. Null
   * when none is entered (ADR-286). */
  hospitalSharePercent?: number | null;
  /** The outside lab the whole package is sent to; null when our own lab does it (ADR-286). */
  providerId?: string | null;
  createdAt: string;
  updatedAt?: string | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.CreateDiagnosticPackageRequest. */
export interface CreateDiagnosticPackageRequest {
  code: string;
  name: string;
  description?: string | null;
  totalPrice: number;
  costPrice: number;
  isActive: boolean;
  /** At least one DiagnosticService id is required. */
  serviceIds: string[];
  /** Where it sits in the Price List — lower first; null when not placed yet (ADR-154). */
  sortOrder?: number | null;
  /** The hospital's fixed part of the package price, 0 to 100 percent; the lab gets the rest. Null
   * when none is entered (ADR-286). */
  hospitalSharePercent?: number | null;
  /** The outside lab the whole package is sent to; null when our own lab does it (ADR-286). */
  providerId?: string | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.UpdateDiagnosticPackageRequest — items are NOT
 * editable here, only via AddDiagnosticPackageItemRequest / the remove-item endpoint. */
export interface UpdateDiagnosticPackageRequest {
  code: string;
  name: string;
  description?: string | null;
  totalPrice: number;
  costPrice: number;
  isActive: boolean;
  /** Where it sits in the Price List — lower first; null when not placed yet (ADR-154). */
  sortOrder?: number | null;
  /** The hospital's fixed part of the package price, 0 to 100 percent; the lab gets the rest. Null
   * when none is entered (ADR-286). */
  hospitalSharePercent?: number | null;
  /** The outside lab the whole package is sent to; null when our own lab does it (ADR-286). */
  providerId?: string | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.AddDiagnosticPackageItemRequest. */
export interface AddDiagnosticPackageItemRequest {
  serviceId: string;
}

/** Mirrors HMS.Modules.Masters.Contracts.DiagnosticPackageListQuery. */
export interface DiagnosticPackageListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  isActive?: boolean;
}
