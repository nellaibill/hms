using System.Globalization;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Application.Mapping;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// OP bill revert workflow (ADR-106): billing staff raise a request with a reason, a Super Admin
/// approves or rejects it, and approval reverts the invoice. Public for the same CS0051 reason
/// as <see cref="IInvoiceService"/>. Who may decide is checked by the controller (the caller's
/// login type), not here — this service only knows the actor's id and name, and whether they
/// signed in as an Admin or a Super Admin. One of those cancels any day's bill straight away,
/// with no approval asked for (ADR-228), and only they can cancel a bill with a completed scan
/// (ADR-212).
/// </summary>
public interface IInvoiceRevertService
{
    Task<Result<InvoiceRevertStatusResponse>> GetForInvoiceAsync(Guid invoiceId, bool isAdminOrSuperAdmin, CancellationToken cancellationToken);

    Task<Result<InvoiceRevertRequestResponse>> CreateAsync(Guid invoiceId, CreateInvoiceRevertRequest request, Guid? actorId, string? actorName, bool isAdminOrSuperAdmin, CancellationToken cancellationToken);

    Task<PagedResult<InvoiceRevertRequestResponse>> GetPagedAsync(InvoiceRevertRequestListQuery query, CancellationToken cancellationToken);

    Task<int> GetPendingCountAsync(CancellationToken cancellationToken);

    /// <summary>The Cancelled Bills report (ADR-188): every bill whose cancellation was approved in
    /// the period, oldest first. A consultant's own login (<paramref name="scopedConsultantId"/>)
    /// sees only bills with a line billed to them, the same rule as Collection Summary.</summary>
    Task<Result<IReadOnlyList<CancelledBillResponse>>> GetCancelledBillsAsync(CancelledBillListQuery query, Guid? scopedConsultantId, CancellationToken cancellationToken);

    /// <summary>Reasons this hospital has given for reverts before, most-used first — suggestions
    /// for the Request Revert dialog's Reason box.</summary>
    Task<IReadOnlyList<ReasonSuggestionResponse>> GetReasonSuggestionsAsync(int limit, CancellationToken cancellationToken);

    Task<Result<InvoiceRevertRequestResponse>> ApproveAsync(Guid id, ApproveInvoiceRevertRequest request, Guid? actorId, string? actorName, CancellationToken cancellationToken);

    Task<Result<InvoiceRevertRequestResponse>> RejectAsync(Guid id, RejectInvoiceRevertRequest request, Guid? actorId, string? actorName, CancellationToken cancellationToken);
}

internal class InvoiceRevertService : IInvoiceRevertService
{
    private const int MaxPageSize = 100;

    /// <summary>The longest Cancelled Bills period — the same year-and-a-day Collection Summary allows.</summary>
    private const int MaxReportRangeDays = 366;

    private readonly IInvoiceRepository _invoiceRepository;
    private readonly IInvoiceRevertRequestRepository _repository;
    private readonly IPatientVisitService _patientVisitService;
    private readonly IActivityLogService _activityLog;
    private readonly IBillingSettingsService _billingSettings;
    private readonly TimeProvider _clock;
    private readonly ILabOrderService _labOrderService;
    private readonly ILogger<InvoiceRevertService> _logger;

    /// <summary>The decision note on a revert approved at the moment it was raised (ADR-136).</summary>
    internal const string AutoApprovedNote = "Approved automatically — bill cancellation approval is switched off.";

    /// <summary>The decision note on a bill an Admin or a Super Admin cancelled themselves (ADR-228).</summary>
    internal const string CancelledByAdminNote = "Cancelled directly by an Admin / Super Admin — no approval needed.";

    public InvoiceRevertService(
        IInvoiceRepository invoiceRepository,
        IInvoiceRevertRequestRepository repository,
        IPatientVisitService patientVisitService,
        IActivityLogService activityLog,
        IBillingSettingsService billingSettings,
        TimeProvider clock,
        ILabOrderService labOrderService,
        ILogger<InvoiceRevertService> logger)
    {
        _invoiceRepository = invoiceRepository;
        _repository = repository;
        _patientVisitService = patientVisitService;
        _activityLog = activityLog;
        _billingSettings = billingSettings;
        _clock = clock;
        _labOrderService = labOrderService;
        _logger = logger;
    }

