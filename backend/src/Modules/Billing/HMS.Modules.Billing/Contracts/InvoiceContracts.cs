using PatientsContracts = HMS.Modules.Patients.Contracts;

namespace HMS.Modules.Billing.Contracts;

/// <summary>One priced line to create — mirrors frontend/web/src/features/billing/types.ts's
/// BillingItem, minus the fields the server derives (Id, PaymentStatus, Total).</summary>
public record CreateInvoiceLineItemRequest
{
    public BillingType BillingType { get; init; }

    /// <summary>Free-text department/consultant/service identifiers, not Masters-backed
    /// Guid FKs — see Domain/InvoiceLineItem.cs for why.</summary>
    public string? DepartmentId { get; init; }
    public string? ConsultantId { get; init; }
    public string? ServiceId { get; init; }

    /// <summary>App-level reference into Masters' DiagnosticPackage — set for a package line,
    /// null for a plain service line. See Domain/InvoiceLineItem.cs.</summary>
    public Guid? PackageId { get; init; }

    /// <summary>Radiology only (ADR-140): the rate option billed, null for the standard rate.
    /// App-level reference into Masters' DiagnosticServiceRateOption, not validated here.</summary>
    public Guid? RateOptionId { get; init; }

    /// <summary>The rate option's name when billed (e.g. "LH").</summary>
    public string? RateOptionName { get; init; }

    /// <summary>Radiology only (ADR-140): a bedside scan. <see cref="UnitPrice"/> already
    /// includes the bedside add-on.</summary>
    public bool IsBedside { get; init; }

    /// <summary>A bedside scan's add-on as charged (ADR-144) — part of <see cref="UnitPrice"/>.
    /// Null bills the service's bedside price from Masters. It may be raised but never below the
    /// hospital's share (bedside price less bedside doctor's share); the rest is the
    /// consultant's.</summary>
    public decimal? BedsideAmount { get; init; }

    /// <summary>Procedures only (ADR-161): the doctor's charge for a procedure whose Masters
    /// record has DoctorChargeAtBilling on. Required for such a procedure (0 is allowed) and
    /// refused for any other line. It is added on top of the procedure's price, so
    /// <see cref="UnitPrice"/> already includes it, and it is all the doctor's.</summary>
    public decimal? DoctorCharge { get; init; }

    /// <summary>ADR-162: an "Others - Specify" procedure, injection or scan that isn't in the
    /// Price List — the name typed at the counter. Such a line has no ServiceId or PackageId and
    /// comes with <see cref="RunningCost"/>; a procedure or scan also with
    /// <see cref="DoctorCharge"/> (an injection never has one). <see cref="UnitPrice"/> is the
    /// charge entered, and can't be less than the running cost plus the doctor's charge.</summary>
    public string? CustomServiceName { get; init; }

    /// <summary>ADR-162: an "Others - Specify" line's running cost per unit — the hospital's.</summary>
    public decimal? RunningCost { get; init; }

    public int Quantity { get; init; } = 1;
    public decimal UnitPrice { get; init; }

    /// <summary>The discount asked for on this line (ADR-109). The server decides whether it is
    /// applied: a Super Admin's applies straight away, anyone else's is saved as a discount
    /// request and the line stays at full price until a Super Admin approves it.</summary>
    public decimal Discount { get; init; }
}

/// <summary>
/// Creates a whole invoice in one call — matches the UI's actual use case (a bill is
/// entered and saved as one transaction at the counter, not built up field-by-field against
/// a persisted draft), the same way PatientRegistration's Billing step and the standalone
/// OPD Billing Entry screen both work today against the mock store.
/// </summary>
public record CreateInvoiceRequest
{
    public Guid PatientId { get; init; }

    /// <summary>The patient's visit (Patients' PatientVisit.VisitId) this bill is for — it must
    /// be one of this patient's own visits (ADR-117). Falls back to PatientId itself for flows
    /// with no visit (the IPD final bill, a pharmacy dispense, OPD Billing Entry for a patient
    /// with no recorded visit) — mirrors the frontend's own fallback.</summary>
    public Guid VisitId { get; init; }

    /// <summary>Snapshotted at creation, not a live join — see Domain/Invoice.cs.</summary>
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;

    public IReadOnlyList<CreateInvoiceLineItemRequest> Items { get; init; } = [];

