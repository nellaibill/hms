using HMS.Modules.Billing.Contracts;
using HMS.Shared.Kernel;
using VisitType = HMS.Modules.Patients.Contracts.VisitType;

namespace HMS.Modules.Billing.Domain;

/// <summary>One line to create, passed into <see cref="Invoice.Create"/> — the Application
/// layer's shape for a not-yet-persisted <see cref="InvoiceLineItem"/>. Internal like the
/// rest of Domain/Application (docs/DecisionLog.md ADR-006): Contracts' own
/// CreateInvoiceLineItemRequest is the public-facing equivalent InvoiceService maps from.</summary>
internal sealed record InvoiceLineItemSpec(
    BillingType BillingType,
    string? DepartmentId,
    string? ConsultantId,
    string? ServiceId,
    Guid? PackageId,
    int Quantity,
    decimal UnitPrice,
    decimal Discount,
    bool DiscountApproved,
    string? DiscountApprovedBy,
    Guid? RateOptionId = null,
    string? RateOptionName = null,
    bool IsBedside = false,
    decimal? BedsideAmount = null,
    decimal? BedsideDoctorCharge = null,
    decimal? UnitCost = null,
    decimal? UnitDoctorShare = null,
    decimal? DoctorCharge = null,
    string? CustomServiceName = null,
    decimal? HospitalSharePercent = null,
    Guid? OutsideLabId = null);

/// <summary>
/// The bill for one visit — Reception &amp; Registration's Billing step and the standalone OPD
/// Billing Entry screen both create one of these per patient encounter. Patient name/UHID
/// are snapshotted at creation rather than a live join to Patients (see
/// frontend/web/src/features/billing/types.ts's identical rationale, and
/// docs/DecisionLog.md ADR-008 on why Billing stays out of Patient-edit's blast radius): an
/// invoice should keep showing who it was billed to even if the patient record is edited
/// later. Gross/discount/net totals are computed once at creation from the line items given
/// and stored, not recomputed on every read — a saved invoice is a settled transaction
/// record, not a live-recalculating view.
/// </summary>
internal class Invoice : Entity
{
    public string InvoiceNumber { get; private set; } = null!;
    public Guid PatientId { get; private set; }
    public Guid VisitId { get; private set; }
    public string PatientName { get; private set; } = null!;
    public string PatientUhid { get; private set; } = null!;

    /// <summary>The encounter type of the visit this bill was raised for (OP/IP/Emergency/Day
    /// Care/Observation), saved when the bill is made so Accounts and Finance can list OP and IP
    /// bills apart (ADR-134). An IPD final bill has no visit of its own, so it is saved as IP.
    /// Null when the bill has no visit and isn't an IPD final bill (counted under OP).</summary>
    public VisitType? EncounterType { get; private set; }

    public decimal GrossAmount { get; private set; }
    public decimal TotalDiscount { get; private set; }
    public decimal NetAmount { get; private set; }

    private readonly List<InvoiceLineItem> _items = [];

    /// <summary>The bill's lines, leaving out any taken off by <see cref="RemoveLine"/> (ADR-193) or <see cref="RemoveRefundedLine"/> (ADR-224)
    /// — a removed line stays in the backing list, soft-deleted, until it is saved. In the order
    /// they were billed (<see cref="InvoiceLineItem.LineNumber"/>, ADR-247): the database hands
    /// a bill's lines back in no set order.</summary>
    public IReadOnlyCollection<InvoiceLineItem> Items => _items
        .Where(i => !i.IsDeleted)
        .OrderBy(i => i.LineNumber)
        .ThenBy(i => i.CreatedAt)
        .ThenBy(i => i.Id)
        .ToList()
        .AsReadOnly();

    /// <summary>A line of this bill by id, removed ones included — a payment or refund taken on a
    /// lab test later removed from a paid bill (ADR-224) still belongs to its line.</summary>
    public InvoiceLineItem? FindLineIncludingRemoved(Guid lineId) => _items.FirstOrDefault(i => i.Id == lineId);

