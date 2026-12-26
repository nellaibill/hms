using FluentValidation;
using FluentValidation.Results;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Mapping;
using HMS.Modules.Billing.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HMS.Modules.Billing.Endpoints;

/// <summary>
/// Invoice CRUD plus payment recording. Every action requires "finance-billing.*" — unlike
/// Masters/Roles, where GETs stay at the baseline Hospital policy, an invoice is patient
/// financial data (docs/DecisionLog.md's authorization-gap ADRs), so even reads are gated —
/// matching RolesController's now-current end-to-end pattern rather than its original
/// GETs-are-baseline-only one.
/// </summary>
[ApiController]
[Route("api/v1/billing/invoices")]
public class InvoicesController : ControllerBase
{
    private readonly IInvoiceService _service;
    private readonly IValidator<CreateInvoiceRequest> _createValidator;
    private readonly IValidator<UpdateInvoiceRequest> _updateValidator;
    private readonly IValidator<VoidInvoiceRequest> _voidValidator;
    private readonly IValidator<PayInvoiceRequest> _payValidator;

    /// <summary>ADR-270: the most bills GetLabReportTimes answers for at once.</summary>
    private const int MaxLabReportTimeBills = 200;

    public InvoicesController(
        IInvoiceService service,
        IValidator<CreateInvoiceRequest> createValidator,
        IValidator<UpdateInvoiceRequest> updateValidator,
        IValidator<VoidInvoiceRequest> voidValidator,
        IValidator<PayInvoiceRequest> payValidator)
    {
        _service = service;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _voidValidator = voidValidator;
        _payValidator = payValidator;
    }

    /// <summary>Creates a new invoice with its line items in one call. A line Discount is a
    /// discount request (ADR-109): applied straight away when the caller is signed in as a
    /// Super Admin, otherwise saved for a Super Admin to decide — the bill is then saved
    /// unpaid, so it must come without Payments.</summary>
    /// <response code="409">A consultant's consultation is already on a live bill for this visit,
    /// or twice on this one (ADR-229).</response>
    [Authorize]
    [RequirePermission("finance-billing.create")]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateInvoiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(BuildRequestRequiredError());

        var validation = await _createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return BadRequest(BuildValidationError(validation));

        // ADR-232: Roles → Billing says which services this role may bill.
        if (BillingPermissions.FirstNotAllowed(User, request.Items.Select(i => i.BillingType)) is { } notAllowed)
        {
            return NotPermitted($"Your role can't bill {BillingPermissions.Describe(notAllowed)}. Ask a Super Admin to turn it on in Roles → Billing.");
        }