    /// <summary>Optional — when supplied, the whole invoice is paid in full at creation time
    /// (every line item marked Paid, atomic with the invoice's own save). Null means save
    /// Pending, exactly like every invoice created before this field existed. An empty list
    /// settles a bill that comes to ₹0 (rejected if anything is owed), unless a discount is
    /// waiting for approval, which leaves the bill Pending either way. Every row
    /// together must add up to at least NetAmount; any excess is treated as change (not
    /// persisted) — same whether it's one row (e.g. a single Cash row tendering more than
    /// NetAmount) or several (e.g. part Upi, part Cash, with the excess coming back in Cash).
    /// Once split across more than one row, only Cash may be the source of that excess — the
    /// non-Cash rows alone can't add up to more than NetAmount, since a Card/Upi/BankTransfer
    /// row can't be partially handed back at the counter. InvoiceService applies each row
    /// against line items in order (Cash rows last, so any leftover always lands there) — a
    /// Payment row still records against one line item each (see Domain/Payment.cs), so a
    /// single tendered amount here may end up split across more than one Payment record, or
    /// one line item's Total may end up covered by more than one row.</summary>
    public IReadOnlyList<CreateInvoicePaymentRequest>? Payments { get; init; }

    /// <summary>How the counter entered the discount (ADR-109) — required, with
    /// <see cref="DiscountValue"/> and <see cref="DiscountReason"/>, when any line has a
    /// Discount. Display only: the per-line Discount amounts are what is applied.</summary>
    public InvoiceDiscountType DiscountType { get; init; }

    public decimal DiscountValue { get; init; }
    public string? DiscountReason { get; init; }
}

/// <summary>One payment-method row at invoice-creation time — see
/// <see cref="CreateInvoiceRequest.Payments"/> for why this is a list rather than reusing
/// RecordPaymentRequest per line item after the fact.</summary>
public record CreateInvoicePaymentRequest
{
    public PaymentMethod Method { get; init; }

    /// <summary>How much was tendered via this method — unlike RecordPaymentRequest (which
    /// always pays a line item's own Total), this is real user input, needed once more than
    /// one row can exist for the same invoice.</summary>
    public decimal Amount { get; init; }

    /// <summary>Optional free-text transaction/reference number (UPI ref, card slip, bank
    /// transfer UTR). See Domain/Payment.cs.</summary>
    public string? ReferenceNumber { get; init; }
}

/// <summary>One line of an edited bill (ADR-193) — a line as at creation, plus which saved line
/// it is.</summary>
public record UpdateInvoiceLineItemRequest : CreateInvoiceLineItemRequest
{
    /// <summary>The saved line (InvoiceLineItemResponse.Id) this row is; null for a line added in
    /// the edit. A saved line left out of the request is removed from the bill.</summary>
    public Guid? Id { get; init; }
}

/// <summary>
/// The bill as it should now read (ADR-193), for <c>PUT api/v1/billing/invoices/{id}</c>. Only a
/// bill made today (hospital time) that isn't cancelled, has no discount and no cancellation
/// waiting can be edited. While nothing on it is paid, its lines can be changed, added and
/// removed, priced as at creation. Once anything is paid the amounts are locked: every saved line
/// must come back as it was, except for its consultant and department — but on a fully paid bill
/// its lab tests can still be changed, added and removed (ADR-224), the difference settled on the
/// spot: a test added is paid, a test removed is refunded, both dated the edit. Either way the
/// bill can be moved to another patient or visit. The bill number stays the same. A discount can
/// be given in the edit (ADR-238): each row's Discount, as on a new bill — a paid line's discount
/// is refunded by <see cref="SettlementMethod"/> when it is applied.
/// </summary>
public record UpdateInvoiceRequest
{
    public Guid PatientId { get; init; }

    /// <summary>One of the patient's visits, or the patient's own id for a bill with no visit —
    /// see <see cref="CreateInvoiceRequest.VisitId"/>.</summary>
    public Guid VisitId { get; init; }

    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;

    public IReadOnlyList<UpdateInvoiceLineItemRequest> Items { get; init; } = [];

    /// <summary>ADR-224: how the difference is settled when a paid bill's lab tests change — the
    /// method the added tests are paid by and the removed ones refunded by. Cash when left out.
    /// Ignored when no paid lab test changes.</summary>
    public PaymentMethod? SettlementMethod { get; init; }

    /// <summary>The UPI reference, card slip or transfer number for <see cref="SettlementMethod"/>.</summary>
    public string? SettlementReference { get; init; }

