namespace HMS.Modules.Billing.Contracts;

/// <summary>Lifecycle of an OP bill revert request (ADR-106) — raised Pending by billing staff,
/// then decided once by a Super Admin.</summary>
public enum InvoiceRevertRequestStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>Asks a Super Admin to revert (cancel) an OP bill — the reason is required, since it
/// is what the Super Admin decides on and what the reverted invoice keeps as its void reason.</summary>
public record CreateInvoiceRevertRequest
{
    public string Reason { get; init; } = string.Empty;
}

public record ApproveInvoiceRevertRequest
{
    public string? Notes { get; init; }
}

/// <summary>Notes are required for a rejection, so the requester knows why.</summary>
public record RejectInvoiceRevertRequest
{
    public string Notes { get; init; } = string.Empty;
}

public record InvoiceRevertRequestResponse
{
    public Guid Id { get; init; }
    public Guid InvoiceId { get; init; }

    /// <summary>Invoice number, patient and amounts are snapshotted when the request is raised,
    /// so the Super Admin's list reads without loading every invoice.</summary>
    public string InvoiceNumber { get; init; } = string.Empty;
    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;
    public decimal NetAmount { get; init; }

    /// <summary>What had been collected on the bill when the request was raised — the amount the
    /// counter refunds once the revert is approved.</summary>
    public decimal PaidAmount { get; init; }

    public string Reason { get; init; } = string.Empty;
    public InvoiceRevertRequestStatus Status { get; init; }
    public Guid? RequestedBy { get; init; }
    public string? RequestedByName { get; init; }
    public DateTime RequestedAt { get; init; }
    public Guid? DecidedBy { get; init; }
    public string? DecidedByName { get; init; }
    public DateTime? DecidedAt { get; init; }
    public string? DecisionNotes { get; init; }
}

/// <summary>The revert state of one invoice — backs the invoice detail page's "Request Revert"
/// button and status banner.</summary>
public record InvoiceRevertStatusResponse
{
    /// <summary>True when a new revert request may be raised on this invoice right now.</summary>
    public bool CanRequest { get; init; }

    /// <summary>Why <see cref="CanRequest"/> is false (not an OP bill, already voided, a request
    /// already pending); null when it's true.</summary>
    public string? IneligibleReason { get; init; }

    /// <summary>The only thing stopping a request is a completed scan on the bill (ADR-212):
    /// the page keeps its Cancel button and shows <see cref="IneligibleReason"/> in a popup
    /// instead.</summary>
    public bool LockedByCompletedScan { get; init; }

    /// <summary>The only thing stopping a request is a lab test the lab has completed (ADR-250):
    /// as with a completed scan, the page keeps its Cancel button and shows
    /// <see cref="IneligibleReason"/> in a popup.</summary>
    public bool LockedByCompletedLab { get; init; }

    /// <summary>The caller is an Admin or a Super Admin (ADR-228): their cancellation applies at
    /// once, with no approval asked for, whatever Settings → Billing Approvals says.</summary>
    public bool CancelsWithoutApproval { get; init; }

    /// <summary>Every revert request raised on this invoice, newest first.</summary>
    public IReadOnlyList<InvoiceRevertRequestResponse> Requests { get; init; } = [];
}

/// <summary>Standard paging shape (docs/ApiStandards.md §6) plus a status filter.</summary>
public record InvoiceRevertRequestListQuery
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public InvoiceRevertRequestStatus? Status { get; init; }

    /// <summary>ADR-281: set by the API for a role held to yesterday and today. Requests still waiting for a
    /// decision are listed whatever their day; the others only if raised or decided from here on.</summary>
    public DateTimeOffset? HistoryFrom { get; init; }
}

/// <summary>The Cancelled Bills report's period (ADR-188): bills whose cancellation was approved
/// in it, by the moment of approval. Same shape and limits as <see cref="CollectionListQuery"/>.</summary>
public record CancelledBillListQuery
{
    /// <summary>Start of the period, inclusive.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>End of the period, exclusive. At most 366 days after <see cref="From"/>.</summary>
    public DateTimeOffset? To { get; init; }
}

/// <summary>
/// One cancelled OP bill for the Cancelled Bills report (ADR-188) — an approved cancellation
/// request (ADR-106) with the bill it cancelled. Patient, number and amounts are the request's
/// snapshot; the bill date and the doctors come from the bill itself.
/// </summary>
public record CancelledBillResponse
{
    public Guid RevertRequestId { get; init; }
    public Guid InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;

    /// <summary>When the bill was made; null only if the bill can no longer be found.</summary>
    public DateTime? BilledAt { get; init; }

    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;

    /// <summary>The bill's net amount when cancellation was asked for.</summary>
    public decimal NetAmount { get; init; }

    /// <summary>What had been collected on the bill when it was cancelled — the refund owed.</summary>
    public decimal RefundedAmount { get; init; }

    public string Reason { get; init; } = string.Empty;
    public string? RequestedByName { get; init; }
    public DateTime RequestedAt { get; init; }

    /// <summary>Who approved the cancellation — the requester themself when cancellation approval
    /// is switched off (see <see cref="AutoApproved"/>).</summary>
    public string? CancelledByName { get; init; }

    public DateTime CancelledAt { get; init; }
    public string? DecisionNotes { get; init; }

    /// <summary>True when the bill was cancelled at once because cancellation approval is switched
    /// off for the hospital (ADR-136), so no Super Admin decided it.</summary>
    public bool AutoApproved { get; init; }

    /// <summary>The consultants the bill's lines were billed to (BilledConsultantId), each once —
    /// the report's Doctor column and filter.</summary>
    public IReadOnlyList<string> ConsultantIds { get; init; } = [];

    /// <summary>The kinds of charge on the bill, each once.</summary>
    public IReadOnlyList<BillingType> BillingTypes { get; init; } = [];
}
