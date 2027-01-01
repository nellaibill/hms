using HMS.Modules.Billing.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Billing.Domain;

/// <summary>
/// One priced line on an <see cref="Invoice"/> — mirrors frontend/web/src/features/billing
/// /types.ts's BillingItem. <see cref="BillingType"/> is the category discriminator (a
/// unified shape covers Consultation/Radiology/Laboratory/Procedure, not four separate
/// tables — see docs/DecisionLog.md).
/// </summary>
internal class InvoiceLineItem : Entity
{
    public Guid InvoiceId { get; private set; }
    public BillingType BillingType { get; private set; }

    /// <summary>ADR-247: the line's place on its bill, from 1, in the order it was billed — set by
    /// <see cref="Invoice"/> when the bill is made or edited. The bill reads its lines in this order,
    /// so the printed bill lists each section's lines as they were billed. Lines billed before
    /// ADR-247 were numbered by when they were saved.</summary>
    public int LineNumber { get; private set; }

    /// <summary>Free-text identifiers into the frontend's own billing reference catalog
    /// (frontend/web/src/features/billing/billingCatalog.ts — department/consultant/service
    /// names for consultation and per-category service pricing), not Masters-backed Guid
    /// FKs. Billing pricing/staff catalogs are a separate concern from Masters' hospital-wide
    /// department/consultant directory (used by Patient registration and IPD) and aren't
    /// unified with it in this iteration — see docs/DecisionLog.md's Billing ADR.</summary>
    public string? DepartmentId { get; private set; }
    public string? ConsultantId { get; private set; }

    /// <summary>Same value as <see cref="ConsultantId"/> at creation, but never cleared by
    /// <see cref="MarkPaid"/> — a separate, reporting-only field so a Consultant Profit report
    /// can still attribute revenue after payment, without reversing ADR-048's deliberate "no
    /// longer currently assigned" behavior for <see cref="ConsultantId"/> itself.</summary>
    public string? BilledConsultantId { get; private set; }

    public string? ServiceId { get; private set; }

    /// <summary>App-level reference into Masters' DiagnosticPackage — set for a package line,
    /// null for a plain service line. Unlike DepartmentId/ConsultantId/ServiceId above this is
    /// a real Guid (Masters IDs are Guids, not the free-text billing-catalog identifiers those
    /// three carry), but the convention is otherwise identical: no DB FK, no existence
    /// validation at the Billing layer — Billing doesn't reach into Masters for this.</summary>
    public Guid? PackageId { get; private set; }

    /// <summary>The Radiology rate option billed (ADR-140) — an app-level reference into
    /// Masters' DiagnosticServiceRateOption, null for the service's standard rate. Reports read
    /// that option's doctor's share and running cost instead of the service's own.</summary>
    public Guid? RateOptionId { get; private set; }

    /// <summary>The option's name when billed (e.g. "LH"), kept so the bill still reads right if
    /// the option is renamed or removed later.</summary>
    public string? RateOptionName { get; private set; }

    /// <summary>True when the scan was done at the bedside (ADR-140): <see cref="UnitPrice"/>
    /// already includes the service's bedside add-on, and reports add its bedside doctor's
    /// share to the line's cost.</summary>
    public bool IsBedside { get; private set; }

    /// <summary>A bedside scan's add-on as charged (ADR-144), already inside
    /// <see cref="UnitPrice"/>. It starts at the service's bedside price but the counter may
    /// raise it. Null on every line that isn't a bedside scan.</summary>
    public decimal? BedsideAmount { get; private set; }

    /// <summary>The consultant's part of <see cref="BedsideAmount"/> (ADR-144): the amount less
    /// the hospital's bedside share in Masters, worked out when the line was billed. Null on a
    /// bedside line billed before ADR-144 — reports then use the service's bedside doctor's
    /// share from Masters, as before.</summary>
    public decimal? BedsideDoctorCharge { get; private set; }

    /// <summary>What one unit of this line cost, as Masters had it when it was billed (ADR-153):
    /// the consultant's share for a consultation; the doctor's share plus the running cost for a
    /// scan; the running cost for a lab test or package; the cost price for a procedure,
    /// injection or file. Kept on the line so a later Masters change can't rewrite the reports
    /// of days already billed. Null when Masters had no cost for it at billing time (and on
    /// lines billed before ADR-153 that the migration's fill couldn't cost): reports then read
    /// the current Masters, as before. Discounts are not taken off here; reports do that.</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>The doctor's share inside <see cref="UnitCost"/>; the rest of
    /// <see cref="UnitCost"/> is the hospital's running cost. A scan's (ADR-153), bedside doctor's
    /// share included, a procedure's <see cref="DoctorCharge"/> (ADR-161) or doctor's share (ADR-169),
    /// or an injection's doctor's share (ADR-172). Null on every other
    /// line, and whenever <see cref="UnitCost"/> is null.</summary>
    public decimal? UnitDoctorShare { get; private set; }