    /// <summary>ADR-238: how the discount was entered — required, with <see cref="DiscountValue"/>
    /// and <see cref="DiscountReason"/>, when any row has a Discount. As
    /// <see cref="CreateInvoiceRequest.DiscountType"/>.</summary>
    public InvoiceDiscountType DiscountType { get; init; }

    public decimal DiscountValue { get; init; }
    public string? DiscountReason { get; init; }
}

/// <summary>Whether a bill can be edited now (ADR-193), and how far — backs the bill's Edit
/// button.</summary>
public record InvoiceEditStatusResponse
{
    public bool CanEdit { get; init; }

    /// <summary>Why not, when <see cref="CanEdit"/> is false.</summary>
    public string? Reason { get; init; }

    /// <summary>The only thing stopping the edit is a completed scan on the bill (ADR-212): the
    /// page keeps its Edit button and shows <see cref="Reason"/> in a popup instead.</summary>
    public bool LockedByCompletedScan { get; init; }

    /// <summary>The only thing stopping the edit is a lab test the lab has completed (ADR-250):
    /// as with a completed scan, the page keeps its Edit button and shows <see cref="Reason"/> in
    /// a popup.</summary>
    public bool LockedByCompletedLab { get; init; }

    /// <summary>Something on the bill is paid: only consultants and the patient can change —
    /// except as <see cref="PaidLabTestsEditable"/> says.</summary>
    public bool AmountsLocked { get; init; }

    /// <summary>ADR-224: the whole bill is paid, so its lab tests can still be changed, added and
    /// removed, the difference collected or refunded on the spot — and its File charges added and
    /// removed the same way (ADR-229).</summary>
    public bool PaidLabTestsEditable { get; init; }

    /// <summary>Lines whose tests the lab has started on (a sample collected or later): they
    /// can't be changed or removed, and while there are any the bill can't move to another
    /// patient. Their consultant can still change.</summary>
    public IReadOnlyList<Guid> LabStartedLineIds { get; init; } = [];

    /// <summary>ADR-262: the caller edits any day's bill (a Super Admin, or a role with "Edit any
    /// day's bills", as an Admin's), so the lines in <see cref="LabStartedLineIds"/> can still be
    /// changed and removed: their tests come off the lab's list too, results and all. The bill
    /// still can't move to another patient while any are there.</summary>
    public bool StartedLabLinesEditable { get; init; }
}

public record RecordPaymentRequest
{
    public PaymentMethod Method { get; init; }
}

/// <summary>
/// One line of an IPD final bill paid from an IP advance (ADR-257) — no endpoint takes this;
/// only IPD sends it, when it generates the final bill.
/// </summary>
public record AdvancePaymentRequest
{
    /// <summary>The IPD advance (AdmissionAdvance) the money came from.</summary>
    public Guid AdvanceId { get; init; }

    /// <summary>The advance's own mode.</summary>
    public PaymentMethod Method { get; init; }

    /// <summary>"IP advance {date}", kept to the column's 100 characters.</summary>
    public string? ReferenceNumber { get; init; }
}

public record VoidInvoiceRequest
{
    public string Reason { get; init; } = string.Empty;
}

public record InvoiceLineItemResponse
{
    public Guid Id { get; init; }
    public BillingType BillingType { get; init; }
    public string? DepartmentId { get; init; }
    public string? ConsultantId { get; init; }

    /// <summary>Same value as <see cref="ConsultantId"/> at creation, but survives payment
    /// (unlike <see cref="ConsultantId"/>, which clears once paid — ADR-048) — for
    /// per-consultant revenue reporting.</summary>
    public string? BilledConsultantId { get; init; }

    public string? ServiceId { get; init; }
    public Guid? PackageId { get; init; }
    public Guid? RateOptionId { get; init; }
    public string? RateOptionName { get; init; }
    public bool IsBedside { get; init; }

    /// <summary>ADR-144: the bedside add-on charged and the consultant's part of it. Null unless
    /// <see cref="IsBedside"/>; <see cref="BedsideDoctorCharge"/> is also null on bedside lines
    /// billed before ADR-144.</summary>
    public decimal? BedsideAmount { get; init; }
    public decimal? BedsideDoctorCharge { get; init; }