    public bool IsVoided { get; private set; }
    public DateTime? VoidedAt { get; private set; }
    public Guid? VoidedBy { get; private set; }
    public string? VoidReason { get; private set; }

    /// <summary>True when the void came from an approved revert request (ADR-106) rather than a
    /// plain <see cref="Void"/> — <see cref="IsVoided"/> is set either way.</summary>
    public bool IsReverted { get; private set; }

    /// <summary>The state of this bill's latest <see cref="InvoiceDiscountRequest"/> (ADR-109) —
    /// null when none was ever raised. While Pending the bill can't take a payment: the amount
    /// owed isn't settled until a Super Admin decides.</summary>
    public InvoiceDiscountRequestStatus? DiscountStatus { get; private set; }

    /// <summary>Derived, not stored — Paid only once every line item is Paid, matching
    /// frontend/web/src/features/billing/billingCalculations.ts's getOverallPaymentStatus.</summary>
    public PaymentStatus PaymentStatus =>
        Items is { Count: > 0 } items && items.All(i => i.PaymentStatus == Contracts.PaymentStatus.Paid)
            ? Contracts.PaymentStatus.Paid
            : Contracts.PaymentStatus.Pending;

    // Required by EF Core materialization.
    private Invoice()
    {
    }

    private Invoice(
        Guid id,
        string invoiceNumber,
        Guid patientId,
        Guid visitId,
        string patientName,
        string patientUhid,
        Guid? createdBy)
        : base(id, createdBy)
    {
        InvoiceNumber = invoiceNumber;
        PatientId = patientId;
        VisitId = visitId;
        PatientName = patientName;
        PatientUhid = patientUhid;
    }

    /// <summary>Builds the invoice and every one of its line items in one call — matches the
    /// UI's actual use case (a bill is entered and saved as one counter transaction, not
    /// assembled incrementally against a persisted draft). Rejects an empty item list: an
    /// invoice with nothing billed isn't a record worth keeping, mirroring
    /// mockBillingStore.ts's saveBillingForPatient returning null for the same case —
    /// enforced by InvoiceService/CreateInvoiceRequestValidator before this is ever called,
    /// so Create itself can assume `items` is non-empty.</summary>
    public static Invoice Create(
        string invoiceNumber,
        Guid patientId,
        Guid visitId,
        string patientName,
        string patientUhid,
        IReadOnlyList<InvoiceLineItemSpec> items,
        Guid? createdBy,
        VisitType? encounterType = null)
    {
        Guard.AgainstNullOrWhiteSpace(invoiceNumber, nameof(invoiceNumber));
        Guard.AgainstNullOrWhiteSpace(patientName, nameof(patientName));
        Guard.AgainstNullOrWhiteSpace(patientUhid, nameof(patientUhid));

        var invoice = new Invoice(
            Guid.CreateVersion7(),
            invoiceNumber.Trim(),
            patientId,
            visitId,
            NameCase.Format(patientName.Trim()), // ADR-182
            patientUhid.Trim(),
            createdBy)
        {
            EncounterType = encounterType,
        };

        foreach (var spec in items)
        {
            var line = NewLine(invoice.Id, spec, createdBy);
            line.SetLineNumber(invoice._items.Count + 1);
            invoice._items.Add(line);
        }

        invoice.RecalculateTotals();

        return invoice;
    }

