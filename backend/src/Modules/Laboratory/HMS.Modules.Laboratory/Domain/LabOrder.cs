using HMS.Modules.Laboratory.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Laboratory.Domain;

/// <summary>One item to add, passed into <see cref="LabOrder.Create"/> — the Application
/// layer's shape for a not-yet-persisted <see cref="LabOrderItem"/>. Internal like the rest of
/// Domain/Application: Contracts' own CreateLabOrderLineRequest is the public-facing shape
/// LabOrderService maps from (expanding a package into one LabOrderItemSpec per resolved
/// service first). InvoiceLineItemId isn't part of the spec shape the handbook's Invoice.cs
/// precedent names explicitly, but LabOrderItem's own InvoiceLineItemId field requires it —
/// it's carried here since LabOrder.Create/LabOrderItem.Create is the only place items are
/// ever constructed.</summary>
internal sealed record LabOrderItemSpec(
    Guid ServiceId,
    Guid? PackageId,
    string TestName,
    Guid? InvoiceLineItemId,
    Guid? DepartmentId,
    Guid? ConsultantId,
    LabSampleType? SampleType);

/// <summary>
/// The lab request for one Invoice OR one IPD Admission — two creation paths funnel into the
/// same aggregate/state machine (see Create vs CreateForAdmission). Invoice-originated orders
/// are created once, in-process, when Billing's InvoiceService.CreateAsync successfully
/// persists an invoice containing at least one BillingType.Laboratory line item (see
/// LabOrderService.CreateFromInvoiceAsync's idempotency check: a retried call for the same
/// InvoiceId returns the existing order rather than duplicating). Admission-originated orders
/// are created directly by a ward doctor via IPD's IPDLabOrderService — no invoice required —
/// closing the gap ADR-062 flagged when IPD's DoctorOrder deliberately excluded Laboratory.
/// InvoiceId/VisitId are therefore nullable: exactly one of InvoiceId/AdmissionId is set,
/// never both, never neither. PatientName/PatientUhid/Source are snapshotted at creation
/// rather than a live join, same rationale as Billing's own Invoice.PatientName/PatientUhid
/// (an order should keep showing who/what it was raised for even if the patient record or
/// visit is edited later). OverallStatus is computed, not stored — see its own doc comment for
/// the precedence ladder.
/// </summary>
internal class LabOrder : Entity
{
    public string LabOrderNumber { get; private set; } = null!;
    public Guid? InvoiceId { get; private set; }
    public Guid PatientId { get; private set; }
    public string PatientName { get; private set; } = null!;
    public string PatientUhid { get; private set; } = null!;
    public Guid? VisitId { get; private set; }

    /// <summary>App-level reference to HMS.Modules.IPD.Admission, no DB FK — same convention
    /// as every other cross-module reference in this codebase. Set only for orders created via
    /// CreateForAdmission; null for invoice-originated orders.</summary>
    public Guid? AdmissionId { get; private set; }

    /// <summary>Plain-string snapshot of whatever VisitType Billing resolved at order-creation
    /// time (e.g. "OP"/"IP") — not a separate Source enum; null when the visit lookup failed.</summary>
    public string? Source { get; private set; }

    public LabOrderPriority Priority { get; private set; } = LabOrderPriority.Routine;

    public DateTime? ReportGeneratedAt { get; private set; }
    public Guid? ReportGeneratedBy { get; private set; }
    public DateTime? ReportReleasedAt { get; private set; }
    public Guid? ReportReleasedBy { get; private set; }

    /// <summary>ADR-270: the last time results were saved on this order (Save result, result
    /// entry), printed on the lab report as its Report Generation Time. Saving again, to correct
    /// a result or add another test's, moves it on. Unlike ReportGeneratedAt it plays no part in
    /// OverallStatus.</summary>
    public DateTime? ResultsSavedAt { get; private set; }

    private readonly List<LabOrderItem> _items = [];

    /// <summary>The order's items, leaving out any taken off by <see cref="RemoveItem"/>
    /// (ADR-193) — a removed item stays in the backing list, soft-deleted, until it is saved.</summary>
    public IReadOnlyCollection<LabOrderItem> Items => _items.Where(i => !i.IsDeleted).ToList().AsReadOnly();