        var result = await _service.CreateAsync(request, User.GetBillingActor(), cancellationToken);
        return !result.IsSuccess
            ? MapFailure(result.ErrorCode!, result.Error!)
            : CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, Envelope(result.Value));
    }

    /// <summary>Lists invoices with paging, search, sorting, and payment-status, OP/IP/Lab category and bill-date filtering — the Unified Invoice Ledger and the profit reports.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<InvoiceResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPaged([FromQuery] InvoiceListQuery query, CancellationToken cancellationToken)
    {
        // A consultant's own login sees only bills with their lines, cut down to those lines
        // (ADR-148), whatever ConsultantId it asked for. OP Report, Day-wise Profit, Today's
        // Profit and the bill lists all read this, so none of them shows another doctor's money.
        if (ScopedConsultantId() is { } scoped)
        {
            query = query with { ConsultantId = scoped };
        }

        // ADR-281: only an Admin or a Super Admin sees bills from before yesterday.
        if (User.GetEarliestVisible() is { } earliest && (query.CreatedFrom is null || query.CreatedFrom < earliest))
        {
            query = query with { CreatedFrom = earliest };
        }

        var paged = await _service.GetPagedAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };
        var items = string.IsNullOrWhiteSpace(query.ConsultantId)
            ? paged.Items
            : paged.Items.Select(i => i.ForConsultant(query.ConsultantId)).ToList();

        return Ok(new ApiResponse<IReadOnlyList<InvoiceResponse>> { Data = items, Meta = meta });
    }

    /// <summary>Gets a single invoice by id, with its line items.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetByIdAsync(id, cancellationToken);
        if (!result.IsSuccess) return MapFailure(result.ErrorCode!, result.Error!);

        // A consultant's own login sees only their lines, and no bill without one (ADR-148).
        if (ScopedConsultantId() is { } scoped)
        {
            var own = result.Value!.ForConsultant(scoped);
            return own.Items.Count == 0
                ? MapFailure(BillingErrorCodes.NotFound, $"Invoice '{id}' was not found.")
                : Ok(Envelope(own));
        }

        return Ok(Envelope(result.Value));
    }

    /// <summary>The latest bills across every patient, composed with patient/visit context
    /// (age, gender, contact, registration type, consultant(s)) — backs the Patient Billing
    /// page's "Recent Patient Bills" table. Gated by the same "finance-billing.view" permission
    /// as every other read here, so visibility already follows whatever a Doctor/Receptionist/
    /// Super Admin's assigned role grants — no role-specific filtering is hard-coded.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("recent")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RecentPatientBillResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRecent([FromQuery] int count, [FromQuery] AccountCategory? category, CancellationToken cancellationToken)
    {
        var result = await _service.GetRecentAsync(count <= 0 ? 10 : count, category, ScopedConsultantId(), User.GetEarliestVisible(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Billed revenue per month for the last N months (default 6, max 24) and this
    /// month's revenue by billing type — backs the Executive Dashboard's finance charts (DASH-01).</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("dashboard-summary")]
    [ProducesResponseType(typeof(ApiResponse<BillingDashboardSummaryResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboardSummary([FromQuery] int months = 6, CancellationToken cancellationToken = default)
    {
        var summary = await _service.GetDashboardSummaryAsync(months, ScopedConsultantId(), cancellationToken);
        return Ok(new ApiResponse<BillingDashboardSummaryResponse> { Data = summary });
    }

    /// <summary>ADR-270: the lab report time of each listed bill — when results were last saved
    /// on its lab order — for the Lab OP Report's Report Generation Time column. invoiceIds is a
    /// comma-separated list of at most 200 bill ids (the report asks for one page). Bills with no
    /// lab order, or no results saved yet, are left out.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("lab-report-times")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<InvoiceLabReportTimeResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLabReportTimes([FromQuery] string? invoiceIds, CancellationToken cancellationToken)
    {
        var ids = new HashSet<Guid>();
        foreach (var part in (invoiceIds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Guid.TryParse(part, out var id))
            {
                return MapFailure("VALIDATION.FAILED", $"'{part}' is not a bill id.");
            }

            ids.Add(id);
        }

        if (ids.Count > MaxLabReportTimeBills)
        {
            return MapFailure("VALIDATION.FAILED", $"Ask for at most {MaxLabReportTimeBills} bills at a time.");
        }

        var times = await _service.GetLabReportTimesAsync(ids, cancellationToken);
        return Ok(new ApiResponse<IReadOnlyList<InvoiceLabReportTimeResponse>> { Data = times });
    }

    /// <summary>Lists every invoice for one patient, newest first — used by the patient detail page's Billing tab.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("by-patient/{patientId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<InvoiceResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByPatientId(Guid patientId, CancellationToken cancellationToken)
    {
        var result = await _service.GetByPatientIdAsync(patientId, cancellationToken);
        if (!result.IsSuccess) return MapFailure(result.ErrorCode!, result.Error!);

        // A consultant's own login sees only the bills with their lines, cut down to those (ADR-148).
        if (ScopedConsultantId() is { } scoped)
        {
            IReadOnlyList<InvoiceResponse> own = result.Value!.Select(i => i.ForConsultant(scoped)).Where(i => i.Items.Count > 0).ToList();
            return Ok(Envelope(own));
        }

        return Ok(Envelope(result.Value));
    }

    /// <summary>Lists BillingType.Procedure invoice line items, paged/filtered — backs the
    /// OPD Procedures List tab. A separate, literal route (not a query-param mode switch on
    /// GetPaged) since this operates at the line-item level, not the whole-invoice level
    /// GetPaged/GetById/GetRecent all share.</summary>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("procedures")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ProcedureListItem>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProcedures([FromQuery] ProcedureListQuery query, CancellationToken cancellationToken)
    {
        // A consultant only ever sees their own billed procedures here — see
        // ClaimsPrincipalExtensions.GetScopedConsultantId's own doc comment. Overrides
        // whatever ConsultantId the client asked for (this also backs the OPD Procedures
        // List tab).
        var scopedConsultantId = User.GetScopedConsultantId();
        if (scopedConsultantId is not null)
        {
            query = query with { ConsultantId = scopedConsultantId.Value.ToString() };
        }

        var paged = await _service.GetProcedureLineItemsAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };

        return Ok(new ApiResponse<IReadOnlyList<ProcedureListItem>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>The Radiology page's list (ADR-210): one row per billed scan (BillingType.Radiology
    /// line), latest first, with its patient and where its bill stands — narrowed by
    /// <c>search</c> (patient name, UHID or phone, bill number, scan name), <c>categoryId</c>
    /// (a Diagnostic Category: Digital X-ray, Cardiology, Ultrasound…) and <c>consultantId</c>.
    /// Gated like the Radiology page itself (diagnostics.view), not by finance-billing.view: the
    /// scan room needs it, and it carries no amounts. Not cut down to a consultant's own lines —
    /// the doctor doing the scans needs the scans every doctor sent.</summary>
    /// <response code="200">One page of scans.</response>
    [Authorize]
    [RequirePermission("diagnostics.view")]
    [HttpGet("radiology")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RadiologyListItem>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRadiology([FromQuery] RadiologyListQuery query, CancellationToken cancellationToken)
    {
        var paged = await _service.GetRadiologyLineItemsAsync(query, cancellationToken);
        var meta = new PaginationMeta { Page = paged.Page, PageSize = paged.PageSize, TotalCount = paged.TotalCount, TotalPages = paged.TotalPages };

        return Ok(new ApiResponse<IReadOnlyList<RadiologyListItem>> { Data = paged.Items, Meta = meta });
    }

    /// <summary>ADR-211: the scan room's "Complete scan" — marks one billed scan done as its
    /// label is printed, and returns it as the Radiology list shows it (with its completion
    /// time, which the label prints). Needs diagnostics.create, like the lab's day-to-day steps
    /// (collecting a sample, entering a result).</summary>
    /// <response code="200">The scan is now done.</response>
    /// <response code="400">The line isn't a scan.</response>
    /// <response code="404">No such line on that bill.</response>
    /// <response code="409">The scan isn't paid for, its bill was cancelled, or it's already done.</response>
    [Authorize]
    [RequirePermission("diagnostics.create")]
    [HttpPost("{id:guid}/items/{itemId:guid}/scan-complete")]
    [ProducesResponseType(typeof(ApiResponse<RadiologyListItem>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CompleteScan(Guid id, Guid itemId, CancellationToken cancellationToken)
    {
        var result = await _service.CompleteScanAsync(id, itemId, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Money received in a period (ADR-125): every payment taken between
    /// <c>from</c> (inclusive) and <c>to</c> (exclusive), with its bill line and the visit's
    /// encounter type — backs the Collection Summary. Payments on voided bills are left out. A
    /// consultant's own login sees only payments for their lines, like the Procedures List. Only
    /// an Admin or a Super Admin sees days before yesterday (ADR-281), except for one bill's own payments
    /// (<c>invoiceId</c>).</summary>
    /// <response code="200">The payments, oldest first.</response>
    /// <response code="400">From/To missing, To not after From, or more than 366 days apart.</response>
    [Authorize]
    [RequirePermission("finance-billing.view")]
    [HttpGet("collections")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<CollectionPaymentResponse>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCollections([FromQuery] CollectionListQuery query, CancellationToken cancellationToken)
    {
        if (query.InvoiceId is null && User.GetEarliestVisible() is { } earliest && query.From < earliest)
        {
            if (query.To <= earliest) return Ok(Envelope<IReadOnlyList<CollectionPaymentResponse>>([]));
            query = query with { From = earliest };
        }

        var result = await _service.GetCollectionsAsync(query, User.GetScopedConsultantId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Records a payment against one line item, marking it Paid.</summary>
    [Authorize]
    [RequirePermission("finance-billing.edit")]
    [HttpPost("{id:guid}/items/{itemId:guid}/payments")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordPayment(Guid id, Guid itemId, [FromBody] RecordPaymentRequest request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(BuildRequestRequiredError());

        var result = await _service.RecordPaymentAsync(id, itemId, request, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Collects everything still owed on a bill in one go — the counter's Collect
    /// Payment for a bill saved unpaid, e.g. once its discount request is decided (ADR-109).
    /// Needs "create" like taking payment while billing does — the front desk's Receptionist
    /// role has create but not edit.</summary>
    /// <response code="200">Every unpaid line is now paid.</response>
    /// <response code="400">The rows don't cover the amount due, or split rows over-tender in a non-cash method.</response>
    /// <response code="404">No invoice was found for the given id.</response>
    /// <response code="409">The bill is voided, already paid, or has a discount waiting for approval.</response>
    [Authorize]
    [RequirePermission("finance-billing.create")]
    [HttpPost("{id:guid}/pay")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Pay(Guid id, [FromBody] PayInvoiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(BuildRequestRequiredError());

        var validation = await _payValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return BadRequest(BuildValidationError(validation));

        var result = await _service.PayAsync(id, request, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Edits a saved bill in place, keeping its number (ADR-193): anyone who can bill,
    /// on a bill made today that isn't cancelled and has no discount or cancellation waiting.
    /// Unpaid, its lines can change; paid, only the consultants and the patient can. See
    /// UpdateInvoiceRequest.</summary>
    [Authorize]
    [RequirePermission("finance-billing.create")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateInvoiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(BuildRequestRequiredError());

        var validation = await _updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return BadRequest(BuildValidationError(validation));

        // ADR-232: Edit Bill is its own switch on the Roles page, and a line added in the edit
        // needs its service's switch, like a new bill.
        if (!User.CanEditBills())
        {
            return NotPermitted(CannotEditMessage);
        }

        if (BillingPermissions.FirstNotAllowed(User, request.Items.Where(i => i.Id is null).Select(i => i.BillingType)) is { } notAllowed)
        {
            return NotPermitted($"Your role can't bill {BillingPermissions.Describe(notAllowed)}. Ask a Super Admin to turn it on in Roles → Billing.");
        }

        var result = await _service.UpdateAsync(id, request, User.GetBillingActor(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>Whether the bill can be edited now, and how far (ADR-193) — backs its Edit
    /// button.</summary>
    [Authorize]
    [RequirePermission("finance-billing.create")]
    [HttpGet("{id:guid}/edit-status")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceEditStatusResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEditStatus(Guid id, CancellationToken cancellationToken)
    {
        var result = await _service.GetEditStatusAsync(id, User.CanEditBillsAnyDay(), cancellationToken);
        if (!result.IsSuccess) return MapFailure(result.ErrorCode!, result.Error!);

        // ADR-232: without Edit Bill the button stays hidden, as for any other reason it can't be edited.
        return Ok(Envelope(User.CanEditBills()
            ? result.Value
            : result.Value! with { CanEdit = false, Reason = CannotEditMessage, LockedByCompletedScan = false, LabStartedLineIds = [] }));
    }

    private const string CannotEditMessage = "Your role can't edit bills. Ask a Super Admin to turn on Edit Bill in Roles → Billing.";

    /// <summary>ADR-232: a 403 for a Billing action the caller's role isn't allowed (Roles → Billing).</summary>
    private ObjectResult NotPermitted(string message) => StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
    {
        ErrorCode = BillingErrorCodes.NotPermitted,
        Message = message,
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    });

    /// <summary>Cancels an invoice that hasn't had any payment recorded against it — see
    /// Domain/Invoice.cs's Void for why a paid invoice is rejected instead. Requires the
    /// "delete" permission (already seeded, previously unused by Billing) rather than
    /// "edit" — voiding is a more sensitive action than recording a payment.</summary>
    [Authorize]
    [RequirePermission("finance-billing.delete")]
    [HttpPost("{id:guid}/void")]
    [ProducesResponseType(typeof(ApiResponse<InvoiceResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Void(Guid id, [FromBody] VoidInvoiceRequest request, CancellationToken cancellationToken)
    {
        if (request is null) return BadRequest(BuildRequestRequiredError());

        var validation = await _voidValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return BadRequest(BuildValidationError(validation));

        var result = await _service.VoidAsync(id, request, actorId: User.GetUserId(), cancellationToken);
        return result.IsSuccess ? Ok(Envelope(result.Value)) : MapFailure(result.ErrorCode!, result.Error!);
    }

    /// <summary>The consultant a caller is held to (a Doctor / Consultant login linked to a
    /// consultant record), as the string a line's BilledConsultantId holds; null for everyone
    /// else. See ClaimsPrincipalExtensions.GetScopedConsultantId.</summary>
    private string? ScopedConsultantId() => User.GetScopedConsultantId()?.ToString();

    private static ApiResponse<T> Envelope<T>(T? data) => new() { Data = data };

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            BillingErrorCodes.NotFound => StatusCodes.Status404NotFound,
            BillingErrorCodes.LineItemNotFound => StatusCodes.Status404NotFound,
            BillingErrorCodes.LineItemAlreadyPaid => StatusCodes.Status409Conflict,
            BillingErrorCodes.AlreadyVoided => StatusCodes.Status409Conflict,
            BillingErrorCodes.InvoiceVoided => StatusCodes.Status409Conflict,
            BillingErrorCodes.HasPayments => StatusCodes.Status409Conflict,
            BillingErrorCodes.EmptyInvoice => StatusCodes.Status400BadRequest,
            BillingErrorCodes.InvalidPatient => StatusCodes.Status400BadRequest,
            BillingErrorCodes.PaymentAmountMismatch => StatusCodes.Status400BadRequest,
            BillingErrorCodes.DiscountApprovalPending => StatusCodes.Status409Conflict,
            BillingErrorCodes.NothingToPay => StatusCodes.Status409Conflict,
            BillingErrorCodes.RevertPending => StatusCodes.Status409Conflict,
            BillingErrorCodes.ConsultationAlreadyBilled => StatusCodes.Status409Conflict,
            BillingErrorCodes.EditNotAllowed => StatusCodes.Status409Conflict,
            BillingErrorCodes.PaidAmountsLocked => StatusCodes.Status409Conflict,
            BillingErrorCodes.LabAlreadyStarted => StatusCodes.Status409Conflict,
            BillingErrorCodes.ScanNotPaid => StatusCodes.Status409Conflict,
            BillingErrorCodes.ScanAlreadyCompleted => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };

        return StatusCode(status, new ApiErrorResponse
        {
            ErrorCode = errorCode,
            Message = message,
            CorrelationId = HttpContext.GetCorrelationId(),
            Timestamp = DateTime.UtcNow,
        });
    }

    private ApiErrorResponse BuildValidationError(ValidationResult validation) => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "One or more validation errors occurred.",
        ValidationErrors = validation.Errors
            .Select(e => new ValidationErrorItem { Field = e.PropertyName, Message = e.ErrorMessage })
            .ToList(),
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };

    private ApiErrorResponse BuildRequestRequiredError() => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "The request body is missing or could not be parsed.",
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };
}