    private static InvoiceLineItem NewLine(Guid invoiceId, InvoiceLineItemSpec spec, Guid? createdBy)
        => InvoiceLineItem.Create(
            invoiceId,
            spec.BillingType,
            spec.DepartmentId,
            spec.ConsultantId,
            spec.ServiceId,
            spec.PackageId,
            spec.Quantity,
            spec.UnitPrice,
            spec.Discount,
            spec.DiscountApproved,
            spec.DiscountApprovedBy,
            createdBy,
            spec.RateOptionId,
            spec.RateOptionName,
            spec.IsBedside,
            spec.BedsideAmount,
            spec.BedsideDoctorCharge,
            spec.UnitCost,
            spec.UnitDoctorShare,
            spec.DoctorCharge,
            spec.CustomServiceName,
            spec.HospitalSharePercent,
            spec.OutsideLabId);

    private void RecalculateTotals()
    {
        var items = Items;
        GrossAmount = items.Sum(i => i.Quantity * i.UnitPrice);
        TotalDiscount = items.Sum(i => i.Discount);
        NetAmount = Math.Max(GrossAmount - TotalDiscount, 0m);
    }

    private InvoiceLineItem ActiveLine(Guid lineId) => _items.First(i => i.Id == lineId && !i.IsDeleted);

    private void EnsureEditable()
    {
        if (IsVoided)
        {
            throw new InvalidOperationException("A voided invoice can't be edited.");
        }
    }

    /// <summary>
    /// ADR-193: moves the bill to another patient or visit, or refreshes the patient's name and
    /// UHID on it. The name is formatted as at creation (ADR-182). Caller (InvoiceService) has
    /// checked the patient and visit and worked out the visit's encounter type.
    /// </summary>
    public void ChangePatient(Guid patientId, Guid visitId, string patientName, string patientUhid, VisitType? encounterType, Guid? updatedBy)
    {
        EnsureEditable();
        Guard.AgainstNullOrWhiteSpace(patientName, nameof(patientName));
        Guard.AgainstNullOrWhiteSpace(patientUhid, nameof(patientUhid));

        PatientId = patientId;
        VisitId = visitId;
        PatientName = NameCase.Format(patientName.Trim());
        PatientUhid = patientUhid.Trim();
        EncounterType = encounterType;
        MarkUpdated(updatedBy);
    }

    /// <summary>ADR-193: a line added when the bill is edited — while nothing on the bill is
    /// paid, or a lab test added to a paid bill, which the caller then marks paid with a payment
    /// dated the edit (ADR-224). The caller (InvoiceService) checks which.</summary>
    public InvoiceLineItem AddLine(InvoiceLineItemSpec spec, Guid? createdBy)
    {
        EnsureEditable();
        var line = NewLine(Id, spec, createdBy);
        // After every line, removed ones included, until ArrangeLines puts it where it was billed.
        line.SetLineNumber(_items.Count == 0 ? 1 : _items.Max(i => i.LineNumber) + 1);
        _items.Add(line);
        RecalculateTotals();
        MarkUpdated(createdBy);
        return line;
    }