    /// <summary>Derived, never stored — see the precedence ladder below. Every branch is
    /// evaluated top-to-bottom, first match wins.</summary>
    public LabOrderStatus OverallStatus
    {
        get
        {
            var items = Items;

            if (ReportReleasedAt is not null)
            {
                return LabOrderStatus.Released;
            }

            if (ReportGeneratedAt is not null)
            {
                return LabOrderStatus.ReadyForRelease;
            }

            // Shouldn't happen in practice — Create requires at least one item — but a
            // computed property must still degrade gracefully rather than throw.
            if (items.Count == 0)
            {
                return LabOrderStatus.PendingCollection;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.RecollectionRequired))
            {
                return LabOrderStatus.RecollectionRequired;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.Rejected))
            {
                return LabOrderStatus.Rejected;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.CorrectionRequired))
            {
                return LabOrderStatus.CorrectionRequired;
            }

            if (items.All(i => i.Status == LabOrderItemStatus.Verified))
            {
                return LabOrderStatus.Verified;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.PendingVerification))
            {
                return LabOrderStatus.PendingVerification;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.ResultEntryInProgress))
            {
                return LabOrderStatus.ResultEntryInProgress;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.Processing))
            {
                return LabOrderStatus.Processing;
            }

            if (items.All(i => i.Status != LabOrderItemStatus.PendingCollection && i.Status != LabOrderItemStatus.Collected))
            {
                return LabOrderStatus.Received;
            }

            if (items.Any(i => i.Status == LabOrderItemStatus.Collected))
            {
                return LabOrderStatus.Collected;
            }

            return LabOrderStatus.PendingCollection;
        }
    }

    // Required by EF Core materialization.
    private LabOrder()
    {
    }

    private LabOrder(
        Guid id,
        string labOrderNumber,
        Guid? invoiceId,
        Guid patientId,
        string patientName,
        string patientUhid,
        Guid? visitId,
        Guid? admissionId,
        string? source,
        Guid? createdBy)
        : base(id, createdBy)
    {
        LabOrderNumber = labOrderNumber;
        InvoiceId = invoiceId;
        PatientId = patientId;
        PatientName = patientName;
        PatientUhid = patientUhid;
        VisitId = visitId;
        AdmissionId = admissionId;
        Source = source;
    }

    /// <summary>Builds the order and every one of its items in one call — mirrors Invoice.Create.
    /// Rejects an empty item list (LabOrderService is responsible for returning a proper
    /// Result.Failure(EmptyOrder) before ever calling this, same split as Invoice/
    /// CreateInvoiceRequestValidator's "reject empty invoice" precedent).</summary>
    public static LabOrder Create(
        string labOrderNumber,
        Guid invoiceId,
        Guid patientId,
        string patientName,
        string patientUhid,
        Guid visitId,
        string? source,
        IReadOnlyList<LabOrderItemSpec> items,
        Guid? createdBy)
    {
        Guard.AgainstNullOrWhiteSpace(labOrderNumber, nameof(labOrderNumber));
        Guard.AgainstNullOrWhiteSpace(patientName, nameof(patientName));
        Guard.AgainstNullOrWhiteSpace(patientUhid, nameof(patientUhid));
        if (items.Count == 0)
        {
            throw new ArgumentException("A lab order must have at least one item.", nameof(items));
        }

        var order = new LabOrder(
            Guid.CreateVersion7(),
            labOrderNumber.Trim(),
            invoiceId,
            patientId,
            NameCase.Format(patientName.Trim()), // ADR-182
            patientUhid.Trim(),
            visitId,
            null,
            string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
            createdBy);

        foreach (var spec in items)
        {
            order._items.Add(LabOrderItem.Create(order.Id, spec, createdBy));
        }

        return order;
    }

    /// <summary>The IPD counterpart to Create — no InvoiceId/VisitId (a ward doctor's order
    /// doesn't go through Billing first), Source is always the fixed literal "IPD" rather than
    /// a resolved VisitType snapshot. See this class's own doc comment for why both paths
    /// funnel into the same aggregate.</summary>
    public static LabOrder CreateForAdmission(
        string labOrderNumber,
        Guid admissionId,
        Guid patientId,
        string patientName,
        string patientUhid,
        IReadOnlyList<LabOrderItemSpec> items,
        Guid? createdBy)
    {
        Guard.AgainstNullOrWhiteSpace(labOrderNumber, nameof(labOrderNumber));
        Guard.AgainstNullOrWhiteSpace(patientName, nameof(patientName));
        Guard.AgainstNullOrWhiteSpace(patientUhid, nameof(patientUhid));
        if (items.Count == 0)
        {
            throw new ArgumentException("A lab order must have at least one item.", nameof(items));
        }

        var order = new LabOrder(
            Guid.CreateVersion7(),
            labOrderNumber.Trim(),
            null,
            patientId,
            NameCase.Format(patientName.Trim()), // ADR-182
            patientUhid.Trim(),
            null,
            admissionId,
            "IPD",
            createdBy);

        foreach (var spec in items)
        {
            order._items.Add(LabOrderItem.Create(order.Id, spec, createdBy));
        }

        return order;
    }

    /// <summary>No endpoint sets this at creation time yet — added for the worklist's own
    /// triage use later.</summary>
    public void UpdatePriority(LabOrderPriority priority, Guid? updatedBy)
    {
        Priority = priority;
        MarkUpdated(updatedBy);
    }

    /// <summary>ADR-270: results were just saved on this order's items (LabOrderService's
    /// SaveOrderResultsAsync): the report's Report Generation Time becomes now.</summary>
    public void RecordResultsSaved(Guid? actorId)
    {
        ResultsSavedAt = DateTime.UtcNow;
        MarkUpdated(actorId);
    }

    /// <summary>Caller (LabOrderService) pre-checks the same precondition to return a proper
    /// Result.Failure(NotAllItemsVerified) with a clear message; repeated here since it's a
    /// genuine invariant of a report-generated LabOrder, not just an HTTP-layer concern —
    /// same split as Invoice.Void's own doc comment.</summary>
    public void GenerateReport(Guid? actorId)
    {
        var items = Items;
        if (items.Count == 0 || !items.All(i => i.Status == LabOrderItemStatus.Verified))
        {
            throw new InvalidOperationException("Every item on this order must be Verified before a report can be generated.");
        }

        ReportGeneratedAt = DateTime.UtcNow;
        ReportGeneratedBy = actorId;
        MarkUpdated(actorId);
    }

    /// <summary>
    /// ADR-193: the bill this order was raised from was moved to another patient or visit, so
    /// the order follows it — its patient snapshot, visit and source are replaced. Billing has
    /// already refused the move if the lab has started on any item (see
    /// <see cref="LabOrderItem.IsStarted"/>): a sample is labelled for one patient.
    /// </summary>
    public void ChangePatient(Guid patientId, string patientName, string patientUhid, Guid visitId, string? source, Guid? updatedBy)
    {
        Guard.AgainstNullOrWhiteSpace(patientName, nameof(patientName));
        Guard.AgainstNullOrWhiteSpace(patientUhid, nameof(patientUhid));

        var name = NameCase.Format(patientName.Trim());
        var uhid = patientUhid.Trim();
        var trimmedSource = string.IsNullOrWhiteSpace(source) ? null : source.Trim();
        if (PatientId == patientId && PatientName == name && PatientUhid == uhid && VisitId == visitId && Source == trimmedSource)
        {
            return;
        }

        PatientId = patientId;
        PatientName = name;
        PatientUhid = uhid;
        VisitId = visitId;
        Source = trimmedSource;
        MarkUpdated(updatedBy);
    }

    /// <summary>ADR-193: tests added to the order when lines are added to (or changed on) the
    /// bill it came from.</summary>
    public void AddItems(IReadOnlyList<LabOrderItemSpec> items, Guid? createdBy)
    {
        foreach (var spec in items)
        {
            _items.Add(LabOrderItem.Create(Id, spec, createdBy));
        }

        MarkUpdated(createdBy);
    }

    /// <summary>
    /// ADR-193: takes a test off the order when its bill line is removed or changed to another
    /// test. Soft-deleted, so it drops out of every list but stays on record. Only a test the lab
    /// hasn't started on — once a sample is collected it's real work, and Billing refuses the
    /// edit before it gets here. ADR-262: except <paramref name="evenIfStarted"/>, when an Admin
    /// or Super Admin removed or changed that bill line: the test goes, its results with it.
    /// </summary>
    public void RemoveItem(Guid itemId, Guid? deletedBy, bool evenIfStarted = false)
    {
        var item = _items.First(i => i.Id == itemId && !i.IsDeleted);
        if (item.IsStarted && !evenIfStarted)
        {
            throw new InvalidOperationException($"'{item.TestName}' has already been started by the lab and can't be removed.");
        }

        item.SoftDelete(deletedBy);
        MarkUpdated(deletedBy);
    }

    /// <summary>See GenerateReport's doc comment on the pre-check/domain-guard split.</summary>
    public void ReleaseReport(Guid? actorId)
    {
        if (ReportGeneratedAt is null)
        {
            throw new InvalidOperationException("The report must be generated before it can be released.");
        }

        if (ReportReleasedAt is not null)
        {
            throw new InvalidOperationException("This order's report has already been released.");
        }

        ReportReleasedAt = DateTime.UtcNow;
        ReportReleasedBy = actorId;
        MarkUpdated(actorId);
    }
}
