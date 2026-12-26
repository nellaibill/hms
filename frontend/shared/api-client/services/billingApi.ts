import { API_ROUTES } from '../../constants';
import type {
  AccountCategory,
  ApproveInvoiceDiscountRequest,
  ApproveInvoiceRevertRequest,
  BillingApprovalSettings,
  BillingDashboardSummary,
  CancelledBillResponse,
  CollectionPaymentResponse,
  CreateInvoiceDiscountRequest,
  CreateInvoiceRequest,
  CreateInvoiceRevertRequest,
  InvoiceDiscountRequestListQuery,
  InvoiceDiscountRequestResponse,
  InvoiceDiscountStatusResponse,
  InvoiceEditStatusResponse,
  InvoiceLabReportTimeResponse,
  InvoiceListQuery,
  InvoiceResponse,
  InvoiceRevertRequestListQuery,
  InvoiceRevertRequestResponse,
  InvoiceRevertStatusResponse,
  ProcedureListItem,
  ProcedureListQuery,
  RadiologyListItem,
  RadiologyListQuery,
  RecentPatientBill,
  PayInvoiceRequest,
  RecordPaymentRequest,
  ReasonSuggestion,
  RejectInvoiceDiscountRequest,
  RejectInvoiceRevertRequest,
  UpdateInvoiceRequest,
  VoidInvoiceRequest,
} from '../../dtos';
import type { PaginationMeta } from '../../types';
import type { HttpClient } from '../httpClient';

export interface PagedInvoices {
  items: InvoiceResponse[];
  meta: PaginationMeta;
}

export interface PagedInvoiceRevertRequests {
  items: InvoiceRevertRequestResponse[];
  meta: PaginationMeta;
}

export interface PagedInvoiceDiscountRequests {
  items: InvoiceDiscountRequestResponse[];
  meta: PaginationMeta;
}

export interface PagedProcedures {
  items: ProcedureListItem[];
  meta: PaginationMeta;
}

export interface PagedRadiologyLines {
  items: RadiologyListItem[];
  meta: PaginationMeta;
}

/**
 * Typed API service for the Billing module, built on the shared HTTP client. Feature code
 * (web/mobile) calls this, never the HTTP client directly — docs/FrontendArchitecture.md §6.
 */
export class BillingApi {
  constructor(private readonly client: HttpClient) {}

  async createInvoice(request: CreateInvoiceRequest): Promise<InvoiceResponse> {
    const response = await this.client.post<InvoiceResponse>(API_ROUTES.billing.invoices.base, request);
    return response.data;
  }

