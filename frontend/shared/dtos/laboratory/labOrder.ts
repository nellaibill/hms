import type {
  LabOrderItemEventType,
  LabOrderItemStatus,
  LabOrderPriority,
  LabOrderStatus,
  LabPaymentStatus,
  LabResultFlag,
  LabSampleRejectionReason,
  LabSampleType,
} from '../../enums';
import type { DiagnosticServiceType } from '../diagnostics/diagnosticService';

/** Mirrors HMS.Modules.Laboratory.Contracts.CollectSampleRequest. */
export interface CollectSampleRequest {
  sampleType: LabSampleType;
  location?: string | null;
  quantity?: string | null;
  remarks?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.RejectSampleRequest. */
export interface RejectSampleRequest {
  reason: LabSampleRejectionReason;
  remarks?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.ResultParameterRequest. */
export interface ResultParameterRequest {
  parameterName: string;
  resultValue: string;
  unit?: string | null;
  referenceRange?: string | null;
  flag?: LabResultFlag | null;
  remarks?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.SaveResultDraftRequest — replaces the item's full
 * parameter set (not an incremental add/edit/remove). */
export interface SaveResultDraftRequest {
  parameters: ResultParameterRequest[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.SaveItemResultsRequest — one item's lines in a
 * result-entry-only save (ADR-206). sampleType is recorded only if the item wasn't collected. */
export interface SaveItemResultsRequest {
  itemId: string;
  sampleType?: LabSampleType | null;
  parameters: ResultParameterRequest[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.SaveOrderResultsRequest — several items of one
 * order saved together from one template form, all or nothing (ADR-206). */
export interface SaveOrderResultsRequest {
  items: SaveItemResultsRequest[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.RejectForCorrectionRequest. */
export interface RejectForCorrectionRequest {
  reason: string;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderListQuery — standard paging/sort/search
 * shape plus the worklist's own status/priority/date-range filters. */
export interface LabOrderListQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  status?: LabOrderStatus;
  priority?: LabOrderPriority;
  dateFrom?: string;
  dateTo?: string;
  /** "OP" selects OPD-originated orders — passed by the OPD Investigations tab. */
  source?: string;
  departmentId?: string;
  consultantId?: string;
  /** Only orders whose bill has this payment status (ADR-219). */
  paymentStatus?: LabPaymentStatus;
  /** true: every test has results; false: a test still to enter (ADR-219). */
  resultsEntered?: boolean;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.ResultParameterResponse. */
export interface ResultParameterResponse {
  id: string;
  parameterName: string;
  resultValue: string;
  unit?: string | null;
  referenceRange?: string | null;
  flag?: LabResultFlag | null;
  remarks?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderItemEventResponse. */
export interface LabOrderItemEventResponse {
  id: string;
  eventType: LabOrderItemEventType;
  actorId?: string | null;
  occurredAt: string;
  remarks?: string | null;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderItemResponse. */
export interface LabOrderItemResponse {
  id: string;
  serviceId: string;
  packageId?: string | null;
  testName: string;
  departmentId?: string | null;
  consultantId?: string | null;
  sampleType?: LabSampleType | null;
  status: LabOrderItemStatus;
  /** Laboratory or Radiology — the OPD Investigations tab's "Type" column. */
  serviceType?: DiagnosticServiceType | null;

  collectedAt?: string | null;
  collectedBy?: string | null;
  collectionLocation?: string | null;
  sampleQuantity?: string | null;
  collectionRemarks?: string | null;

  rejectionReason?: LabSampleRejectionReason | null;
  rejectionRemarks?: string | null;
  rejectedAt?: string | null;
  rejectedBy?: string | null;

  submittedForVerificationAt?: string | null;
  verifiedAt?: string | null;
  verifiedBy?: string | null;
  correctionReason?: string | null;
  correctionRequestedAt?: string | null;

  parameters: ResultParameterResponse[];
  events: LabOrderItemEventResponse[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderResponse. invoiceId/visitId are null for
 * an order placed directly from an IPD admission (admissionId set instead) — see
 * HMS.Modules.Laboratory.Domain.LabOrder.CreateForAdmission. */
export interface LabOrderResponse {
  id: string;
  labOrderNumber: string;
  invoiceId?: string | null;
  patientId: string;
  patientName: string;
  patientUhid: string;
  visitId?: string | null;
  admissionId?: string | null;
  source?: string | null;
  priority: LabOrderPriority;
  overallStatus: LabOrderStatus;
  createdAt: string;
  reportGeneratedAt?: string | null;
  reportGeneratedBy?: string | null;
  reportReleasedAt?: string | null;
  reportReleasedBy?: string | null;
  /** ADR-270: when results were last saved on the order (Save result): the lab report's Report
   * Generation Time. Null until the first save. */
  resultsSavedAt?: string | null;
  /** Where the order's bill stands (ADR-219): filled on the lab list only; null with no bill. */
  paymentStatus?: LabPaymentStatus | null;
  items: LabOrderItemResponse[];
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderBillLineResponse — one Laboratory line of
 * the order's bill (ADR-219). amount = price − discount. */
export interface LabOrderBillLineResponse {
  id: string;
  name: string;
  isPackage: boolean;
  consultantName?: string | null;
  quantity: number;
  /** quantity × unit price, before the discount. */
  price: number;
  discount: number;
  amount: number;
  isPaid: boolean;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabOrderBillResponse — a lab order's bill as the lab
 * sees it (ADR-219): its lab lines only. */
export interface LabOrderBillResponse {
  invoiceId: string;
  invoiceNumber: string;
  billedAt: string;
  paymentStatus: LabPaymentStatus;
  lines: LabOrderBillLineResponse[];
  labTotal: number;
  paidTotal: number;
}

/** Mirrors HMS.Modules.Laboratory.Contracts.LabDashboardSummaryResponse — backs the lab
 * worklist dashboard's summary tiles. "Today" = CreatedAt's date matches server UTC today. */
export interface LabDashboardSummaryResponse {
  totalRequestsToday: number;
  pendingSampleCollection: number;
  samplesCollected: number;
  samplesReceived: number;
  testsInProgress: number;
  resultsPendingEntry: number;
  pendingVerification: number;
  reportsReady: number;
  reportsReleased: number;
  rejectedOrRecollectionRequired: number;
}
