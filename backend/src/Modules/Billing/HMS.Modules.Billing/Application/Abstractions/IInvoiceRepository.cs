using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;

namespace HMS.Modules.Billing.Application.Abstractions;

/// <summary>
/// Defined here (Application) and implemented in Infrastructure, per the dependency
/// inversion rule in docs/DeveloperHandbook.md — Application never references EF Core types.
/// </summary>
internal interface IInvoiceRepository
{
    Task AddAsync(Invoice invoice, CancellationToken cancellationToken);

    /// <summary>Always includes Items — an Invoice is never meaningfully read without
    /// its line items (mirrors Patients' IPatientRepository.GetByIdAsync + Registrations).</summary>
    Task<Invoice?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The invoices with these ids, with their items, read-only (ADR-219's lab payment
    /// statuses). Ids not found are left out.</summary>
    Task<IReadOnlyList<Invoice>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<(IReadOnlyList<Invoice> Items, int TotalCount)> GetPagedAsync(InvoiceListQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<Invoice>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>(invoice CreatedAt, line BillingType, line Total) for every line of every
    /// non-voided invoice since a UTC instant — the Executive Dashboard's revenue charts (DASH-01).</summary>
    Task<IReadOnlyList<(DateTime CreatedAt, BillingType BillingType, decimal Total)>> GetLineTotalsSinceAsync(DateTime fromUtc, string? consultantId, CancellationToken cancellationToken);

    /// <summary>The Procedures List's backing query — one row per BillingType.Procedure
    /// invoice line item, joined with its owning Invoice for patient display fields, paged/
    /// filtered per ProcedureListQuery. See ProcedureLineItemRow's own doc comment for why
    /// this returns a plain projection rather than the InvoiceLineItem/Invoice entities.</summary>
    Task<(IReadOnlyList<ProcedureLineItemRow> Items, int TotalCount)> GetProcedureLineItemsPagedAsync(ProcedureListQuery query, CancellationToken cancellationToken);

    /// <summary>The Radiology list's backing query (ADR-210) — one row per BillingType.Radiology
    /// invoice line, voided bills included (shown as cancelled), latest bill first, paged and
    /// narrowed per <paramref name="filter"/>.</summary>
    Task<(IReadOnlyList<RadiologyLineItemRow> Items, int TotalCount)> GetRadiologyLineItemsPagedAsync(RadiologyLineFilter filter, CancellationToken cancellationToken);

    /// <summary>Every payment recorded in [<paramref name="fromUtc"/>, <paramref name="toUtc"/>),
    /// oldest first, each with its invoice (Items included) — the Collection Summary (ADR-125).
    /// The invoice's lines include removed (soft-deleted) ones, so the payment and refund of a lab
    /// test taken off a paid bill (ADR-224) still find their line (ADR-225).
    /// Payments on voided invoices are left out. Read-only (not tracked).</summary>
    Task<IReadOnlyList<(Payment Payment, Invoice Invoice)>> GetPaymentsTakenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