    /// <summary>ADR-153: one unit's cost as Masters had it when billed (the consultant's share
    /// for a consultation), and for a scan the doctor's share inside it. Null when Masters had
    /// no cost then, or on an older line the fill couldn't cost: reports read Masters instead.</summary>
    public decimal? UnitCost { get; init; }
    public decimal? UnitDoctorShare { get; init; }

    /// <summary>ADR-286: a lab line's fixed split when billed — the hospital's percentage of the
    /// charge, and the outside lab that gets the rest (null for our own lab). Both null when Masters
    /// had no percentage then: the report reads Masters instead.</summary>
    public decimal? HospitalSharePercent { get; init; }
    public Guid? OutsideLabId { get; init; }

    /// <summary>The doctor's charge entered at billing, already inside <see cref="UnitPrice"/>:
    /// a procedure's (ADR-161) or an "Others" scan's (ADR-162). Null on every other line.</summary>
    public decimal? DoctorCharge { get; init; }

    /// <summary>ADR-162: the name typed for an "Others - Specify" procedure, injection or scan
    /// (which has no <see cref="ServiceId"/>). Null on every other line.</summary>
    public string? CustomServiceName { get; init; }
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal Discount { get; init; }
    public bool DiscountApproved { get; init; }
    public string? DiscountApprovedBy { get; init; }
    public PaymentStatus PaymentStatus { get; init; }
    public decimal Total { get; init; }

    /// <summary>ADR-200: a Consultation line's OPD token ("R-3" / "P-1", ADR-199), read from the
    /// visit's line for the consultant billed. Filled on the bill list and a single bill; null on
    /// every other line, and until the consultation fee is paid.</summary>
    public string? TokenLabel { get; init; }
    public PatientsContracts.OpdTokenQueue? TokenQueue { get; init; }
}

public record InvoiceResponse
{
    public Guid Id { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public Guid PatientId { get; init; }
    public Guid VisitId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public IReadOnlyList<InvoiceLineItemResponse> Items { get; init; } = [];
    public decimal GrossAmount { get; init; }
    public decimal TotalDiscount { get; init; }
    public decimal NetAmount { get; init; }

    /// <summary>Derived — Paid only once every line item is Paid, matching the frontend's
    /// getOverallPaymentStatus so the ledger and the detail page never disagree.</summary>
    public PaymentStatus PaymentStatus { get; init; }

    public bool IsVoided { get; init; }
    public DateTime? VoidedAt { get; init; }
    public string? VoidReason { get; init; }

    /// <summary>True when the void came from an approved OP bill revert request (ADR-106).</summary>
    public bool IsReverted { get; init; }

    /// <summary>The state of the bill's latest discount request (ADR-109); null when none was
    /// ever raised. While Pending the bill can't be paid.</summary>
    public InvoiceDiscountRequestStatus? DiscountStatus { get; init; }

    /// <summary>The visit's OP No — set only on the create/record-payment response once the
    /// visit's consultation fee is paid, which is when an OP visit gets its number (ADR-103),
    /// so reception can quote it straight away. Null everywhere else, including every read.</summary>
    public string? OpNumber { get; init; }

    /// <summary>The OPD tokens of the visit's paid consultations ("R-3", "P-1"; ADR-199) — set,
    /// like OpNumber, only on the responses that pay or edit a bill, so reception can tell the
    /// patient straight away. Null everywhere else; reads take a token from the visit.</summary>
    public IReadOnlyList<PatientsContracts.OpdTokenResponse>? Tokens { get; init; }

    /// <summary>The visit's encounter type (OP/IP/Emergency/Day Care/Observation), so the OP
    /// Report can keep only OP visits' bills (ADR-121). Saved on the bill when it is made
    /// (ADR-134; IP for an IPD final bill). On the paged list (<c>GET invoices</c>) a bill saved
    /// without one falls back to its visit's current type. Null when neither is known.</summary>
    public PatientsContracts.VisitType? EncounterType { get; init; }

    /// <summary>Name of the staff member who made the bill — its print's "Billed by" (ADR-264),
    /// whoever prints, edits or is paid later. Set on every response for a single bill; null on
    /// lists, and when the bill has no recorded maker.</summary>
    public string? BilledByName { get; init; }
}

/// <summary>Standard pagination/sort/search shape (docs/ApiStandards.md §6), plus the
/// domain-specific filters the Ledger offers.</summary>
public record InvoiceListQuery
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? Sort { get; init; }
    public string? Search { get; init; }
    public PaymentStatus? PaymentStatus { get; init; }

