namespace HMS.Modules.Laboratory.Contracts;

/// <summary>
/// What the lab may know about a lab order's bill (ADR-219): whether it is paid, and which lab
/// tests are on it. Defined here and implemented by Billing, which already references this
/// module (it raises the lab orders), so the lab reads its bills without a reference back to
/// Billing and without the finance-billing permissions that open the bills themselves.
/// </summary>
public interface ILabBillLookup
{
    /// <summary>The payment status of each bill found, by invoice id; a bill not found is left out.</summary>
    Task<IReadOnlyDictionary<Guid, LabPaymentStatus>> GetPaymentStatusesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);

    /// <summary>The bill's number, date, payment status and Laboratory lines; null when not found.</summary>
    Task<LabOrderBillResponse?> GetBillAsync(Guid invoiceId, CancellationToken cancellationToken);
}

/// <summary>A lab order's bill as the lab sees it (ADR-219): its Laboratory lines only.</summary>
public record LabOrderBillResponse
{
    public Guid InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public DateTime BilledAt { get; init; }
    public LabPaymentStatus PaymentStatus { get; init; }
    public IReadOnlyList<LabOrderBillLineResponse> Lines { get; init; } = [];

    /// <summary>The lab lines' total after discount, and the part of it paid.</summary>
    public decimal LabTotal { get; init; }
    public decimal PaidTotal { get; init; }
}

/// <summary>One Laboratory line of the bill: a test, a package or an "Others" lab line.</summary>
public record LabOrderBillLineResponse
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsPackage { get; init; }
    public string? ConsultantName { get; init; }
    public int Quantity { get; init; }

    /// <summary>Quantity × unit price, before the discount.</summary>
    public decimal Price { get; init; }
    public decimal Discount { get; init; }

    /// <summary>The line's total after its discount: Price − Discount.</summary>
    public decimal Amount { get; init; }
    public bool IsPaid { get; init; }
}
