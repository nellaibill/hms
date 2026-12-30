using HMS.Modules.Billing.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Billing.Domain;

/// <summary>
/// One payment transaction recorded against an <see cref="InvoiceLineItem"/> — the real
/// receipt trail the mock store never had (it only flipped a line item's status with no
/// record of when/how/how-much was actually collected). CreatedAt/CreatedBy (from Entity)
/// are the paid-at timestamp and the staff member who recorded it; no separate fields are
/// needed for either.
/// </summary>
internal class Payment : Entity
{
    public Guid InvoiceId { get; private set; }
    public Guid InvoiceLineItemId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }

    /// <summary>Optional receptionist-entered transaction/reference number (UPI ref, card
    /// slip, bank transfer UTR, etc.) — free text, not validated against any external
    /// gateway. Null for cash or when the payer didn't provide one.</summary>
    public string? ReferenceNumber { get; private set; }

    /// <summary>The IP advance (IPD's AdmissionAdvance) this line was paid from, on an IPD final
    /// bill (ADR-257); null for money taken at the counter. That money was taken — and is counted
    /// in collections — on the advance's own day, so collections leave this payment out.</summary>
    public Guid? AdvanceId { get; private set; }

    // Required by EF Core materialization.
    private Payment()
    {
    }

    private Payment(
        Guid id,
        Guid invoiceId,
        Guid invoiceLineItemId,
        decimal amount,
        PaymentMethod method,
        string? referenceNumber,
        Guid? createdBy,
        Guid? advanceId)
        : base(id, createdBy)
    {
        InvoiceId = invoiceId;
        InvoiceLineItemId = invoiceLineItemId;
        Amount = amount;
        Method = method;
        ReferenceNumber = string.IsNullOrWhiteSpace(referenceNumber) ? null : referenceNumber.Trim();
        AdvanceId = advanceId;
    }

    public static Payment Create(Guid invoiceId, Guid invoiceLineItemId, decimal amount, PaymentMethod method, string? referenceNumber, Guid? createdBy, Guid? advanceId = null)
    {
        return new Payment(Guid.CreateVersion7(), invoiceId, invoiceLineItemId, amount, method, referenceNumber, createdBy, advanceId);
    }
}
