/** Mirrors HMS.Modules.Masters.Contracts.ConsultationTokenQueue — which OPD token queue a
 * consultation type joins (ADR-199): each consultant numbers Regular and Priority patients
 * separately every day ("R-3", "P-1"). */
export const CONSULTATION_TOKEN_QUEUES = ['Regular', 'Priority'] as const;
export type ConsultationTokenQueue = (typeof CONSULTATION_TOKEN_QUEUES)[number];

/** Mirrors HMS.Modules.Masters.Contracts.ConsultationTypeResponse. */
export interface ConsultationType {
  id: string;
  name: string;
  /** Optional short label reports show instead of name (e.g. "Regular"), ADR-127. */
  shortName?: string | null;
  /** Standard fee for this consultation category — null when there's no fixed rate (e.g.
   * "Others / On-call," decided per-visit instead). */
  amount?: number | null;
  isActive: boolean;
  /** The OPD token queue a patient billed this type joins (ADR-199). */
  tokenQueue: ConsultationTokenQueue;
  createdAt: string;
  updatedAt?: string | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.CreateConsultationTypeRequest. */
export interface CreateConsultationTypeRequest {
  name: string;
  shortName?: string | null;
  amount?: number | null;
  isActive: boolean;
  /** Left out: Regular on create, unchanged on update. */
  tokenQueue?: ConsultationTokenQueue | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.UpdateConsultationTypeRequest. */
export interface UpdateConsultationTypeRequest {
  name: string;
  shortName?: string | null;
  amount?: number | null;
  isActive: boolean;
  /** Left out: Regular on create, unchanged on update. */
  tokenQueue?: ConsultationTokenQueue | null;
}

/** Mirrors HMS.Modules.Masters.Contracts.ConsultationTypeListQuery. */
export interface ConsultationTypeListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  isActive?: boolean;
}