    /// <summary>The hospital-local calendar day a UTC instant falls on — "today" is judged in
    /// India Standard Time, not UTC, which trails it by 5½ hours (same rule as PharmacyClock).</summary>
    internal static DateOnly HospitalDate(DateTime utc)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), MonthlySeries.HospitalTimeZone));

    // Best-effort audit write (never throws - see IActivityLogService); runs only after the
    // change itself has been committed.
    private Task LogAsync(string action, string entityType, Guid entityId, string invoiceNumber, string description, object? oldValues, object? newValues, Guid? actorId, CancellationToken cancellationToken)
        => _activityLog.LogAsync(new ActivityLogRequest
        {
            Action = action,
            Module = ActivityLogModules.Billing,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            EntityReference = invoiceNumber,
            Description = description,
            OldValues = oldValues,
            NewValues = newValues,
            UserId = actorId,
        }, cancellationToken);

    /// <summary>
    /// Why <paramref name="invoice"/> can't be reverted, or null if it can. Only OP bills are
    /// covered: Pharmacy lines would also need their stock put back and InpatientCharge lines
    /// belong to an IPD final bill, so either one rules the invoice out, as does a visit of any
    /// type other than OP. A bill with no registered visit (VisitId falls back to PatientId — see
    /// CreateInvoiceRequest.VisitId) or whose visit can't be found is an OPD Billing Entry bill
    /// and counts as OP. A revert can also only be raised on the day the bill was made (hospital
    /// time) — an older bill is a settled day's collection — except by an Admin or a Super Admin,
    /// who can cancel a bill from any day (ADR-228). Approving isn't limited to that day.
    /// A bill on hold for a discount (ADR-109) waits until the discount is decided: reverting it
    /// would leave the discount request in the approval queue against a dead bill.
    /// </summary>
    private async Task<string?> GetIneligibleReasonAsync(Invoice invoice, bool isAdminOrSuperAdmin, CancellationToken cancellationToken)
    {
        if (invoice.IsVoided)
        {
            return invoice.IsReverted ? "This bill has already been cancelled." : "This bill has been voided.";
        }

        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            return "This bill's discount is still waiting for approval — a cancellation can be requested once it's approved or rejected.";
        }

        if (invoice.Items.Any(i => i.BillingType is BillingType.Pharmacy or BillingType.InpatientCharge))
        {
            return "Only OP bills can be cancelled — this bill has pharmacy or inpatient charges.";
        }

        if (invoice.VisitId != invoice.PatientId)
        {
            var visit = await _patientVisitService.GetByIdAsync(invoice.PatientId, invoice.VisitId, cancellationToken);
            // OP Accounts covers OP and Emergency bills (ADR-146), so both can be reverted.
            if (visit is { IsSuccess: true, Value: { } found } && found.VisitType is not (VisitType.OP or VisitType.Emergency))
            {
                return $"Only OP and Emergency bills can be cancelled — this bill belongs to a {found.VisitType} visit.";
            }
        }

        var billDate = HospitalDate(invoice.CreatedAt);
        if (!isAdminOrSuperAdmin && billDate != HospitalDate(_clock.GetUtcNow().UtcDateTime))
        {
            return $"A cancellation can only be requested on the day the bill was made — this bill is from {billDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.";
        }

        return null;
    }

    public async Task<Result<InvoiceRevertStatusResponse>> GetForInvoiceAsync(Guid invoiceId, bool isAdminOrSuperAdmin, CancellationToken cancellationToken)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(invoiceId, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceRevertStatusResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{invoiceId}' was not found.");
        }

        var requests = await _repository.GetByInvoiceIdAsync(invoiceId, cancellationToken);
        var ruleReason = requests.Any(r => r.Status == InvoiceRevertRequestStatus.Pending)
            ? "A cancellation request for this bill is already waiting for Super Admin approval."
            : await GetIneligibleReasonAsync(invoice, isAdminOrSuperAdmin, cancellationToken);
        // The completed-scan lock (ADR-212) counts only when nothing else stops the request, so
        // the page can tell "show the scan popup" apart from every older reason (button hidden).
        var scanReason = ruleReason is null ? CompletedScanLock.CancelReason(invoice, isAdminOrSuperAdmin) : null;
        // ADR-250: likewise a completed lab test, checked last.
        var labReason = ruleReason is null && scanReason is null
            ? CompletedLabLock.CancelReason(await CompletedLabLock.CompletedAtAsync(invoice, _labOrderService, _logger, cancellationToken), isAdminOrSuperAdmin)
            : null;
        var ineligibleReason = ruleReason ?? scanReason ?? labReason;

        return Result<InvoiceRevertStatusResponse>.Success(new InvoiceRevertStatusResponse
        {
            CanRequest = ineligibleReason is null,
            IneligibleReason = ineligibleReason,
            LockedByCompletedScan = scanReason is not null,
            LockedByCompletedLab = labReason is not null,
            CancelsWithoutApproval = isAdminOrSuperAdmin,
            Requests = requests.Select(ToRevertResponse).ToList(),
        });
    }

    public async Task<Result<InvoiceRevertRequestResponse>> CreateAsync(Guid invoiceId, CreateInvoiceRevertRequest request, Guid? actorId, string? actorName, bool isAdminOrSuperAdmin, CancellationToken cancellationToken)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(invoiceId, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{invoiceId}' was not found.");
        }

        var existing = await _repository.GetByInvoiceIdAsync(invoiceId, cancellationToken);
        if (existing.Any(r => r.Status == InvoiceRevertRequestStatus.Pending))
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertAlreadyPending, "A cancellation request for this bill is already waiting for Super Admin approval.");
        }

        var ineligibleReason = await GetIneligibleReasonAsync(invoice, isAdminOrSuperAdmin, cancellationToken) ?? CompletedScanLock.CancelReason(invoice, isAdminOrSuperAdmin);
        if (ineligibleReason is null && !isAdminOrSuperAdmin)
        {
            ineligibleReason = CompletedLabLock.CancelReason(await CompletedLabLock.CompletedAtAsync(invoice, _labOrderService, _logger, cancellationToken), isAdminOrSuperAdmin);
        }

        if (ineligibleReason is not null)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertNotEligible, ineligibleReason);
        }

        var revertRequest = InvoiceRevertRequest.Create(invoice, request.Reason, actorName, actorId);
        await _repository.AddAsync(revertRequest, cancellationToken);

        // An Admin or a Super Admin cancels the bill themselves (ADR-228), and while bill
        // cancellation approval is switched off (ADR-136) so does anyone — the bill is reverted
        // right away, recorded as approved by whoever asked, in the same save as the request.
        var approveNow = isAdminOrSuperAdmin || !(await _billingSettings.GetAsync(cancellationToken)).RevertsNeedApproval;
        var invoiceBefore = approveNow ? invoice.ToResponse() : null;
        if (approveNow)
        {
            invoice.Revert(revertRequest.Reason, actorId);
            revertRequest.Approve(invoice, actorId, actorName, isAdminOrSuperAdmin ? CancelledByAdminNote : AutoApprovedNote);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        var response = ToRevertResponse(revertRequest);
        await LogAsync(ActivityLogActions.Create, "InvoiceRevertRequest", revertRequest.Id, invoice.InvoiceNumber, $"Requested cancellation of invoice {invoice.InvoiceNumber}: {revertRequest.Reason}", null, response, actorId, cancellationToken);
        if (approveNow)
        {
            var how = isAdminOrSuperAdmin ? "directly (Admin / Super Admin)" : "without approval (switched off)";
            await LogAsync(ActivityLogActions.Void, "Invoice", invoice.Id, invoice.InvoiceNumber, $"Cancelled invoice {invoice.InvoiceNumber}{OlderBillNote(invoice)} {how}: {revertRequest.Reason}", invoiceBefore, invoice.ToResponse(), actorId, cancellationToken);
        }

        return Result<InvoiceRevertRequestResponse>.Success(response);
    }

    /// <summary>" (bill of 07/12/2026)" for a bill from before today (hospital time), so the
    /// Activity Log shows an older day's bill was cancelled (ADR-228); empty for today's.</summary>
    private string OlderBillNote(Invoice invoice)
    {
        var billDate = HospitalDate(invoice.CreatedAt);
        return billDate == HospitalDate(_clock.GetUtcNow().UtcDateTime)
            ? string.Empty
            : $" (bill of {billDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})";
    }

    public async Task<PagedResult<InvoiceRevertRequestResponse>> GetPagedAsync(InvoiceRevertRequestListQuery query, CancellationToken cancellationToken)
    {
        var bounded = query with { Page = Math.Max(query.Page, 1), PageSize = Math.Clamp(query.PageSize, 1, MaxPageSize) };
        var (items, totalCount) = await _repository.GetPagedAsync(bounded, cancellationToken);
        return new PagedResult<InvoiceRevertRequestResponse>(items.Select(ToRevertResponse).ToList(), bounded.Page, bounded.PageSize, totalCount);
    }

    public Task<int> GetPendingCountAsync(CancellationToken cancellationToken) => _repository.CountPendingAsync(cancellationToken);

    public async Task<Result<IReadOnlyList<CancelledBillResponse>>> GetCancelledBillsAsync(CancelledBillListQuery query, Guid? scopedConsultantId, CancellationToken cancellationToken)
    {
        if (query.From is not { } from || query.To is not { } to || to <= from || (to - from).TotalDays > MaxReportRangeDays)
        {
            return Result<IReadOnlyList<CancelledBillResponse>>.Failure(
                BillingErrorCodes.InvalidDateRange,
                $"Give a From and a To, with To after From and no more than {MaxReportRangeDays} days apart.");
        }

        var approved = await _repository.GetApprovedBetweenAsync(from.UtcDateTime, to.UtcDateTime, cancellationToken);
        var scopedId = scopedConsultantId?.ToString();

        var rows = new List<CancelledBillResponse>(approved.Count);
        foreach (var (request, invoice) in approved)
        {
            var lines = invoice?.Items ?? [];
            var consultantIds = lines
                .Select(line => line.BilledConsultantId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (scopedId is not null && !consultantIds.Contains(scopedId, StringComparer.OrdinalIgnoreCase)) continue;

            rows.Add(new CancelledBillResponse
            {
                RevertRequestId = request.Id,
                InvoiceId = request.InvoiceId,
                InvoiceNumber = request.InvoiceNumber,
                BilledAt = invoice?.CreatedAt,
                PatientId = request.PatientId,
                PatientName = request.PatientName,
                PatientUhid = request.PatientUhid,
                NetAmount = request.NetAmount,
                RefundedAmount = request.PaidAmount,
                Reason = request.Reason,
                RequestedByName = request.RequestedByName,
                RequestedAt = request.CreatedAt,
                CancelledByName = request.DecidedByName,
                // Approved requests always carry their decision time; CreatedAt only guards a bad row.
                CancelledAt = request.DecidedAt ?? request.CreatedAt,
                DecisionNotes = request.DecisionNotes,
                AutoApproved = request.DecisionNotes == AutoApprovedNote,
                ConsultantIds = consultantIds,
                BillingTypes = lines.Select(line => line.BillingType).Distinct().ToList(),
            });
        }

        return Result<IReadOnlyList<CancelledBillResponse>>.Success(rows);
    }

    public async Task<IReadOnlyList<ReasonSuggestionResponse>> GetReasonSuggestionsAsync(int limit, CancellationToken cancellationToken)
        => ReasonSuggestions.Rank(await _repository.GetRecentReasonsAsync(ReasonSuggestions.SampleSize, cancellationToken), limit);

    public async Task<Result<InvoiceRevertRequestResponse>> ApproveAsync(Guid id, ApproveInvoiceRevertRequest request, Guid? actorId, string? actorName, CancellationToken cancellationToken)
    {
        var revertRequest = await _repository.GetByIdAsync(id, cancellationToken);
        if (revertRequest is null)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertRequestNotFound, $"Cancellation request '{id}' was not found.");
        }

        if (revertRequest.Status != InvoiceRevertRequestStatus.Pending)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertRequestNotPending, $"This cancellation request has already been {revertRequest.Status.ToString().ToLowerInvariant()}.");
        }

        var invoice = await _invoiceRepository.GetByIdAsync(revertRequest.InvoiceId, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{revertRequest.InvoiceId}' was not found.");
        }

        if (invoice.IsVoided)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.AlreadyVoided, "This bill has already been voided — reject the request instead.");
        }

        // A discount can still be asked for on the saved bill after the revert was requested.
        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertNotEligible, "A discount request on this bill is still waiting — approve or reject it first.");
        }

        var invoiceBefore = invoice.ToResponse();

        // One SaveChanges for both: the request and its invoice share BillingDbContext.
        invoice.Revert(revertRequest.Reason, actorId);
        revertRequest.Approve(invoice, actorId, actorName, request.Notes);
        await _repository.SaveChangesAsync(cancellationToken);

        var response = ToRevertResponse(revertRequest);
        await LogAsync(ActivityLogActions.Update, "InvoiceRevertRequest", revertRequest.Id, invoice.InvoiceNumber, $"Approved cancellation of invoice {invoice.InvoiceNumber} — refund {ActivityLogMoney.Format(revertRequest.PaidAmount)}", null, response, actorId, cancellationToken);
        await LogAsync(ActivityLogActions.Void, "Invoice", invoice.Id, invoice.InvoiceNumber, $"Cancelled invoice {invoice.InvoiceNumber}: {revertRequest.Reason}", invoiceBefore, invoice.ToResponse(), actorId, cancellationToken);

        return Result<InvoiceRevertRequestResponse>.Success(response);
    }

    public async Task<Result<InvoiceRevertRequestResponse>> RejectAsync(Guid id, RejectInvoiceRevertRequest request, Guid? actorId, string? actorName, CancellationToken cancellationToken)
    {
        var revertRequest = await _repository.GetByIdAsync(id, cancellationToken);
        if (revertRequest is null)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertRequestNotFound, $"Cancellation request '{id}' was not found.");
        }

        if (revertRequest.Status != InvoiceRevertRequestStatus.Pending)
        {
            return Result<InvoiceRevertRequestResponse>.Failure(BillingErrorCodes.RevertRequestNotPending, $"This cancellation request has already been {revertRequest.Status.ToString().ToLowerInvariant()}.");
        }

        revertRequest.Reject(actorId, actorName, request.Notes);
        await _repository.SaveChangesAsync(cancellationToken);

        var response = ToRevertResponse(revertRequest);
        await LogAsync(ActivityLogActions.Update, "InvoiceRevertRequest", revertRequest.Id, revertRequest.InvoiceNumber, $"Rejected cancellation of invoice {revertRequest.InvoiceNumber}: {revertRequest.DecisionNotes}", null, response, actorId, cancellationToken);

        return Result<InvoiceRevertRequestResponse>.Success(response);
    }

    private static InvoiceRevertRequestResponse ToRevertResponse(InvoiceRevertRequest r) => new()
    {
        Id = r.Id,
        InvoiceId = r.InvoiceId,
        InvoiceNumber = r.InvoiceNumber,
        PatientId = r.PatientId,
        PatientName = r.PatientName,
        PatientUhid = r.PatientUhid,
        NetAmount = r.NetAmount,
        PaidAmount = r.PaidAmount,
        Reason = r.Reason,
        Status = r.Status,
        RequestedBy = r.CreatedBy,
        RequestedByName = r.RequestedByName,
        RequestedAt = r.CreatedAt,
        DecidedBy = r.DecidedBy,
        DecidedByName = r.DecidedByName,
        DecidedAt = r.DecidedAt,
        DecisionNotes = r.DecisionNotes,
    };
}
