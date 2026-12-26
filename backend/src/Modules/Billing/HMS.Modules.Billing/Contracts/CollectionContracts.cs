using PatientsContracts = HMS.Modules.Patients.Contracts;

namespace HMS.Modules.Billing.Contracts;

/// <summary>
/// Query for <c>GET invoices/collections</c> (ADR-125): the payments taken in a period. Both
/// ends are instants, not dates, so the caller decides where a day starts — the Collection
/// Summary sends the hospital's local midnight, which a server running on UTC can't know.
/// </summary>
public record CollectionListQuery
{
    /// <summary>Start of the period, inclusive.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>End of the period, exclusive. At most 366 days after <see cref="From"/>.</summary>
    public DateTimeOffset? To { get; init; }

    /// <summary>Only this bill's payments (ADR-280), for its printout. A bill can be opened on any
    /// day, so a role held to yesterday and today still gets them for an older one.</summary>
    public Guid? InvoiceId { get; init; }
}

/// <summary>
/// One payment as money actually received (ADR-125): when, how much and how, with the bill
/// line it paid for, so the Collection Summary can split it into consultant and hospital
/// amounts the same way OP Report splits a line. Payments on voided bills (a plain void or an
/// approved revert, whose money goes back) are never returned.
/// </summary>
public record CollectionPaymentResponse
{
    public Guid PaymentId { get; init; }

    /// <summary>When the payment was recorded (UTC).</summary>
    public DateTime PaidAt { get; init; }
    public decimal Amount { get; init; }
    public PaymentMethod Method { get; init; }
    public string? ReferenceNumber { get; init; }
    public Guid InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;

    /// <summary>The visit's encounter type (OP/IP/Emergency/DayCare/Observation); null when the
    /// visit can't be found.</summary>
    public PatientsContracts.VisitType? EncounterType { get; init; }

    /// <summary>The bill line this payment was for. On an IP advance's own row (no bill yet), an
    /// "IP advance" Inpatient Charge line for its amount.</summary>
    public InvoiceLineItemResponse LineItem { get; init; } = new();

    /// <summary>Where the money came from (ADR-257).</summary>
    public CollectionSource Source { get; init; }
}

/// <summary>Where a collection row's money came from (ADR-257).</summary>
public enum CollectionSource
{
    /// <summary>Taken at the counter against a bill line.</summary>
    Counter,

    /// <summary>Taken as an IP advance, on the day it was taken. There is no bill yet:
    /// InvoiceId is empty and InvoiceNumber is the admission number.</summary>
    IpAdvance,

    /// <summary>A final-bill line paid from an IP advance. That money was taken, and counted, on
    /// the advance's own day, so a report of money taken leaves this row out; the bill's own
    /// print still shows it as how the bill was paid.</summary>
    FromIpAdvance,
}

/// <summary>
/// The IP advances taken in a period, for the collections list (ADR-257). IPD keeps advances in
/// its own ledger (ADR-067) and Billing can't reference IPD, so IPD implements this.
/// </summary>
public interface IIpAdvanceReceipts
{
    /// <summary>Advances taken in [<paramref name="fromUtc"/>, <paramref name="toUtc"/>), oldest first.</summary>
    Task<IReadOnlyList<IpAdvanceReceipt>> GetTakenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);
}

/// <summary>One IP advance as money taken (ADR-257).</summary>
public record IpAdvanceReceipt
{
    public Guid AdvanceId { get; init; }

    /// <summary>When it was taken (UTC).</summary>
    public DateTime TakenAt { get; init; }
    public decimal Amount { get; init; }
    public PaymentMethod Method { get; init; }
    public string? ReferenceNumber { get; init; }
    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;
    public string AdmissionNumber { get; init; } = string.Empty;
}
