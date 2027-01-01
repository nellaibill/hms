/** Mirrors HMS.Modules.Platform.Contracts.CreateHospitalRequest. */
export interface CreateHospitalRequest {
  hospitalName: string;
  hospitalCode: string;
  mobileNumber: string;
  address: string;
  city: string;
  state: string;
  pincode: string;
  superAdminUsername: string;
  superAdminFirstName: string;
  superAdminLastName: string;
  superAdminEmail: string;
  superAdminPhoneNumber: string;
  superAdminPassword: string;
  /** Optional FeatureCatalog keys beyond the always-included mandatory set — drives which
   * schemas get provisioned. Empty provisions only the mandatory modules. */
  enabledFeatureKeys: string[];
  /** UHIDs 1 through this number are reserved for this hospital's bulk-imported/legacy
   * patients; new manual registrations start immediately after it. Sizes the Patients
   * module's two UHID sequences once, at provisioning time — not editable afterward.
   * Defaults to 40000. */
  importedPatientCapacity: number;
}

/** Mirrors HMS.Modules.Platform.Contracts.CreateHospitalResponse. */
export interface CreateHospitalResponse {
  id: string;
  hospitalName: string;
  hospitalCode: string;
  status: string;
  createdAt: string;
  importedPatientCapacity: number;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantListItemResponse. */
export interface TenantListItemResponse {
  id: string;
  hospitalName: string;
  hospitalCode: string;
  status: string;
  createdAt: string;
  subscriptionTier: string;
  importedPatientCapacity: number;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantListQuery. */
export interface TenantListQuery {
  page?: number;
  pageSize?: number;
  search?: string;
}

/** Mirrors HMS.Modules.Platform.Contracts.UpdateTenantStatusRequest. */
export interface UpdateTenantStatusRequest {
  status: string;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantDashboardStatsResponse. */
export interface TenantDashboardStatsResponse {
  total: number;
  active: number;
  inactive: number;
  /** A tenant-provisioning failure whose rollback also failed, so an orphaned database may
   * still exist. Zero in the normal case; any nonzero value needs investigation. */
  provisioningAlertCount: number;
}

/** Mirrors HMS.Modules.Platform.Contracts.DeletedTenantListItemResponse. */
export interface DeletedTenantListItemResponse {
  id: string;
  hospitalName: string;
  hospitalCode: string;
  status: string;
  createdAt: string;
  deletedAt: string;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantDeletePreviewResponse. */
export interface TenantDeletePreviewResponse {
  id: string;
  hospitalName: string;
  hospitalCode: string;
  status: string;
  createdAt: string;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantConfigurationResponse. */
export interface TenantConfigurationResponse {
  id: string;
  enabledModules: string[];
  subscriptionTier: string;
  allModules: string[];
}

/** Mirrors HMS.Modules.Platform.Contracts.UpdateTenantConfigurationRequest. */
export interface UpdateTenantConfigurationRequest {
  enabledModules: string[];
  subscriptionTier: string;
}

/** Mirrors HMS.Modules.Platform.Contracts.TenantFeaturesResponse — the schema-level "which
 * modules does this hospital have" set. Distinct from TenantConfigurationResponse (RBAC). */
export interface TenantFeaturesResponse {
  id: string;
  enabledFeatures: string[];
  allFeatures: string[];
  mandatoryFeatures: string[];
  /** Mirrors FeatureCatalog.Dependencies: feature key -> the keys it requires to be enabled too. */
  dependencies: Record<string, string[]>;
  /** Mirrors FeatureCatalog.SubFeatures (ADR-145): the parts of a module that can be switched
   * off on their own, parent before child. A parent is a module key or another sub-feature. */
  subFeatures: SubFeatureResponse[];
  /** The sub-features this hospital has left on, whether or not their parent is on. */
  enabledSubFeatures: string[];
  /** Mirrors FeatureCatalog.SubFeatureDependencies: sub-feature -> the sub-features it needs. */
  subFeatureDependencies: Record<string, string[]>;
}

/** Mirrors HMS.Modules.Platform.Contracts.SubFeatureResponse. */
export interface SubFeatureResponse {
  key: string;
  parent: string;
  /** Whether a hospital has this part until a Platform Admin says otherwise (ADR-287). */
  onByDefault: boolean;
}

/** Mirrors HMS.Modules.Platform.Contracts.UpdateTenantFeaturesRequest. */
export interface UpdateTenantFeaturesRequest {
  enabledFeatures: string[];
  /** Every sub-feature to leave on; the rest are switched off. Omit to leave them as they are. */
  enabledSubFeatures?: string[];
}
