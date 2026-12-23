using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;

namespace HMS.Modules.Laboratory.Application.Abstractions;

/// <summary>
/// Defined here (Application) and implemented in Infrastructure, per the dependency
/// inversion rule in docs/DeveloperHandbook.md — Application never references EF Core types.
/// </summary>
internal interface ILabOrderRepository
{
    Task AddAsync(LabOrder order, CancellationToken cancellationToken);

    /// <summary>Always includes Items -> Parameters and Items -> Events — a LabOrder is never
    /// meaningfully read without its full graph, mirroring Billing's IInvoiceRepository.GetByIdAsync
    /// "always Include Items" precedent.</summary>
    Task<LabOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>For the idempotency check in LabOrderService.CreateFromInvoiceAsync — a retried
    /// call for the same InvoiceId must return the existing order, never duplicate.</summary>
    Task<LabOrder?> GetByInvoiceIdAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>Loads the full order (same graph as GetByIdAsync) that owns the given item —
    /// every one of LabOrderService's per-item mutator methods needs the whole aggregate to
    /// mutate the one item and return a consistent, fully up-to-date LabOrderResponse.</summary>
    Task<LabOrder?> GetByItemIdAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>The lab list's page. <paramref name="invoiceIds"/>, when given, keeps only the
    /// orders of those bills: the payment filter, worked out by Billing (ADR-219).</summary>
    Task<(IReadOnlyList<LabOrder> Items, int TotalCount)> GetPagedAsync(
        LabOrderListQuery query, IReadOnlyCollection<Guid>? invoiceIds, CancellationToken cancellationToken);

    /// <summary>The bills of every order the list's other filters match, for Billing to sort by
    /// payment status (ADR-219).</summary>
    Task<IReadOnlyList<Guid>> GetInvoiceIdsAsync(LabOrderListQuery query, CancellationToken cancellationToken);

    /// <summary>ADR-270: when results were last saved on the order of each of these bills, for
    /// the bills whose order has any saved. Read without tracking; no full graph.</summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> GetResultsSavedAtByInvoiceAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<LabOrder>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>For IPD's Laboratory tab — every order placed directly from a given admission
    /// (LabOrder.CreateForAdmission), newest first, mirroring GetByPatientIdAsync.</summary>
    Task<IReadOnlyList<LabOrder>> GetByAdmissionIdAsync(Guid admissionId, CancellationToken cancellationToken);

    /// <summary>Aggregated worklist dashboard counts for the current tenant — see
    /// Contracts/LabOrderContracts.cs's LabDashboardSummaryResponse for what each tile means.</summary>
    Task<LabDashboardSummaryResponse> GetDashboardCountsAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
