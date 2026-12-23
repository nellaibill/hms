using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Application.Mapping;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Laboratory.Application;

/// <summary>
/// Public (not internal): LabOrdersController — which ASP.NET Core requires to be a public
/// class with a public constructor for controller discovery/DI activation — takes this as a
/// constructor dependency; a public constructor cannot have an internal parameter type
/// (CS0051). It's also the cross-module seam Billing's InvoiceService calls into (in-process,
/// best-effort) via CreateFromInvoiceAsync — see that method's own doc comment for why there's
/// deliberately no public HTTP endpoint for it.
/// </summary>
public interface ILabOrderService
{
    /// <summary>The one entry point Billing calls, right after an invoice containing at least
    /// one BillingType.Laboratory line item is persisted. Idempotent: a retried call for the
    /// same InvoiceId returns the existing order (Result.Success) rather than duplicating —
    /// see the unique index on LabOrder.InvoiceId, which backstops this at the database level
    /// too. Not exposed as a controller action: lab staff never manually create a patient
    /// billing request, only Billing does, in-process (see LabOrdersController's own doc
    /// comment).</summary>
    Task<Result<LabOrderResponse>> CreateFromInvoiceAsync(CreateLabOrderFromInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>
    /// ADR-193: brings an invoice's lab order in line with the bill after it was edited.
    /// <paramref name="request"/> carries the bill as it is now — its patient and visit, and
    /// every Laboratory line still on it. Tests for lines no longer there, or changed
    /// to another test, come off the order; lines new to it get their tests added; a line whose
    /// consultant changed passes that on. The order moves with the bill to another patient. An
    /// order left with no tests is deleted, and a bill with no order yet gets one (as
    /// CreateFromInvoiceAsync). A test the lab has started on is never taken off — Billing
    /// refuses that edit first (see GetStartedInvoiceLinesAsync) — unless
    /// <see cref="CreateLabOrderFromInvoiceRequest.RemoveStartedTests"/> says an Admin or Super
    /// Admin made it (ADR-262). Best-effort for Billing, like CreateFromInvoiceAsync.
    /// </summary>
    Task<Result> SyncFromInvoiceAsync(CreateLabOrderFromInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>ADR-193: the invoice lines whose tests the lab has started on (a sample collected
    /// or any later step). Billing won't change, remove or move those lines. Empty when the
    /// invoice has no lab order.</summary>
    Task<IReadOnlyCollection<Guid>> GetStartedInvoiceLinesAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>ADR-250: when the lab last completed a test on this invoice (its results saved,
    /// so the test is Verified), or null when no test on it is completed or it has no lab order.
    /// Billing uses it to stop a receptionist editing or cancelling the bill.</summary>
    Task<DateTime?> GetTestsCompletedAtAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>ADR-270: each bill's lab report time — when results were last saved on its lab
    /// order — for the Lab OP Report's Report Generation Time column. Bills with no lab order or
    /// no results saved yet are left out.</summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> GetResultsSavedAtAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);

    /// <summary>The IPD counterpart to CreateFromInvoiceAsync — called by
    /// IPD.Application.IPDLabOrderService when a ward doctor places a lab order directly on an
    /// admission, no invoice required (see Domain/LabOrder.cs's CreateForAdmission for why
    /// InvoiceId/VisitId are null on the resulting order). Not idempotent by design — unlike
    /// invoices, each call is a genuinely new order the doctor placed, mirroring
    /// IPD.DoctorOrder's each-placement-is-a-new-row semantics.</summary>
    Task<Result<LabOrderResponse>> CreateFromAdmissionAsync(CreateLabOrderFromAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The lab list's page, each order with its bill's payment status (ADR-219).</summary>
    Task<PagedResult<LabOrderResponse>> GetPagedAsync(LabOrderListQuery query, CancellationToken cancellationToken);

    /// <summary>ADR-219: the order's bill as the lab sees it (see <see cref="ILabBillLookup"/>).
    /// Fails with BillNotFound for an order with no bill.</summary>
    Task<Result<LabOrderBillResponse>> GetBillAsync(Guid orderId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<LabOrderResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<LabOrderResponse>>> GetByAdmissionIdAsync(Guid admissionId, CancellationToken cancellationToken);

    Task<Result<LabDashboardSummaryResponse>> GetDashboardSummaryAsync(CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> CollectSampleAsync(Guid itemId, CollectSampleRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> RejectSampleAsync(Guid itemId, RejectSampleRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> RequestRecollectionAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> ReceiveSampleAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> StartProcessingAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> SaveResultDraftAsync(Guid itemId, SaveResultDraftRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Result-entry-only flow (ADR-206, ADR-207): saves the results of several items of
    /// one order in one go; each item is complete (Verified) once saved and can be edited again.
    /// All or nothing — one refused item saves none.</summary>
    Task<Result<LabOrderResponse>> SaveOrderResultsAsync(Guid orderId, SaveOrderResultsRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> SubmitForVerificationAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> VerifyAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> RejectForCorrectionAsync(Guid itemId, RejectForCorrectionRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> GenerateReportAsync(Guid orderId, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<LabOrderResponse>> ReleaseReportAsync(Guid orderId, Guid? actorId, CancellationToken cancellationToken);
}

internal class LabOrderService : ILabOrderService
{
    private readonly ILabOrderRepository _repository;
    private readonly ILabOrderNumberGenerator _numberGenerator;
    private readonly IDiagnosticServiceService _diagnosticServiceService;
    private readonly IDiagnosticPackageService _diagnosticPackageService;
    private readonly ILabBillLookup _billLookup;
    private readonly ILogger<LabOrderService> _logger;

    public LabOrderService(
        ILabOrderRepository repository,
        ILabOrderNumberGenerator numberGenerator,
        IDiagnosticServiceService diagnosticServiceService,
        IDiagnosticPackageService diagnosticPackageService,
        ILabBillLookup billLookup,
        ILogger<LabOrderService> logger)
    {
        _repository = repository;
        _numberGenerator = numberGenerator;
        _diagnosticServiceService = diagnosticServiceService;
        _diagnosticPackageService = diagnosticPackageService;
        _billLookup = billLookup;
        _logger = logger;
    }

    public async Task<Result<LabOrderResponse>> CreateFromInvoiceAsync(CreateLabOrderFromInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var existing = await _repository.GetByInvoiceIdAsync(request.InvoiceId, cancellationToken);
        if (existing is not null)
        {
            return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(existing, cancellationToken));
        }

        var resolved = await ResolveInvoiceLineSpecsAsync(request.Lines, cancellationToken);
        if (!resolved.IsSuccess)
        {
            return Result<LabOrderResponse>.Failure(resolved.ErrorCode!, resolved.Error!);
        }

        var itemSpecs = resolved.Value!;

        if (itemSpecs.Count == 0)
        {
            return Result<LabOrderResponse>.Failure(
                LaboratoryErrorCodes.EmptyOrder,
                "No laboratory tests could be resolved from the supplied invoice lines.");
        }

        var labOrderNumber = await _numberGenerator.NextLabOrderNumberAsync(cancellationToken);

        var order = LabOrder.Create(
            labOrderNumber,
            request.InvoiceId,
            request.PatientId,
            request.PatientName,
            request.PatientUhid,
            request.VisitId,
            request.Source,
            itemSpecs,
            actorId);

        await _repository.AddAsync(order, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    /// <summary>
    /// The tests for invoice lines: a package line expands into one test per Laboratory service
    /// in it, a service line is that one test. A package that can't be found, or a package
    /// member that can't, is skipped with a warning. A radiology service is skipped (ADR-216:
    /// scans are worked on the Radiology page, not here); any other service line fails. Shared
    /// by CreateFromInvoiceAsync and SyncFromInvoiceAsync.
    /// </summary>
    private async Task<Result<List<LabOrderItemSpec>>> ResolveInvoiceLineSpecsAsync(IEnumerable<CreateLabOrderLineRequest> lines, CancellationToken cancellationToken)
    {
        var itemSpecs = new List<LabOrderItemSpec>();

        foreach (var line in lines)
        {
            if (line.PackageId is { } packageId)
            {
                var packageResult = await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken);
                if (!packageResult.IsSuccess)
                {
                    _logger.LogWarning(
                        "Laboratory: package '{PackageId}' referenced by invoice line '{InvoiceLineItemId}' could not be resolved — skipping.",
                        packageId, line.InvoiceLineItemId);
                    continue;
                }

                // A package could in theory mix service types (e.g. a lab test bundled with a
                // scan or a procedure) — only the Laboratory-typed members become tests (ADR-216).
                foreach (var packageItem in packageResult.Value!.Items)
                {
                    var serviceResult = await _diagnosticServiceService.GetByIdAsync(packageItem.ServiceId, cancellationToken);
                    if (!serviceResult.IsSuccess)
                    {
                        _logger.LogWarning(
                            "Laboratory: service '{ServiceId}' in package '{PackageId}' could not be resolved — skipping.",
                            packageItem.ServiceId, packageId);
                        continue;
                    }

                    if (serviceResult.Value!.ServiceType != DiagnosticTestServiceType.Laboratory)
                    {
                        continue;
                    }

                    itemSpecs.Add(new LabOrderItemSpec(
                        serviceResult.Value.Id,
                        packageId,
                        serviceResult.Value.Name,
                        line.InvoiceLineItemId,
                        line.DepartmentId,
                        line.ConsultantId,
                        null));
                }
            }
            else if (line.ServiceId is { } serviceId)
            {
                var serviceResult = await _diagnosticServiceService.GetByIdAsync(serviceId, cancellationToken);
                if (serviceResult is { IsSuccess: true, Value.ServiceType: DiagnosticTestServiceType.Radiology })
                {
                    continue;
                }

                if (!serviceResult.IsSuccess || serviceResult.Value!.ServiceType != DiagnosticTestServiceType.Laboratory)
                {
                    return Result<List<LabOrderItemSpec>>.Failure(
                        LaboratoryErrorCodes.InvalidServiceOrPackage,
                        $"Service '{serviceId}' could not be resolved as a laboratory service.");
                }

                itemSpecs.Add(new LabOrderItemSpec(
                    serviceResult.Value.Id,
                    null,
                    serviceResult.Value.Name,
                    line.InvoiceLineItemId,
                    line.DepartmentId,
                    line.ConsultantId,
                    null));
            }
        }

        return Result<List<LabOrderItemSpec>>.Success(itemSpecs);
    }

    public async Task<Result> SyncFromInvoiceAsync(CreateLabOrderFromInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByInvoiceIdAsync(request.InvoiceId, cancellationToken);
        if (order is null)
        {
            if (request.Lines.Count == 0)
            {
                return Result.Success();
            }

            var created = await CreateFromInvoiceAsync(request, actorId, cancellationToken);
            return created.IsSuccess ? Result.Success() : Result.Failure(created.ErrorCode!, created.Error!);
        }

        var linesById = request.Lines
            .GroupBy(l => l.InvoiceLineItemId)
            .ToDictionary(g => g.Key, g => g.First());
        var itemsByLine = order.Items
            .Where(i => i.InvoiceLineItemId is not null)
            .GroupBy(i => i.InvoiceLineItemId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var linesToAdd = new List<CreateLabOrderLineRequest>();
        foreach (var (lineId, items) in itemsByLine)
        {
            if (linesById.TryGetValue(lineId, out var line) && IsSameTest(items, line))
            {
                foreach (var item in items)
                {
                    item.ChangeReferral(line.DepartmentId, line.ConsultantId, actorId);
                }

                continue;
            }

            // The line is gone from the bill, or now bills another test.
            foreach (var item in items)
            {
                if (item.IsStarted && request.RemoveStartedTests)
                {
                    // ADR-262: an Admin or Super Admin changed or removed the line.
                    _logger.LogInformation(
                        "Laboratory: '{TestName}' on lab order '{LabOrderNumber}' was already started ({Status}); taken off with its results because an Admin or Super Admin changed or removed invoice line '{InvoiceLineItemId}'.",
                        item.TestName, order.LabOrderNumber, item.Status, lineId);
                    order.RemoveItem(item.Id, actorId, evenIfStarted: true);
                    continue;
                }

                if (item.IsStarted)
                {
                    _logger.LogWarning(
                        "Laboratory: '{TestName}' on lab order '{LabOrderNumber}' was already started, so it stays although its invoice line '{InvoiceLineItemId}' was changed or removed.",
                        item.TestName, order.LabOrderNumber, lineId);
                    continue;
                }

                order.RemoveItem(item.Id, actorId);
            }

            if (line is not null)
            {
                linesToAdd.Add(line);
            }
        }

        linesToAdd.AddRange(request.Lines.Where(l => !itemsByLine.ContainsKey(l.InvoiceLineItemId)));
        if (linesToAdd.Count > 0)
        {
            var resolved = await ResolveInvoiceLineSpecsAsync(linesToAdd, cancellationToken);
            if (!resolved.IsSuccess)
            {
                return Result.Failure(resolved.ErrorCode!, resolved.Error!);
            }

            if (resolved.Value!.Count > 0)
            {
                order.AddItems(resolved.Value, actorId);
            }
        }

        order.ChangePatient(request.PatientId, request.PatientName, request.PatientUhid, request.VisitId, request.Source, actorId);

        // Nothing left to test: delete the order, so a later edit that bills a test again
        // raises a fresh one (the unique InvoiceId index only counts orders not deleted).
        if (order.Items.Count == 0)
        {
            order.SoftDelete(actorId);
        }

        await _repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>Whether a line's tests on the order are still the test the line bills: the same
    /// package for a package line, the same single service for a service line.</summary>
    private static bool IsSameTest(IReadOnlyCollection<LabOrderItem> items, CreateLabOrderLineRequest line)
        => line.PackageId is { } packageId
            ? items.All(i => i.PackageId == packageId)
            : line.ServiceId is { } serviceId && items.All(i => i.PackageId is null && i.ServiceId == serviceId);

    public async Task<IReadOnlyCollection<Guid>> GetStartedInvoiceLinesAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByInvoiceIdAsync(invoiceId, cancellationToken);
        return order is null
            ? []
            : order.Items
                .Where(i => i.IsStarted && i.InvoiceLineItemId is not null)
                .Select(i => i.InvoiceLineItemId!.Value)
                .Distinct()
                .ToList();
    }

    public Task<IReadOnlyDictionary<Guid, DateTime>> GetResultsSavedAtAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
        => _repository.GetResultsSavedAtByInvoiceAsync(invoiceIds, cancellationToken);

    public async Task<DateTime?> GetTestsCompletedAtAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByInvoiceIdAsync(invoiceId, cancellationToken);
        return order?.Items
            .Where(i => i.Status == LabOrderItemStatus.Verified)
            .Max(i => i.VerifiedAt);
    }

    /// <summary>Mirrors CreateFromInvoiceAsync's service/package resolution, with one
    /// deliberate difference: an unresolvable service or package fails the whole call
    /// immediately (Result.Failure) rather than being logged and skipped. Invoice-originated
    /// lines are trusted (Billing already validated the line before calling here) and best-
    /// effort by design (must never fail the invoice); this is a doctor directly placing an
    /// order through IPD's UI, so surfacing a bad selection immediately is better UX than
    /// silently dropping it.</summary>
    public async Task<Result<LabOrderResponse>> CreateFromAdmissionAsync(CreateLabOrderFromAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var itemSpecs = new List<LabOrderItemSpec>();

        foreach (var line in request.Lines)
        {
            if (line.PackageId is { } packageId)
            {
                var packageResult = await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken);
                if (!packageResult.IsSuccess)
                {
                    return Result<LabOrderResponse>.Failure(
                        LaboratoryErrorCodes.InvalidServiceOrPackage,
                        $"Package '{packageId}' could not be resolved.");
                }

                // A package could in theory mix service types (e.g. a lab test bundled with a
                // procedure) — only the Laboratory-typed members are expanded into LabOrderItems.
                foreach (var packageItem in packageResult.Value!.Items)
                {
                    var serviceResult = await _diagnosticServiceService.GetByIdAsync(packageItem.ServiceId, cancellationToken);
                    if (!serviceResult.IsSuccess)
                    {
                        _logger.LogWarning(
                            "Laboratory: service '{ServiceId}' in package '{PackageId}' could not be resolved — skipping.",
                            packageItem.ServiceId, packageId);
                        continue;
                    }

                    if (serviceResult.Value!.ServiceType != DiagnosticTestServiceType.Laboratory)
                    {
                        continue;
                    }

                    itemSpecs.Add(new LabOrderItemSpec(
                        serviceResult.Value.Id,
                        packageId,
                        serviceResult.Value.Name,
                        null,
                        line.DepartmentId,
                        line.ConsultantId,
                        null));
                }
            }
            else if (line.ServiceId is { } serviceId)
            {
                var serviceResult = await _diagnosticServiceService.GetByIdAsync(serviceId, cancellationToken);
                if (!serviceResult.IsSuccess || serviceResult.Value!.ServiceType != DiagnosticTestServiceType.Laboratory)
                {
                    return Result<LabOrderResponse>.Failure(
                        LaboratoryErrorCodes.InvalidServiceOrPackage,
                        $"Service '{serviceId}' could not be resolved as a laboratory service.");
                }

                itemSpecs.Add(new LabOrderItemSpec(
                    serviceResult.Value.Id,
                    null,
                    serviceResult.Value.Name,
                    null,
                    line.DepartmentId,
                    line.ConsultantId,
                    null));
            }
        }

        if (itemSpecs.Count == 0)
        {
            return Result<LabOrderResponse>.Failure(
                LaboratoryErrorCodes.EmptyOrder,
                "No laboratory items could be resolved from the supplied lines.");
        }

        var labOrderNumber = await _numberGenerator.NextLabOrderNumberAsync(cancellationToken);

        var order = LabOrder.CreateForAdmission(
            labOrderNumber,
            request.AdmissionId,
            request.PatientId,
            request.PatientName,
            request.PatientUhid,
            itemSpecs,
            actorId);

        await _repository.AddAsync(order, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    public async Task<Result<LabOrderResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByIdAsync(id, cancellationToken);
        return order is null
            ? Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.OrderNotFound, $"Lab order '{id}' was not found.")
            : Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    public async Task<PagedResult<LabOrderResponse>> GetPagedAsync(LabOrderListQuery query, CancellationToken cancellationToken)
    {
        // ADR-219: Billing knows which bills are paid, so a payment filter first takes the bills of
        // every order the other filters match and keeps those with the status asked for.
        IReadOnlyCollection<Guid>? invoiceIds = null;
        if (query.PaymentStatus is { } wanted)
        {
            var candidates = await _repository.GetInvoiceIdsAsync(query, cancellationToken);
            var statuses = candidates.Count == 0
                ? new Dictionary<Guid, LabPaymentStatus>()
                : await _billLookup.GetPaymentStatusesAsync(candidates, cancellationToken);
            invoiceIds = statuses.Where(entry => entry.Value == wanted).Select(entry => entry.Key).ToList();
        }

        var (items, totalCount) = await _repository.GetPagedAsync(query, invoiceIds, cancellationToken);
        var responses = await ToOrderResponsesAsync(items, cancellationToken);

        var pageInvoiceIds = items.Where(o => o.InvoiceId.HasValue).Select(o => o.InvoiceId!.Value).Distinct().ToList();
        if (pageInvoiceIds.Count > 0)
        {
            var paymentStatuses = await _billLookup.GetPaymentStatusesAsync(pageInvoiceIds, cancellationToken);
            responses = responses
                .Select(r => r.InvoiceId is { } invoiceId && paymentStatuses.TryGetValue(invoiceId, out var status) ? r with { PaymentStatus = status } : r)
                .ToList();
        }

        return new PagedResult<LabOrderResponse>(responses, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<LabOrderBillResponse>> GetBillAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            return Result<LabOrderBillResponse>.Failure(LaboratoryErrorCodes.OrderNotFound, $"Lab order '{orderId}' was not found.");
        }

        var bill = order.InvoiceId is { } invoiceId ? await _billLookup.GetBillAsync(invoiceId, cancellationToken) : null;
        return bill is null
            ? Result<LabOrderBillResponse>.Failure(LaboratoryErrorCodes.BillNotFound, $"Lab order '{order.LabOrderNumber}' has no bill.")
            : Result<LabOrderBillResponse>.Success(bill);
    }

    public async Task<Result<IReadOnlyList<LabOrderResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var orders = await _repository.GetByPatientIdAsync(patientId, cancellationToken);
        return Result<IReadOnlyList<LabOrderResponse>>.Success(await ToOrderResponsesAsync(orders, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<LabOrderResponse>>> GetByAdmissionIdAsync(Guid admissionId, CancellationToken cancellationToken)
    {
        var orders = await _repository.GetByAdmissionIdAsync(admissionId, cancellationToken);
        return Result<IReadOnlyList<LabOrderResponse>>.Success(await ToOrderResponsesAsync(orders, cancellationToken));
    }

    public async Task<Result<LabDashboardSummaryResponse>> GetDashboardSummaryAsync(CancellationToken cancellationToken)
    {
        var summary = await _repository.GetDashboardCountsAsync(cancellationToken);
        return Result<LabDashboardSummaryResponse>.Success(summary);
    }

    public Task<Result<LabOrderResponse>> CollectSampleAsync(Guid itemId, CollectSampleRequest request, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.CollectSample(request.SampleType, request.Location, request.Quantity, request.Remarks, actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> RejectSampleAsync(Guid itemId, RejectSampleRequest request, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.RejectSample(request.Reason, request.Remarks, actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> RequestRecollectionAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.RequestRecollection(actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> ReceiveSampleAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.ReceiveSample(actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> StartProcessingAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.StartProcessing(actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> SaveResultDraftAsync(Guid itemId, SaveResultDraftRequest request, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.SaveResultDraft(
            request.Parameters.Select(p => new LabResultParameterSpec(p.ParameterName, p.ResultValue, p.Unit, p.ReferenceRange, p.Flag, p.Remarks)).ToList(),
            actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> SubmitForVerificationAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.SubmitForVerification(actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> VerifyAsync(Guid itemId, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.Verify(actorId), cancellationToken);

    public Task<Result<LabOrderResponse>> RejectForCorrectionAsync(Guid itemId, RejectForCorrectionRequest request, Guid? actorId, CancellationToken cancellationToken)
        => MutateItemAsync(itemId, item => item.RejectForCorrection(request.Reason, actorId), cancellationToken);

    public async Task<Result<LabOrderResponse>> SaveOrderResultsAsync(Guid orderId, SaveOrderResultsRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.OrderNotFound, $"Lab order '{orderId}' was not found.");
        }

        // Every item is checked to be on this order before anything is touched, so a stray id
        // never leaves the order half-changed in memory.
        foreach (var entry in request.Items)
        {
            if (order.Items.All(i => i.Id != entry.ItemId))
            {
                return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.ItemNotFound, $"Lab order item '{entry.ItemId}' is not on lab order '{orderId}'.");
            }
        }

        try
        {
            foreach (var entry in request.Items)
            {
                var item = order.Items.First(i => i.Id == entry.ItemId);
                item.EnterResults(
                    entry.Parameters.Select(p => new LabResultParameterSpec(p.ParameterName, p.ResultValue, p.Unit, p.ReferenceRange, p.Flag, p.Remarks)).ToList(),
                    entry.SampleType,
                    actorId);
            }

            // ADR-270: the lab report's Report Generation Time.
            order.RecordResultsSaved(actorId);
        }
        catch (InvalidOperationException ex)
        {
            // Nothing is saved: the request's DbContext is thrown away with its unsaved changes.
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.InvalidStatusTransition, ex.Message);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    public async Task<Result<LabOrderResponse>> GenerateReportAsync(Guid orderId, Guid? actorId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.OrderNotFound, $"Lab order '{orderId}' was not found.");
        }

        // Pre-checked here (not just via the domain guard) so the specific error code can be
        // returned — same split as Invoice.Void/InvoiceService.VoidAsync.
        if (order.Items.Count == 0 || !order.Items.All(i => i.Status == LabOrderItemStatus.Verified))
        {
            return Result<LabOrderResponse>.Failure(
                LaboratoryErrorCodes.NotAllItemsVerified,
                "Every item on this order must be Verified before a report can be generated.");
        }

        order.GenerateReport(actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    public async Task<Result<LabOrderResponse>> ReleaseReportAsync(Guid orderId, Guid? actorId, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.OrderNotFound, $"Lab order '{orderId}' was not found.");
        }

        if (order.ReportGeneratedAt is null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.ReportNotGenerated, "The report must be generated before it can be released.");
        }

        if (order.ReportReleasedAt is not null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.AlreadyReleased, "This order's report has already been released.");
        }

        order.ReleaseReport(actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    /// <summary>Shared shape for every per-item mutator: load the owning order (full graph),
    /// find the item, apply the mutation, translate an InvalidOperationException (an illegal
    /// status transition) into a proper Result.Failure, save, and return the whole parent
    /// LabOrderResponse — never just the item — so the frontend always gets a consistent,
    /// fully up-to-date order view after any single-item action. Mirrors InvoiceService.
    /// RecordPaymentAsync/VoidAsync's own try/catch shape around Invoice's guard exceptions.</summary>
    private async Task<Result<LabOrderResponse>> MutateItemAsync(Guid itemId, Action<LabOrderItem> mutate, CancellationToken cancellationToken)
    {
        var order = await _repository.GetByItemIdAsync(itemId, cancellationToken);
        var item = order?.Items.FirstOrDefault(i => i.Id == itemId);
        if (order is null || item is null)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.ItemNotFound, $"Lab order item '{itemId}' was not found.");
        }

        try
        {
            mutate(item);
        }
        catch (InvalidOperationException ex)
        {
            return Result<LabOrderResponse>.Failure(LaboratoryErrorCodes.InvalidStatusTransition, ex.Message);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<LabOrderResponse>.Success(await ToOrderResponseAsync(order, cancellationToken));
    }

    /// <summary>LabOrderMappingExtensions.ToResponse is a plain synchronous mapper — it can't
    /// resolve each item's ServiceType (Laboratory/Radiology), which lives on Masters'
    /// DiagnosticService, not on LabOrderItem itself. This wraps that mapper and patches every
    /// item's ServiceType in afterward via one GetByIdAsync lookup per item — the same N+1-per-
    /// row pattern already accepted elsewhere in this codebase (see
    /// HMS.Modules.IPD.Application.AdmissionService.BuildResponseAsync). Every LabOrderItem
    /// always carries a real ServiceId (package lines are expanded into one item per resolved
    /// service before LabOrder.Create is ever called — see CreateFromInvoiceAsync/
    /// CreateFromAdmissionAsync above), so there's no PackageId special case to resolve
    /// ServiceType a different way.</summary>
    private async Task<LabOrderResponse> ToOrderResponseAsync(LabOrder order, CancellationToken cancellationToken)
    {
        var response = order.ToResponse();

        var items = new List<LabOrderItemResponse>(response.Items.Count);
        foreach (var item in response.Items)
        {
            var serviceResult = await _diagnosticServiceService.GetByIdAsync(item.ServiceId, cancellationToken);
            items.Add(item with { ServiceType = serviceResult is { IsSuccess: true } ? serviceResult.Value!.ServiceType : null });
        }

        return response with { Items = items };
    }

    private async Task<IReadOnlyList<LabOrderResponse>> ToOrderResponsesAsync(IReadOnlyList<LabOrder> orders, CancellationToken cancellationToken)
    {
        var responses = new List<LabOrderResponse>(orders.Count);
        foreach (var order in orders)
        {
            responses.Add(await ToOrderResponseAsync(order, cancellationToken));
        }

        return responses;
    }
}