    /// <summary>A lab line's fixed split as Masters had it when it was billed (ADR-286): the
    /// hospital's part of the charge, in percent; the lab gets the rest. Null on every other line,
    /// and when Masters had no percentage for the test or package — the Lab Collection report then
    /// reads the current Masters.</summary>
    public decimal? HospitalSharePercent { get; private set; }

    /// <summary>The outside lab that gets the rest of a lab line (ADR-286) — an app-level reference
    /// into Masters' DiagnosticProvider. Null when our own lab does the test, and whenever
    /// <see cref="HospitalSharePercent"/> is null.</summary>
    public Guid? OutsideLabId { get; private set; }

    /// <summary>The doctor's charge entered at the counter: for a procedure that takes one
    /// (Masters' DiagnosticTest.DoctorChargeAtBilling, ADR-161), or an "Others - Specify"
    /// procedure or scan (ADR-162). It is already inside <see cref="UnitPrice"/>, and it is all
    /// the doctor's. Null on every other line.</summary>
    public decimal? DoctorCharge { get; private set; }

    /// <summary>ADR-162: an "Others - Specify" line — a procedure, injection or scan that isn't in
    /// the Price List, named at the counter. It has no <see cref="ServiceId"/>, and its cost is
    /// what was entered with it (running cost, plus the doctor's charge for a procedure or scan),
    /// kept in <see cref="UnitCost"/>/<see cref="UnitDoctorShare"/>. Null on every other line.</summary>
    public string? CustomServiceName { get; private set; }

    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal Discount { get; private set; }
    public bool DiscountApproved { get; private set; }
    public string? DiscountApprovedBy { get; private set; }

    /// <summary>Denormalized for fast ledger filtering — flipped to Paid by
    /// <see cref="MarkPaid"/> when InvoiceService records a Payment against this line.</summary>
    public PaymentStatus PaymentStatus { get; private set; }

    /// <summary>ADR-211: when the scan room marked this scan done, printing its label — and who
    /// did. Only ever set on a paid Radiology line, once (see <see cref="CompleteScan"/>); null
    /// on every other line and until then. Kept on the line itself: the line is the scan, and a
    /// paid bill's lines can't be changed or removed (ADR-193), so the mark can't end up on
    /// another scan.</summary>
    public DateTime? ScanCompletedAt { get; private set; }
    public Guid? ScanCompletedBy { get; private set; }

    /// <summary>(Quantity × UnitPrice) − Discount, clamped at 0 — computed once at creation,
    /// not recomputed on read, so a historical invoice's total can't drift if unit-price
    /// catalogs change later.</summary>
    public decimal Total { get; private set; }

    // Required by EF Core materialization.
    private InvoiceLineItem()
    {
    }

    private InvoiceLineItem(
        Guid id,
        Guid invoiceId,
        BillingType billingType,
        string? departmentId,
        string? consultantId,
        string? serviceId,
        Guid? packageId,
        int quantity,
        decimal unitPrice,
        decimal discount,
        bool discountApproved,
        string? discountApprovedBy,
        Guid? createdBy)
        : base(id, createdBy)
    {
        InvoiceId = invoiceId;
        BillingType = billingType;
        DepartmentId = string.IsNullOrWhiteSpace(departmentId) ? null : departmentId.Trim();
        ConsultantId = string.IsNullOrWhiteSpace(consultantId) ? null : consultantId.Trim();
        BilledConsultantId = ConsultantId;
        ServiceId = serviceId;
        PackageId = packageId;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Discount = discount;
        DiscountApproved = discountApproved;
        DiscountApprovedBy = discountApprovedBy;
        PaymentStatus = PaymentStatus.Pending;
        Total = Math.Max((quantity * unitPrice) - discount, 0m);
    }