    /// <summary>
    /// ADR-247: numbers the bill's lines in <paramref name="lineIdsInOrder"/> — the order an edit
    /// listed them in — so a line added or swapped in by the edit sits where it was billed, not
    /// at the end. A line the list leaves out keeps its place after the listed ones.
    /// </summary>
    public void ArrangeLines(IReadOnlyList<Guid> lineIdsInOrder)
    {
        var position = lineIdsInOrder
            .Distinct()
            .Select((id, index) => (id, index))
            .ToDictionary(entry => entry.id, entry => entry.index);
        var ordered = Items
            .OrderBy(line => position.TryGetValue(line.Id, out var index) ? index : int.MaxValue)
            .ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            ordered[index].SetLineNumber(index + 1);
        }
    }

    /// <summary>ADR-193: rewrites an unpaid line from an edit — see
    /// <see cref="InvoiceLineItem.Revise"/>.</summary>
    public void ReviseLine(Guid lineId, InvoiceLineItemSpec spec, Guid? updatedBy)
    {
        EnsureEditable();
        ActiveLine(lineId).Revise(spec, updatedBy);
        RecalculateTotals();
        MarkUpdated(updatedBy);
    }

    /// <summary>ADR-193: another consultant on a line, paid or not — see
    /// <see cref="InvoiceLineItem.ChangeConsultant"/>. Amounts don't change.</summary>
    public void ChangeLineConsultant(Guid lineId, string? departmentId, string? consultantId, (decimal? UnitCost, decimal? UnitDoctorShare)? cost, Guid? updatedBy)
    {
        EnsureEditable();
        ActiveLine(lineId).ChangeConsultant(departmentId, consultantId, cost, updatedBy);
        MarkUpdated(updatedBy);
    }

    /// <summary>
    /// ADR-193: takes an unpaid line off the bill when it is edited. Soft-deleted, so it drops
    /// out of the bill and every report but stays on record. A bill keeps at least one line —
    /// the caller adds new lines before removing old ones.
    /// </summary>
    public void RemoveLine(Guid lineId, Guid? deletedBy)
        => RemoveLineCore(lineId, refunded: false, deletedBy);

    /// <summary>
    /// ADR-224: takes a paid lab test off a paid bill when it is edited. The caller
    /// (InvoiceService) has recorded the refund — a Payment of minus the line's total, dated the
    /// edit — so the day the bill was paid keeps its collection and the edit's day shows the
    /// money going back. Soft-deleted like <see cref="RemoveLine"/>.
    /// </summary>
    public void RemoveRefundedLine(Guid lineId, Guid? deletedBy)
        => RemoveLineCore(lineId, refunded: true, deletedBy);

    private void RemoveLineCore(Guid lineId, bool refunded, Guid? deletedBy)
    {
        EnsureEditable();
        var line = ActiveLine(lineId);
        if (!refunded && line.PaymentStatus == Contracts.PaymentStatus.Paid)
        {
            throw new InvalidOperationException("A paid line can't be removed from a bill without a refund.");
        }
        if (Items.Count == 1)
        {
            throw new InvalidOperationException("A bill must keep at least one line.");
        }

        line.SoftDelete(deletedBy);
        RecalculateTotals();
        MarkUpdated(deletedBy);
    }

    /// <summary>Caller (InvoiceService) is responsible for creating the corresponding
    /// Payment record and has already verified <paramref name="itemId"/> belongs to this
    /// invoice and isn't already Paid.</summary>
    public InvoiceLineItem MarkItemPaid(Guid itemId, Guid? updatedBy)
    {
        var item = _items.First(i => i.Id == itemId);
        item.MarkPaid(updatedBy);
        return item;
    }

    /// <summary>
    /// Cancels the invoice — a mis-billed invoice can otherwise never be corrected, only
    /// superseded by a second one, leaving the wrong one live forever. Deliberately not the
    /// base Entity's SoftDelete: a voided invoice must stay visible/queryable (it's still a
    /// real record for audit purposes), not disappear from every query like a deleted row.
    /// Blocked once any payment has been recorded — reversing real collected money needs a
    /// refund process, not a void, and no refund feature exists yet. Caller (InvoiceService)
    /// has already checked both preconditions (not already voided, no paid items) so it can
    /// return a proper Result.Failure instead of this throwing; the checks are repeated here
    /// too since they're genuine invariants of a voided Invoice, not just HTTP-layer concerns.
    /// </summary>
    public void Void(string reason, Guid? voidedBy)
    {
        Guard.AgainstNullOrWhiteSpace(reason, nameof(reason));
        if (IsVoided)
        {
            throw new InvalidOperationException("This invoice has already been voided.");
        }
        if (_items.Any(i => i.PaymentStatus == Contracts.PaymentStatus.Paid))
        {
            throw new InvalidOperationException("An invoice with a recorded payment cannot be voided.");
        }

        IsVoided = true;
        VoidedAt = DateTime.UtcNow;
        VoidedBy = voidedBy;
        VoidReason = reason.Trim();
        if (DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            DiscountStatus = InvoiceDiscountRequestStatus.Cancelled;
        }
        MarkUpdated(voidedBy);
    }

    /// <summary>A discount request on this bill is now waiting for approval (ADR-109).</summary>
    public void MarkDiscountPending(Guid? updatedBy)
    {
        DiscountStatus = InvoiceDiscountRequestStatus.Pending;
        MarkUpdated(updatedBy);
    }

    /// <summary>Every part of the bill's discount request has been decided (ADR-111) — Approved,
    /// Rejected or PartlyApproved. The approved parts' discounts are already on the lines (see
    /// <see cref="ApplyDiscount"/>); the bill can be paid again.</summary>
    public void MarkDiscountDecided(InvoiceDiscountRequestStatus status, Guid? updatedBy)
    {
        if (status is InvoiceDiscountRequestStatus.Pending or InvoiceDiscountRequestStatus.Cancelled)
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "A decided discount is Approved, Rejected or PartlyApproved.");
        }

        DiscountStatus = status;
        MarkUpdated(updatedBy);
    }

    /// <summary>
    /// Applies an approved discount (ADR-109) to the given lines and recomputes the bill's
    /// discount and net totals. Callers (InvoiceService for a Super Admin's own bill,
    /// InvoiceDiscountService on approving a part) have already checked the bill isn't voided and
    /// every line is on it and unpaid. Leaves <see cref="DiscountStatus"/> alone: other parts of
    /// the request may still be waiting — callers set it with <see cref="MarkDiscountDecided"/>.
    /// </summary>
    public void ApplyDiscount(IReadOnlyCollection<(Guid LineItemId, decimal Discount)> lines, string? approvedByName, Guid? approvedBy)
    {
        if (IsVoided)
        {
            throw new InvalidOperationException("A voided invoice can't be discounted.");
        }

        foreach (var (lineItemId, discount) in lines)
        {
            _items.First(i => i.Id == lineItemId).ApplyDiscount(discount, approvedByName, approvedBy);
        }

        RecalculateTotals();
        MarkUpdated(approvedBy);
    }

    /// <summary>
    /// ADR-238: applies a discount given from Edit Bill to lines that are already paid, and
    /// recomputes the bill's totals. The caller records each line's refund (a Payment of minus its
    /// discount). Like <see cref="ApplyDiscount"/>, leaves <see cref="DiscountStatus"/> alone.
    /// </summary>
    public void ApplyRefundedDiscount(IReadOnlyCollection<(Guid LineItemId, decimal Discount)> lines, string? approvedByName, Guid? approvedBy)
    {
        if (IsVoided)
        {
            throw new InvalidOperationException("A voided invoice can't be discounted.");
        }

        foreach (var (lineItemId, discount) in lines)
        {
            _items.First(i => i.Id == lineItemId).ApplyRefundedDiscount(discount, approvedByName, approvedBy);
        }

        RecalculateTotals();
        MarkUpdated(approvedBy);
    }

    /// <summary>
    /// Reverts an OP bill once a Super Admin approves its <see cref="InvoiceRevertRequest"/>
    /// (ADR-106). Unlike <see cref="Void"/> this is allowed after payment: the invoice is voided
    /// (so every report and ledger total drops it) and flagged <see cref="IsReverted"/>, while
    /// its line items and Payment rows stay as they were — the record of what was collected
    /// before the counter refunded it. Caller (InvoiceRevertService) has already checked the
    /// invoice isn't voided.
    /// </summary>
    public void Revert(string reason, Guid? approvedBy)
    {
        Guard.AgainstNullOrWhiteSpace(reason, nameof(reason));
        if (IsVoided)
        {
            throw new InvalidOperationException("This invoice has already been voided.");
        }

        IsVoided = true;
        IsReverted = true;
        VoidedAt = DateTime.UtcNow;
        VoidedBy = approvedBy;
        VoidReason = reason.Trim();
        MarkUpdated(approvedBy);
    }
}