    /// <summary>Only bills in this Accounts and Finance category (ADR-134); every bill when null.</summary>
    public AccountCategory? Category { get; init; }

    /// <summary>Only bills with a line billed to this consultant (a line's BilledConsultantId),
    /// each cut down to those lines. A consultant's own login is always held to their own id,
    /// whatever it asks for (ADR-148).</summary>
    public string? ConsultantId { get; init; }

    /// <summary>Only bills made at or after this instant (ADR-268): the profit reports send the
    /// start of their From date in India, so they fetch just the bills they show.</summary>
    public DateTimeOffset? CreatedFrom { get; init; }

    /// <summary>Only bills made before this instant, exclusive (ADR-268): the start of the day after
    /// the report's To date.</summary>
    public DateTimeOffset? CreatedTo { get; init; }
}

/// <summary>ADR-270: a bill's lab report time — when results were last saved on its lab order —
/// for the Lab OP Report's Report Generation Time column.</summary>
public record InvoiceLabReportTimeResponse
{
    public Guid InvoiceId { get; init; }
    public DateTime ReportGeneratedAt { get; init; }
}

/// <summary>One department/consultant pairing on the visit behind a recent bill — mirrors
/// Patients' VisitConsultationResponse. Duplicated here (rather than referencing that type
/// directly) so RecentPatientBillResponse's shape stays entirely within Billing's own
/// Contracts, the same way PatientName/PatientUhid are snapshotted rather than referenced.</summary>
public record RecentBillConsultationResponse
{
    public Guid DepartmentId { get; init; }
    public Guid ConsultantId { get; init; }
}

/// <summary>
/// One row of the "Recent Patient Bills" table on the Patient Billing page — the latest N
/// invoices, each composed with the demographic/visit context that lives in the Patients
/// module (Age/Gender/ContactNumber from Patient, RegistrationType/Consultants from
/// PatientVisit) via IPatientService/IPatientVisitService — the same in-process cross-module
/// composition InvoiceService.CreateAsync already uses to validate PatientId. No new data is
/// stored here; this is a read-only join over Billing + Patients' existing data.
///
/// Age/Gender/ContactNumber/RegistrationType/Consultants come back null/empty (never an
/// error) when the source patient or visit record can no longer be resolved — e.g. an invoice
/// whose VisitId falls back to PatientId itself because no real PatientVisit was ever created
/// for it (see CreateInvoiceRequest.VisitId's own doc comment).
/// </summary>
public record RecentPatientBillResponse
{
    public Guid InvoiceId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    public Guid PatientId { get; init; }
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;
    public int? Age { get; init; }
    public PatientsContracts.Gender? Gender { get; init; }
    public string? ContactNumber { get; init; }
    public PatientsContracts.VisitType? RegistrationType { get; init; }
    public IReadOnlyList<RecentBillConsultationResponse> Consultants { get; init; } = [];

    /// <summary>The visit's own CreatedAt when a visit record was found; falls back to the
    /// invoice's CreatedAt otherwise, so this column is always populated.</summary>
    public DateTime AppointmentDateTime { get; init; }

    /// <summary>The bill's approved discount (ADR-109/111) — <see cref="NetAmount"/> is already
    /// net of it. A discount still waiting for approval isn't on the bill yet, so it's 0 here.</summary>
    public decimal TotalDiscount { get; init; }
    public decimal NetAmount { get; init; }
    public PaymentStatus PaymentStatus { get; init; }
    public bool IsVoided { get; init; }
    public bool IsReverted { get; init; }

    /// <summary>See <see cref="InvoiceResponse.DiscountStatus"/>.</summary>
    public InvoiceDiscountRequestStatus? DiscountStatus { get; init; }
}

/// <summary>The Executive Dashboard's finance data (DASH-01): billed revenue per month (non-voided
/// invoices, net of line discounts) and this month's revenue split by billing type. There is no
/// expense ledger yet, so no expense figures are returned.</summary>
public record BillingDashboardSummaryResponse
{
    public IReadOnlyList<HMS.Shared.Kernel.MonthlyTotal> MonthlyRevenue { get; init; } = [];
    public IReadOnlyList<RevenueByBillingTypeResponse> CurrentMonthByType { get; init; } = [];
}

public record RevenueByBillingTypeResponse
{
    public BillingType BillingType { get; init; }
    public decimal Amount { get; init; }
}