    public static InvoiceLineItem Create(
        Guid invoiceId,
        BillingType billingType,
        string? departmentId,
        string? consultantId,
        string? serviceId,
        Guid? packageId,
        int quantity,
        decimal unitPrice,
        decimal discount,
        bool discountApproved,
        string? discountApprovedBy,
        Guid? createdBy,
        Guid? rateOptionId = null,
        string? rateOptionName = null,
        bool isBedside = false,
        decimal? bedsideAmount = null,
        decimal? bedsideDoctorCharge = null,
        decimal? unitCost = null,
        decimal? unitDoctorShare = null,
        decimal? doctorCharge = null,
        string? customServiceName = null,
        decimal? hospitalSharePercent = null,
        Guid? outsideLabId = null)
    {
        var item = new InvoiceLineItem(
            Guid.CreateVersion7(),
            invoiceId,
            billingType,
            departmentId,
            consultantId,
            string.IsNullOrWhiteSpace(serviceId) ? null : serviceId.Trim(),
            packageId,
            quantity,
            unitPrice,
            discount,
            discountApproved,
            string.IsNullOrWhiteSpace(discountApprovedBy) ? null : discountApprovedBy.Trim(),
            createdBy);
        item.SetPricingDetails(rateOptionId, rateOptionName, isBedside, bedsideAmount, bedsideDoctorCharge, doctorCharge, customServiceName);
        item.SetCost(unitCost, unitDoctorShare);
        item.SetLabShare(hospitalSharePercent, outsideLabId);
        return item;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>ADR-247: puts the line at <paramref name="lineNumber"/> on its bill. Only
    /// <see cref="Invoice"/> numbers its lines.</summary>
    internal void SetLineNumber(int lineNumber) => LineNumber = lineNumber;

    private void SetPricingDetails(
        Guid? rateOptionId,
        string? rateOptionName,
        bool isBedside,
        decimal? bedsideAmount,
        decimal? bedsideDoctorCharge,
        decimal? doctorCharge,
        string? customServiceName)
    {
        RateOptionId = rateOptionId;
        RateOptionName = Normalize(rateOptionName);
        IsBedside = isBedside;
        BedsideAmount = isBedside ? bedsideAmount : null;
        BedsideDoctorCharge = isBedside ? bedsideDoctorCharge : null;
        // A procedure's (ADR-161), or an "Others" scan's (ADR-162).
        DoctorCharge = BillingType is BillingType.Procedure or BillingType.Radiology ? doctorCharge : null;
        CustomServiceName = Normalize(customServiceName);
    }

    private void SetCost(decimal? unitCost, decimal? unitDoctorShare)
    {
        UnitCost = unitCost;
        UnitDoctorShare = unitCost is null || BillingType is not (BillingType.Radiology or BillingType.Procedure or BillingType.Injection) ? null : unitDoctorShare;
    }

    private void SetLabShare(decimal? hospitalSharePercent, Guid? outsideLabId)
    {
        HospitalSharePercent = BillingType == BillingType.Laboratory ? hospitalSharePercent : null;
        OutsideLabId = HospitalSharePercent is null ? null : outsideLabId;
    }

    /// <summary>
    /// ADR-193: rewrites an unpaid line from an edit of its bill — what is billed, its price and
    /// its consultant, with the cost worked out again for it. Its type can't change: a
    /// consultation stays a consultation. A paid line can only take a new consultant (see
    /// <see cref="ChangeConsultant"/>). The bill's totals are the caller's (Invoice) to redo.
    /// </summary>
    public void Revise(InvoiceLineItemSpec spec, Guid? updatedBy)
    {
        if (PaymentStatus == PaymentStatus.Paid)
        {
            throw new InvalidOperationException("A paid line can't be changed, only given another consultant.");
        }
        if (spec.BillingType != BillingType)
        {
            throw new InvalidOperationException($"A {BillingType} line can't become a {spec.BillingType} line.");
        }

        DepartmentId = Normalize(spec.DepartmentId);
        ConsultantId = Normalize(spec.ConsultantId);
        BilledConsultantId = ConsultantId;
        ServiceId = Normalize(spec.ServiceId);
        PackageId = spec.PackageId;
        Quantity = spec.Quantity;
        UnitPrice = spec.UnitPrice;
        Discount = spec.Discount;
        DiscountApproved = spec.DiscountApproved;
        DiscountApprovedBy = Normalize(spec.DiscountApprovedBy);
        SetPricingDetails(spec.RateOptionId, spec.RateOptionName, spec.IsBedside, spec.BedsideAmount, spec.BedsideDoctorCharge, spec.DoctorCharge, spec.CustomServiceName);
        SetCost(spec.UnitCost, spec.UnitDoctorShare);
        SetLabShare(spec.HospitalSharePercent, spec.OutsideLabId);
        Total = Math.Max((Quantity * UnitPrice) - Discount, 0m);
        MarkUpdated(updatedBy);
    }

    /// <summary>
    /// ADR-193: puts another consultant (and department) on the line — the one change a paid line
    /// can take, since it moves no money. <see cref="BilledConsultantId"/> always follows it, so
    /// the reports pay the new consultant; <see cref="ConsultantId"/> only on an unpaid line, a
    /// paid one keeps it cleared (ADR-048). The cost is replaced when one is given (a
    /// consultation's is the consultant's own share), otherwise kept.
    /// </summary>
    public void ChangeConsultant(string? departmentId, string? consultantId, (decimal? UnitCost, decimal? UnitDoctorShare)? cost, Guid? updatedBy)
    {
        DepartmentId = Normalize(departmentId);
        BilledConsultantId = Normalize(consultantId);
        if (PaymentStatus != PaymentStatus.Paid)
        {
            ConsultantId = BilledConsultantId;
        }
        if (cost is { } newCost)
        {
            SetCost(newCost.UnitCost, newCost.UnitDoctorShare);
        }

        MarkUpdated(updatedBy);
    }

    /// <summary>Puts a Super Admin-approved discount on this line (ADR-109) and recomputes
    /// <see cref="Total"/> — the one exception to "computed once at creation", since a counter
    /// discount is decided after the bill is saved. Only an unpaid line can take one: collected
    /// money isn't re-priced. Callers (Invoice.ApplyDiscount) have already checked both rules so
    /// they can return a proper error; they are repeated here as invariants.</summary>
    public void ApplyDiscount(decimal discount, string? approvedByName, Guid? updatedBy)
    {
        if (PaymentStatus == PaymentStatus.Paid)
        {
            throw new InvalidOperationException("A paid line can't be discounted.");
        }

        SetDiscount(discount, approvedByName, updatedBy);
    }

    /// <summary>ADR-238: a discount given from Edit Bill on a line that is already paid. The
    /// caller refunds the discount — a Payment of minus it, dated now — so what was collected for
    /// the line matches its <see cref="Total"/> again.</summary>
    public void ApplyRefundedDiscount(decimal discount, string? approvedByName, Guid? updatedBy)
    {
        if (PaymentStatus != PaymentStatus.Paid)
        {
            throw new InvalidOperationException("Only a paid line's discount is refunded.");
        }

        SetDiscount(discount, approvedByName, updatedBy);
    }

    private void SetDiscount(decimal discount, string? approvedByName, Guid? updatedBy)
    {
        if (discount < 0 || discount > Quantity * UnitPrice)
        {
            throw new ArgumentOutOfRangeException(nameof(discount), "A discount must be between zero and the line's charge.");
        }

        Discount = discount;
        DiscountApproved = true;
        DiscountApprovedBy = string.IsNullOrWhiteSpace(approvedByName) ? null : approvedByName.Trim();
        Total = Math.Max((Quantity * UnitPrice) - discount, 0m);
        MarkUpdated(updatedBy);
    }

    /// <summary>Caller (InvoiceService) is responsible for creating the corresponding
    /// Payment record — this only flips the denormalized status the ledger reads. Also
    /// clears ConsultantId: once a line item is paid, it's a settled transaction record, not
    /// an active assignment — a consultant shouldn't still read as "currently assigned" to a
    /// patient's paid bill (ADR-048 in docs/DecisionLog.md). BilledConsultantId deliberately
    /// does NOT get cleared here — see its own doc comment — so per-consultant reporting
    /// still works after payment even though the "currently assigned" field no longer does.</summary>
    /// <summary>ADR-211: marks this scan done at <paramref name="completedAt"/>. The caller
    /// (InvoiceService.CompleteScanAsync) has already checked it's a paid Radiology line on a
    /// live bill that isn't done yet.</summary>
    public void CompleteScan(DateTime completedAt, Guid? completedBy)
    {
        ScanCompletedAt = completedAt;
        ScanCompletedBy = completedBy;
        MarkUpdated(completedBy);
    }

    public void MarkPaid(Guid? updatedBy)
    {
        PaymentStatus = PaymentStatus.Paid;
        ConsultantId = null;
        MarkUpdated(updatedBy);
    }
}