  async getInvoices(query: InvoiceListQuery = {}): Promise<PagedInvoices> {
    const response = await this.client.get<InvoiceResponse[]>(API_ROUTES.billing.invoices.base, {
      query: {
        page: query.page,
        pageSize: query.pageSize,
        sort: query.sort,
        search: query.search,
        paymentStatus: query.paymentStatus,
        category: query.category,
        createdFrom: query.createdFrom,
        createdTo: query.createdTo,
      },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }

  /** The latest `count` bills across every patient, composed with age/gender/contact/
   * registration-type/consultant(s) — backs the Patient Billing page's "Recent Patient Bills"
   * table. */
  /** Billed revenue per month (last `months`) and this month's revenue by billing type. */
  async getDashboardSummary(months = 6): Promise<BillingDashboardSummary> {
    const response = await this.client.get<BillingDashboardSummary>(API_ROUTES.billing.invoices.dashboardSummary, { query: { months } });
    return response.data;
  }

  /** The latest `count` bills, only `category`'s when given (ADR-134). */
  async getRecentBills(count = 10, category?: AccountCategory): Promise<RecentPatientBill[]> {
    const response = await this.client.get<RecentPatientBill[]>(API_ROUTES.billing.invoices.recent, { query: { count, category } });
    return response.data;
  }

  /** ADR-270: each listed bill's lab report time (when results were last saved on its lab
   * order); bills with none are left out. At most 200 bills a call. */
  async getLabReportTimes(invoiceIds: string[]): Promise<InvoiceLabReportTimeResponse[]> {
    const response = await this.client.get<InvoiceLabReportTimeResponse[]>(API_ROUTES.billing.invoices.labReportTimes, {
      query: { invoiceIds: invoiceIds.join(',') },
    });
    return response.data;
  }

  async getInvoiceById(id: string): Promise<InvoiceResponse> {
    const response = await this.client.get<InvoiceResponse>(API_ROUTES.billing.invoices.byId(id));
    return response.data;
  }

  /** Payments taken in [from, to) — ISO instants, so the caller's own local midnight decides
   * where a day starts (ADR-125). Payments on voided bills are left out. With `invoiceId`, only
   * that bill's payments (ADR-280). */
  async getCollections(from: string, to: string, invoiceId?: string): Promise<CollectionPaymentResponse[]> {
    const response = await this.client.get<CollectionPaymentResponse[]>(API_ROUTES.billing.invoices.collections, { query: { from, to, invoiceId } });
    return response.data;
  }

  async getInvoicesByPatientId(patientId: string): Promise<InvoiceResponse[]> {
    const response = await this.client.get<InvoiceResponse[]>(API_ROUTES.billing.invoices.byPatientId(patientId));
    return response.data;
  }

  async recordPayment(invoiceId: string, itemId: string, request: RecordPaymentRequest): Promise<InvoiceResponse> {
    const response = await this.client.post<InvoiceResponse>(API_ROUTES.billing.invoices.recordPayment(invoiceId, itemId), request);
    return response.data;
  }

  /** Collects everything still owed on the bill in one go — e.g. once its discount is decided (ADR-109). */
  async payInvoice(id: string, request: PayInvoiceRequest): Promise<InvoiceResponse> {
    const response = await this.client.post<InvoiceResponse>(API_ROUTES.billing.invoices.pay(id), request);
    return response.data;
  }

  async voidInvoice(id: string, request: VoidInvoiceRequest): Promise<InvoiceResponse> {
    const response = await this.client.post<InvoiceResponse>(API_ROUTES.billing.invoices.void(id), request);
    return response.data;
  }

  /** Edits a saved bill in place, keeping its number (ADR-193). */
  async updateInvoice(id: string, request: UpdateInvoiceRequest): Promise<InvoiceResponse> {
    const response = await this.client.put<InvoiceResponse>(API_ROUTES.billing.invoices.byId(id), request);
    return response.data;
  }

  /** Whether the bill can be edited now, and how far (ADR-193). */
  async getInvoiceEditStatus(id: string): Promise<InvoiceEditStatusResponse> {
    const response = await this.client.get<InvoiceEditStatusResponse>(API_ROUTES.billing.invoices.editStatus(id));
    return response.data;
  }

  /** Whether a revert can be requested for this invoice, and every revert request on it (ADR-106). */
  async getInvoiceRevertStatus(invoiceId: string): Promise<InvoiceRevertStatusResponse> {
    const response = await this.client.get<InvoiceRevertStatusResponse>(API_ROUTES.billing.invoices.revert(invoiceId));
    return response.data;
  }

  /** Asks a Super Admin to revert an OP bill — the reason is required. */
  async requestInvoiceRevert(invoiceId: string, request: CreateInvoiceRevertRequest): Promise<InvoiceRevertRequestResponse> {
    const response = await this.client.post<InvoiceRevertRequestResponse>(API_ROUTES.billing.invoices.revertRequests(invoiceId), request);
    return response.data;
  }

  async getRevertRequests(query: InvoiceRevertRequestListQuery = {}): Promise<PagedInvoiceRevertRequests> {
    const response = await this.client.get<InvoiceRevertRequestResponse[]>(API_ROUTES.billing.revertRequests.base, {
      query: { page: query.page, pageSize: query.pageSize, status: query.status },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }

  /** Bills whose cancellation was approved between two instants (to exclusive) — the Cancelled
   * Bills report (ADR-188). */
  async getCancelledBills(from: string, to: string): Promise<CancelledBillResponse[]> {
    const response = await this.client.get<CancelledBillResponse[]>(API_ROUTES.billing.cancelledBills, { query: { from, to } });
    return response.data;
  }

  async getPendingRevertRequestCount(): Promise<number> {
    const response = await this.client.get<number>(API_ROUTES.billing.revertRequests.pendingCount);
    return response.data;
  }

  /** Bill revert reasons this hospital has given before, most-used first. */
  async getRevertReasonSuggestions(limit = 20): Promise<ReasonSuggestion[]> {
    const response = await this.client.get<ReasonSuggestion[]>(API_ROUTES.billing.revertRequests.reasons, { query: { limit } });
    return response.data;
  }

  /** Super Admin only — approving reverts the bill. */
  async approveRevertRequest(id: string, request: ApproveInvoiceRevertRequest = {}): Promise<InvoiceRevertRequestResponse> {
    const response = await this.client.post<InvoiceRevertRequestResponse>(API_ROUTES.billing.revertRequests.approve(id), request);
    return response.data;
  }

  /** Super Admin only — notes are required. */
  async rejectRevertRequest(id: string, request: RejectInvoiceRevertRequest): Promise<InvoiceRevertRequestResponse> {
    const response = await this.client.post<InvoiceRevertRequestResponse>(API_ROUTES.billing.revertRequests.reject(id), request);
    return response.data;
  }

  /** Whether a discount can be requested for this invoice, and every discount request on it (ADR-109). */
  async getInvoiceDiscountStatus(invoiceId: string): Promise<InvoiceDiscountStatusResponse> {
    const response = await this.client.get<InvoiceDiscountStatusResponse>(API_ROUTES.billing.invoices.discount(invoiceId));
    return response.data;
  }

  /** Asks for a discount on lines of an unpaid bill — approved at once for a Super Admin. */
  async requestInvoiceDiscount(invoiceId: string, request: CreateInvoiceDiscountRequest): Promise<InvoiceDiscountRequestResponse> {
    const response = await this.client.post<InvoiceDiscountRequestResponse>(API_ROUTES.billing.invoices.discountRequests(invoiceId), request);
    return response.data;
  }

  async getDiscountRequests(query: InvoiceDiscountRequestListQuery = {}): Promise<PagedInvoiceDiscountRequests> {
    const response = await this.client.get<InvoiceDiscountRequestResponse[]>(API_ROUTES.billing.discountRequests.base, {
      query: { page: query.page, pageSize: query.pageSize, status: query.status },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }

  async getPendingDiscountRequestCount(): Promise<number> {
    const response = await this.client.get<number>(API_ROUTES.billing.discountRequests.pendingCount);
    return response.data;
  }

  /** Discount reasons this hospital has given before, most-used first. */
  async getDiscountReasonSuggestions(limit = 20): Promise<ReasonSuggestion[]> {
    const response = await this.client.get<ReasonSuggestion[]>(API_ROUTES.billing.discountRequests.reasons, { query: { limit } });
    return response.data;
  }

  /** A consultant login's own discount approvals — requests with a part for their fees, filtered
   * on that part's status (ADR-111). */
  async getMyDiscountApprovals(query: InvoiceDiscountRequestListQuery = {}): Promise<PagedInvoiceDiscountRequests> {
    const response = await this.client.get<InvoiceDiscountRequestResponse[]>(API_ROUTES.billing.discountApprovals.mine, {
      query: { page: query.page, pageSize: query.pageSize, status: query.status },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }

  async getMyPendingDiscountApprovalCount(): Promise<number> {
    const response = await this.client.get<number>(API_ROUTES.billing.discountApprovals.minePendingCount);
    return response.data;
  }

  /** Whether discounts are allowed and whether discounts/reverts need approval (ADR-136). */
  async getBillingSettings(): Promise<BillingApprovalSettings> {
    const response = await this.client.get<BillingApprovalSettings>(API_ROUTES.billing.settings);
    return response.data;
  }

  /** Saves Settings → Billing Approvals; needs identity-administration.edit. */
  async updateBillingSettings(request: BillingApprovalSettings): Promise<BillingApprovalSettings> {
    const response = await this.client.put<BillingApprovalSettings>(API_ROUTES.billing.settings, request);
    return response.data;
  }

  /** Approves one part of a discount request and puts its discounts on the bill — the Super Admin
   * (any part) or the consultant whose fee it is (their own part). */
  async approveDiscountApproval(approvalId: string, request: ApproveInvoiceDiscountRequest = {}): Promise<InvoiceDiscountRequestResponse> {
    const response = await this.client.post<InvoiceDiscountRequestResponse>(API_ROUTES.billing.discountApprovals.approve(approvalId), request);
    return response.data;
  }

  /** Rejects one part of a discount request — notes are required. */
  async rejectDiscountApproval(approvalId: string, request: RejectInvoiceDiscountRequest): Promise<InvoiceDiscountRequestResponse> {
    const response = await this.client.post<InvoiceDiscountRequestResponse>(API_ROUTES.billing.discountApprovals.reject(approvalId), request);
    return response.data;
  }

  /** The Radiology page's list (ADR-210) — one row per billed scan, latest first, narrowed by
   * search, scan category and consultant. */
  async getRadiologyLineItems(query: RadiologyListQuery = {}): Promise<PagedRadiologyLines> {
    const response = await this.client.get<RadiologyListItem[]>(API_ROUTES.billing.invoices.radiology, {
      query: {
        page: query.page,
        pageSize: query.pageSize,
        search: query.search,
        categoryId: query.categoryId,
        consultantId: query.consultantId,
      },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }

  /** ADR-211: marks one billed scan done (the scan room's "Complete scan", as its label is
   * printed). Refused (409) when the scan isn't paid, its bill was cancelled, or it's already
   * done. Returns the scan as the Radiology list shows it, with its completion time. */
  async completeScan(invoiceId: string, itemId: string): Promise<RadiologyListItem> {
    const response = await this.client.post<RadiologyListItem>(API_ROUTES.billing.invoices.scanComplete(invoiceId, itemId), {});
    return response.data;
  }

  /** Backs the OPD Procedures List tab — one row per Procedure invoice line item, across
   * every invoice, filterable by date range/department/consultant/payment status. */
  async getProcedureLineItems(query: ProcedureListQuery = {}): Promise<PagedProcedures> {
    const response = await this.client.get<ProcedureListItem[]>(API_ROUTES.billing.invoices.procedures, {
      query: {
        page: query.page,
        pageSize: query.pageSize,
        search: query.search,
        from: query.from,
        to: query.to,
        departmentId: query.departmentId,
        consultantId: query.consultantId,
        paymentStatus: query.paymentStatus,
      },
    });

    return {
      items: response.data,
      meta: response.meta as PaginationMeta,
    };
  }
}
