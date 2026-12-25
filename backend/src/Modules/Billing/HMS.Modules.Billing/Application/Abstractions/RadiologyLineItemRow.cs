using HMS.Modules.Billing.Contracts;

namespace HMS.Modules.Billing.Application.Abstractions;

/// <summary>
/// One joined Radiology InvoiceLineItem + Invoice row, as IInvoiceRepository
/// .GetRadiologyLineItemsPagedAsync returns it — a plain projection, like ProcedureLineItemRow,
/// that InvoiceService turns into the public RadiologyListItem (ADR-210).
/// </summary>
internal sealed record RadiologyLineItemRow(
    Guid InvoiceId,
    Guid InvoiceLineItemId,
    string InvoiceNumber,
    Guid PatientId,
    string PatientName,
    string PatientUhid,
    string? ServiceId,
    Guid? PackageId,
    string? CustomServiceName,
    string? RateOptionName,
    bool IsBedside,
    string? ConsultantId,
    string? DepartmentId,
    DateTime CreatedAt,
    PaymentStatus PaymentStatus,
    bool IsVoided,
    InvoiceDiscountRequestStatus? DiscountStatus,
    DateTime? ScanCompletedAt = null,
    Guid VisitId = default);

/// <summary>
/// What the Radiology list's query narrows by, already worked out by InvoiceService from
/// RadiologyListQuery (ADR-210): the bill side knows only service ids, so a category becomes the
/// ids of its scans, and a search term the ids of the scans and patients it names.
/// </summary>
/// <param name="Page">The page wanted, from 1.</param>
/// <param name="PageSize">Lines a page holds.</param>
/// <param name="CategoryServiceIds">Only lines for one of these services; null for every
/// category. Empty (a category with no scans) matches nothing.</param>
/// <param name="ConsultantId">Only lines billed to this (referring) consultant; null for every
/// consultant.</param>
/// <param name="SearchTerm">Matched (case-insensitive, anywhere) against the name and UHID on the
/// bill, the bill number and an "Others" scan's typed name.</param>
/// <param name="SearchServiceIds">Lines for these services also match the search — the scans
/// whose name holds the term.</param>
/// <param name="SearchPatientIds">Bills for these patients also match the search — the patients
/// whose phone number holds the term.</param>
internal sealed record RadiologyLineFilter(
    int Page,
    int PageSize,
    IReadOnlyCollection<string>? CategoryServiceIds,
    string? ConsultantId,
    string? SearchTerm,
    IReadOnlyCollection<string> SearchServiceIds,
    IReadOnlyCollection<Guid> SearchPatientIds);
