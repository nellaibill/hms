using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Application.Mapping;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Identity.Contracts;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// Public (not internal): InvoicesController — which ASP.NET Core requires to be a public
/// class with a public constructor for controller discovery/DI activation — takes this as
/// a constructor dependency; a public constructor cannot have an internal parameter type
/// (CS0051).
/// </summary>
public interface IInvoiceService
{
    /// <summary>For server-side callers (IPD final bill, Pharmacy dispense), which never send a
    /// discount. A line Discount here would be treated like any non-Super Admin's: saved as a
    /// discount request, not applied.</summary>
    Task<Result<InvoiceResponse>> CreateAsync(CreateInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Counter billing — knows who is billing, because a line Discount (ADR-109) is
    /// applied straight away for a Super Admin and saved as a discount request for anyone else,
    /// in which case the bill is saved unpaid and can't take a payment until it is decided.</summary>
    Task<Result<InvoiceResponse>> CreateAsync(CreateInvoiceRequest request, BillingActor actor, CancellationToken cancellationToken);

    Task<Result<InvoiceResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<InvoiceResponse>> GetPagedAsync(InvoiceListQuery query, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<InvoiceResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>The latest <paramref name="count"/> invoices (any patient), each composed with
    /// its patient/visit context — backs the Patient Billing page's "Recent Patient Bills"
    /// table. See RecentPatientBillResponse for what's included and how missing patient/visit
    /// data is handled. With <paramref name="category"/>, only that Accounts and Finance
    /// category's bills (ADR-134).</summary>
    Task<Result<IReadOnlyList<RecentPatientBillResponse>>> GetRecentAsync(int count, AccountCategory? category, CancellationToken cancellationToken);

    /// <summary>As above, held to one consultant's lines when <paramref name="consultantId"/> is
    /// set (a consultant's own login, ADR-148): only bills with a line billed to them, with the
    /// discount and net amount of those lines alone.</summary>
    Task<Result<IReadOnlyList<RecentPatientBillResponse>>> GetRecentAsync(int count, AccountCategory? category, string? consultantId, CancellationToken cancellationToken);

    Task<Result<InvoiceResponse>> RecordPaymentAsync(Guid invoiceId, Guid itemId, RecordPaymentRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>ADR-257: pays one line of an IPD final bill, in full, from an IP advance — by the
    /// advance's own mode and linked to it, so collections count that money once, on the day the
    /// advance was taken. The same checks as <see cref="RecordPaymentAsync"/>. Not an endpoint:
    /// only IPD calls it.</summary>
    Task<Result<InvoiceResponse>> PayLineFromAdvanceAsync(Guid invoiceId, Guid itemId, AdvancePaymentRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Collects everything still owed on a bill in one go — the counter's Collect
    /// Payment for a bill saved unpaid, e.g. once its discount request is decided (ADR-109).</summary>
    Task<Result<InvoiceResponse>> PayAsync(Guid invoiceId, PayInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<InvoiceResponse>> VoidAsync(Guid id, VoidInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Edits a saved bill (ADR-193) — see <see cref="UpdateInvoiceRequest"/> for what can
    /// change and when. The bill keeps its number; every edit is written to the Activity Log, and
    /// the bill's lab order follows it.</summary>
    Task<Result<InvoiceResponse>> UpdateAsync(Guid id, UpdateInvoiceRequest request, BillingActor actor, CancellationToken cancellationToken);

    /// <summary>Whether the bill can be edited now, and how far (ADR-193). An Admin or a Super
    /// Admin can edit any day's bill (ADR-223, ADR-228), and a completed scan on the bill stops
    /// everyone but them (ADR-212).</summary>
    Task<Result<InvoiceEditStatusResponse>> GetEditStatusAsync(Guid id, bool isAdminOrSuperAdmin, CancellationToken cancellationToken);

    /// <summary>The Procedures List — every BillingType.Procedure invoice line item, paged/
    /// filtered, with PaymentStatus doubling as this line's status column (there's no
    /// dedicated procedure-order entity to base a richer status on — see
    /// ProcedureListItem's own doc comment).</summary>
    Task<PagedResult<ProcedureListItem>> GetProcedureLineItemsAsync(ProcedureListQuery query, CancellationToken cancellationToken);

    /// <summary>The Radiology page's list (ADR-210): every billed scan (BillingType.Radiology
    /// line), latest first, narrowed by search, scan category and consultant, each with its
    /// patient's details and where its bill stands.</summary>
    Task<PagedResult<RadiologyListItem>> GetRadiologyLineItemsAsync(RadiologyListQuery query, CancellationToken cancellationToken);

    /// <summary>ADR-211: marks one scan done (its label printed) — the scan room's "Complete
    /// scan". Only a Radiology line, only once it's paid and its bill isn't cancelled, and only
    /// once. Returns the scan as the Radiology list shows it, with its completion time.</summary>
    Task<Result<RadiologyListItem>> CompleteScanAsync(Guid invoiceId, Guid lineItemId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Money received in a period (ADR-125): every payment taken in
    /// [<paramref name="query"/>.From, .To), oldest first, with its bill line and the visit's
    /// encounter type. Payments on voided bills are left out. With
    /// <paramref name="scopedConsultantId"/> (a consultant's own login), only payments for that
    /// consultant's lines. Fails with BILLING.INVALID_DATE_RANGE when either end is missing,
    /// To isn't after From, or the period is longer than 366 days.</summary>
    Task<Result<IReadOnlyList<CollectionPaymentResponse>>> GetCollectionsAsync(CollectionListQuery query, Guid? scopedConsultantId, CancellationToken cancellationToken);

    /// <summary>Billed revenue (non-voided invoices, net of line discounts) per month for the
    /// last <paramref name="months"/> months, plus this month's revenue by billing type — the
    /// Executive Dashboard's finance charts (DASH-01).</summary>
    Task<BillingDashboardSummaryResponse> GetDashboardSummaryAsync(int months, CancellationToken cancellationToken);

    /// <summary>As above, counting only lines billed to <paramref name="consultantId"/> when it
    /// is set (a consultant's own login, ADR-148).</summary>
    Task<BillingDashboardSummaryResponse> GetDashboardSummaryAsync(int months, string? consultantId, CancellationToken cancellationToken);

    /// <summary>ADR-270: the lab report time of each of these bills (when results were last saved
    /// on its lab order), for the Lab OP Report. Bills with none are left out. Best-effort: if
    /// the Laboratory module can't be asked, none.</summary>
    Task<IReadOnlyList<InvoiceLabReportTimeResponse>> GetLabReportTimesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken);
}

internal partial class InvoiceService : IInvoiceService
{
    private readonly IInvoiceRepository _repository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IInvoiceDiscountRequestRepository _discountRequestRepository;
    private readonly IInvoiceRevertRequestRepository _revertRequestRepository;
    private readonly IInvoiceNumberGenerator _numberGenerator;
    private readonly IPatientService _patientService;
    private readonly IPatientVisitService _patientVisitService;
    private readonly ILabOrderService _labOrderService;
    private readonly IDiagnosticTestService _diagnosticTestService;
    private readonly IDiagnosticServiceService _diagnosticServiceService;
    private readonly IDiagnosticPackageService _diagnosticPackageService;
    private readonly IConsultantService _consultantService;
    private readonly IDepartmentService _departmentService;
    private readonly IConsultationTypeService _consultationTypeService;
    private readonly IActivityLogService _activityLog;
    private readonly IBillingSettingsService _billingSettings;
    private readonly IUserNameLookup _userNames;
    private readonly ILogger<InvoiceService> _logger;
    private readonly TimeProvider _clock;
    private readonly IIpAdvanceReceipts? _ipAdvances;

    /// <summary>Shared with InvoiceDiscountService.</summary>
    internal const string DiscountsDisabledMessage = "Discounts are switched off for this hospital.";

    public InvoiceService(
        IInvoiceRepository repository,
        IPaymentRepository paymentRepository,
        IInvoiceDiscountRequestRepository discountRequestRepository,
        IInvoiceRevertRequestRepository revertRequestRepository,
        IInvoiceNumberGenerator numberGenerator,
        IPatientService patientService,
        IPatientVisitService patientVisitService,
        ILabOrderService labOrderService,
        IDiagnosticTestService diagnosticTestService,
        IDiagnosticServiceService diagnosticServiceService,
        IDiagnosticPackageService diagnosticPackageService,
        IConsultantService consultantService,
        IDepartmentService departmentService,
        IConsultationTypeService consultationTypeService,
        IActivityLogService activityLog,
        IBillingSettingsService billingSettings,
        IUserNameLookup userNames,
        ILogger<InvoiceService> logger,
        TimeProvider? clock = null,
        IIpAdvanceReceipts? ipAdvances = null)
    {
        _repository = repository;
        _paymentRepository = paymentRepository;
        _discountRequestRepository = discountRequestRepository;
        _revertRequestRepository = revertRequestRepository;
        _numberGenerator = numberGenerator;
        _patientService = patientService;
        _patientVisitService = patientVisitService;
        _labOrderService = labOrderService;
        _diagnosticTestService = diagnosticTestService;
        _diagnosticServiceService = diagnosticServiceService;
        _diagnosticPackageService = diagnosticPackageService;
        _consultantService = consultantService;
        _departmentService = departmentService;
        _consultationTypeService = consultationTypeService;
        _activityLog = activityLog;
        _billingSettings = billingSettings;
        _userNames = userNames;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _ipAdvances = ipAdvances;
    }

    /// <summary>"Created invoice INV-2026-000288 for Ramesh Anandh (P-2026-040148) — ₹1,300.00, paid"
    /// — who it's for, what it came to and whether it was paid at the counter.</summary>
    internal static string DescribeCreated(Invoice invoice)
    {
        var paid = invoice.PaymentStatus == PaymentStatus.Paid ? ", paid" : string.Empty;
        return $"Created invoice {invoice.InvoiceNumber} for {invoice.PatientName} ({invoice.PatientUhid}) — {ActivityLogMoney.Format(invoice.NetAmount)}{paid}";
    }

    // Best-effort audit write (never throws - see IActivityLogService); runs only after the
    // billing change itself has been committed.
    private Task LogAsync(string action, Invoice invoice, string description, object? oldValues, object? newValues, Guid? actorId, CancellationToken cancellationToken)
        => _activityLog.LogAsync(new ActivityLogRequest
        {
            Action = action,
            Module = ActivityLogModules.Billing,
            EntityType = "Invoice",
            EntityId = invoice.Id.ToString(),
            EntityReference = invoice.InvoiceNumber,
            Description = description,
            OldValues = oldValues,
            NewValues = newValues,
            UserId = actorId,
        }, cancellationToken);

    /// <summary>
    /// A Consultation line's ServiceId is its Masters ConsultationType id. When the line's
    /// consultant has a hospital charge of their own for that type (ADR-201), or else the type
    /// has a fixed master fee, the line must be billed at exactly that fee — the UI locks the
    /// field to it, so any other price means the client sent a stale or wrong value. This is the
    /// server-side backstop for regression report BIL-01, where a prefill race sent ₹0 and the
    /// consultation was saved (and marked Paid) for free. With neither ("Amount to be filled"),
    /// and for ServiceIds that aren't a known type id, the price is left to the client, as before.
    /// </summary>
    private async Task<Result> ValidateConsultationChargesAsync(IReadOnlyCollection<CreateInvoiceLineItemRequest> items, CancellationToken cancellationToken)
    {
        foreach (var item in items.Where(i => i.BillingType == BillingType.Consultation))
        {
            if (!Guid.TryParse(item.ServiceId, out var consultationTypeId))
            {
                continue;
            }

            var consultationType = await _consultationTypeService.GetByIdAsync(consultationTypeId, cancellationToken);
            var typeFee = consultationType is { IsSuccess: true } ? consultationType.Value!.Amount : null;
            var consultantFee = await ConsultantHospitalChargeAsync(item.ConsultantId, consultationTypeId, cancellationToken);
            if ((consultantFee ?? typeFee) is not decimal fee || item.UnitPrice == fee)
            {
                continue;
            }

            var typeName = consultationType is { IsSuccess: true } ? consultationType.Value!.Name : item.ServiceId;
            var whose = consultantFee is null ? "the fee" : "the consultant's own fee";
            return Result.Failure(
                BillingErrorCodes.ConsultationChargeMismatch,
                $"The consultation charge ({item.UnitPrice:C}) doesn't match {whose} for '{typeName}' ({fee:C}). Reload the bill and try again.");
        }

        return Result.Success();
    }

    /// <summary>ADR-201: the consultant's own hospital charge for a consultation type (Masters →
    /// Consultant → Consultation Types), or null when they have none, the id isn't a consultant,
    /// or the lookup fails — the type's fee then applies.</summary>
    private async Task<decimal?> ConsultantHospitalChargeAsync(string? consultantId, Guid consultationTypeId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(consultantId, out var id))
        {
            return null;
        }

        var consultant = await _consultantService.GetByIdAsync(id, cancellationToken);
        return consultant is { IsSuccess: true, Value: { } found }
            ? found.ConsultationTypeCharges.FirstOrDefault(c => c.ConsultationTypeId == consultationTypeId)?.HospitalCharge
            : null;
    }

    /// <summary>ADR-204: the bill's consultation lines as visit lines (one per consultant), for
    /// EnsureCounterConsultationsAsync. A line without a readable consultant or department can't
    /// go on a visit and is left out.</summary>
    private static List<VisitConsultationRequest> CounterConsultations(IEnumerable<CreateInvoiceLineItemRequest> items)
        => items
            .Where(i => i.BillingType == BillingType.Consultation)
            .Select(i => (Item: i, Consultant: Guid.TryParse(i.ConsultantId, out var consultantId) ? consultantId : (Guid?)null, Department: Guid.TryParse(i.DepartmentId, out var departmentId) ? departmentId : (Guid?)null))
            .Where(x => x.Consultant is not null && x.Department is not null)
            .DistinctBy(x => x.Consultant)
            .Select(x => new VisitConsultationRequest
            {
                DepartmentId = x.Department!.Value,
                ConsultantId = x.Consultant!.Value,
                ConsultationTypeId = Guid.TryParse(x.Item.ServiceId, out var typeId) ? typeId : null,
            })
            .ToList();

    /// <summary>
    /// A Consultation line's type must be one its consultant offers (Masters → Consultant Edit →
    /// Consultation Types) — the same rule the Registration, Add Visit and Billing pickers apply
    /// in the UI. Lines whose ConsultantId/ServiceId aren't ids, or whose consultant can't be
    /// found, are left alone, same as ValidateConsultationChargesAsync above.
    /// </summary>

    private async Task<Result> ValidateConsultationTypesOfferedAsync(IReadOnlyCollection<CreateInvoiceLineItemRequest> items, CancellationToken cancellationToken)
    {
        foreach (var item in items.Where(i => i.BillingType == BillingType.Consultation))
        {
            if (!Guid.TryParse(item.ServiceId, out var consultationTypeId) || !Guid.TryParse(item.ConsultantId, out var consultantId))
            {
                continue;
            }

            var consultant = await _consultantService.GetByIdAsync(consultantId, cancellationToken);
            if (!consultant.IsSuccess || consultant.Value!.ConsultationTypeCharges.Any(c => c.ConsultationTypeId == consultationTypeId))
            {
                continue;
            }

            var consultationType = await _consultationTypeService.GetByIdAsync(consultationTypeId, cancellationToken);
            var typeName = consultationType.IsSuccess ? consultationType.Value!.Name : item.ServiceId;
            return Result.Failure(
                BillingErrorCodes.ConsultationTypeNotOffered,
                $"{consultant.Value.Name} does not offer '{typeName}'. Pick one of the consultant's consultation types (Masters → Consultants).");
        }

        return Result.Success();
    }

    /// <summary>
    /// ADR-144: each bedside scan's add-on and the consultant's part of it, by position in
    /// <paramref name="items"/> (both null for every other line). The add-on is the amount the
    /// counter sent, or the service's bedside price when none was sent. It can't be below the
    /// hospital's share in Masters, and whatever is above that share is the consultant's. A line
    /// whose ServiceId isn't a DiagnosticService that can be found keeps the amount it was sent
    /// with and gets no consultant's part, the same leniency as ValidateConsultationChargesAsync.
    /// </summary>
    private async Task<Result<(decimal? Amount, decimal? DoctorCharge)[]>> ResolveBedsideChargesAsync(
        IReadOnlyList<CreateInvoiceLineItemRequest> items,
        CancellationToken cancellationToken)
    {
        var charges = new (decimal? Amount, decimal? DoctorCharge)[items.Count];
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item.BillingType != BillingType.Radiology || !item.IsBedside)
            {
                continue;
            }

            charges[index] = (item.BedsideAmount, null);
            if (!Guid.TryParse(item.ServiceId, out var serviceId)
                || await _diagnosticServiceService.GetByIdAsync(serviceId, cancellationToken) is not { IsSuccess: true, Value: { } service })
            {
                continue;
            }

            if (service.BedsidePrice is not decimal bedsidePrice)
            {
                return Result<(decimal? Amount, decimal? DoctorCharge)[]>.Failure(
                    BillingErrorCodes.BedsideNotOffered,
                    $"'{service.Name}' isn't done at the bedside. Untick Bedside and save again.");
            }

            var hospitalShare = BedsideShare.HospitalShare(bedsidePrice, service.BedsideDoctorCharge ?? 0m);
            var amount = item.BedsideAmount ?? bedsidePrice;
            if (BedsideShare.DoctorCharge(amount, hospitalShare) is not decimal doctorCharge)
            {
                return Result<(decimal? Amount, decimal? DoctorCharge)[]>.Failure(
                    BillingErrorCodes.BedsideAmountTooLow,
                    $"The bedside amount for '{service.Name}' ({ActivityLogMoney.Format(amount)}) can't be less than the hospital's share ({ActivityLogMoney.Format(hospitalShare)}).");
            }

            charges[index] = (amount, doctorCharge);
        }

        return Result<(decimal? Amount, decimal? DoctorCharge)[]>.Success(charges);
    }

    /// <summary>
    /// ADR-161: each procedure line's doctor's charge, by position in <paramref name="items"/>
    /// (null for every other line). A procedure whose Masters record takes a doctor's charge at
    /// billing must come with one (0 is allowed); any other line must come without one. A line
    /// whose ServiceId isn't a DiagnosticTest that can be found keeps what it was sent with, the
    /// same leniency as ResolveBedsideChargesAsync.
    /// </summary>
    private async Task<Result<decimal?[]>> ResolveDoctorChargesAsync(
        IReadOnlyList<CreateInvoiceLineItemRequest> items,
        CancellationToken cancellationToken)
    {
        var charges = new decimal?[items.Count];
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];

            // ADR-162: an "Others" item's doctor's charge is whatever was entered with it (the
            // validator has checked its shape); there is no Price List switch to check.
            if (item.CustomServiceName is not null)
            {
                charges[index] = item.DoctorCharge;
                continue;
            }

            if (item.BillingType != BillingType.Procedure)
            {
                if (item.DoctorCharge is not null)
                {
                    return Result<decimal?[]>.Failure(BillingErrorCodes.DoctorChargeNotTaken, "Only a procedure can have a doctor's charge.");
                }

                continue;
            }

            charges[index] = item.DoctorCharge;
            if (!Guid.TryParse(item.ServiceId, out var serviceId))
            {
                continue;
            }

            DiagnosticTestResponse? test;
            try
            {
                test = await _diagnosticTestService.GetByIdAsync(serviceId, cancellationToken) is { IsSuccess: true, Value: { } found } ? found : null;
            }
            catch (Exception ex)
            {
                // Best-effort, like the line's cost: a Masters lookup that fails never fails the bill.
                _logger.LogWarning(ex, "Billing: could not check whether procedure '{ServiceId}' takes a doctor's charge — kept as sent.", item.ServiceId);
                continue;
            }

            if (test is null)
            {
                continue;
            }

            if (test.DoctorChargeAtBilling && item.DoctorCharge is null)
            {
                return Result<decimal?[]>.Failure(
                    BillingErrorCodes.DoctorChargeRequired,
                    $"Enter the doctor's charge for '{test.Name}' (₹0 if the doctor takes no fee).");
            }

            if (!test.DoctorChargeAtBilling && item.DoctorCharge is not null)
            {
                return Result<decimal?[]>.Failure(
                    BillingErrorCodes.DoctorChargeNotTaken,
                    $"'{test.Name}' doesn't take a doctor's charge at billing any more. Reload the page and bill it again.");
            }
        }

        return Result<decimal?[]>.Success(charges);
    }

    /// <summary>
    /// ADR-153: each line's cost per unit (and a scan's doctor's share), by position in
    /// <paramref name="items"/>, from Masters as it is now, by <see cref="LineCostRules"/>. Stored
    /// on the line, so editing Masters later doesn't change the reports of bills already made. A
    /// line Masters has no cost for gets none (reports keep reading Masters for it). Best-effort:
    /// a Masters lookup that fails leaves the line without a stored cost and never fails the bill.
    /// </summary>
    private async Task<LineCost?[]> ResolveLineCostsAsync(
        IReadOnlyList<CreateInvoiceLineItemRequest> items,
        (decimal? Amount, decimal? DoctorCharge)[] bedsideCharges,
        decimal?[] doctorCharges,
        CancellationToken cancellationToken)
    {
        var costs = new LineCost?[items.Count];
        var consultants = new Dictionary<Guid, ConsultantResponse?>();
        var services = new Dictionary<Guid, DiagnosticServiceResponse?>();

        async Task<ConsultantResponse?> ConsultantAsync(Guid id)
        {
            if (!consultants.TryGetValue(id, out var consultant))
            {
                consultant = await _consultantService.GetByIdAsync(id, cancellationToken) is { IsSuccess: true, Value: { } found } ? found : null;
                consultants[id] = consultant;
            }

            return consultant;
        }

        async Task<DiagnosticServiceResponse?> ServiceAsync(Guid id)
        {
            if (!services.TryGetValue(id, out var service))
            {
                service = await _diagnosticServiceService.GetByIdAsync(id, cancellationToken) is { IsSuccess: true, Value: { } found } ? found : null;
                services[id] = service;
            }

            return service;
        }

        async Task<DiagnosticTestResponse?> TestAsync(Guid id)
            => await _diagnosticTestService.GetByIdAsync(id, cancellationToken) is { IsSuccess: true, Value: { } test } ? test : null;

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            try
            {
                Guid.TryParse(item.ServiceId, out var serviceId);
                costs[index] = item.BillingType switch
                {
                    // ADR-162: an "Others" item costs what was entered with it.
                    _ when item.CustomServiceName is not null
                        => LineCostRules.Others(item.BillingType, item.RunningCost, doctorCharges[index]),
                    BillingType.Consultation when Guid.TryParse(item.ConsultantId, out var consultantId) && serviceId != Guid.Empty
                        => LineCostRules.Consultation(await ConsultantAsync(consultantId), serviceId),
                    BillingType.Radiology when serviceId != Guid.Empty
                        => LineCostRules.Radiology(await ServiceAsync(serviceId), item.RateOptionId, item.IsBedside, bedsideCharges[index].DoctorCharge),
                    BillingType.Laboratory when item.PackageId is Guid packageId
                        => await LabPackageCostAsync(packageId, ServiceAsync, cancellationToken),
                    BillingType.Laboratory when serviceId != Guid.Empty
                        => LineCostRules.LabTest(await ServiceAsync(serviceId)),
                    BillingType.Procedure when serviceId != Guid.Empty
                        => LineCostRules.Procedure(await TestAsync(serviceId), doctorCharges[index]),
                    BillingType.Injection when serviceId != Guid.Empty
                        => LineCostRules.Injection(await TestAsync(serviceId)),
                    BillingType.File when serviceId != Guid.Empty
                        => LineCostRules.CostPrice((await TestAsync(serviceId))?.CostPrice),
                    _ => null,
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Billing: could not work out the cost of a {BillingType} line ('{ServiceId}') — saved without one; reports read Masters for it.", item.BillingType, item.ServiceId);
                costs[index] = null;
            }
        }

        return costs;
    }

    /// <summary>
    /// ADR-286: each lab line's fixed hospital share and the lab that gets the rest, by position in
    /// <paramref name="items"/>, from Masters as it is now (<see cref="LabShareRules"/>). Null for
    /// every other line and for a test or package with no percentage entered. Best-effort like
    /// <see cref="ResolveLineCostsAsync"/>: a failed lookup never fails the bill.
    /// </summary>
    private async Task<LabShare?[]> ResolveLabSharesAsync(IReadOnlyList<CreateInvoiceLineItemRequest> items, CancellationToken cancellationToken)
    {
        var shares = new LabShare?[items.Count];
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item.BillingType != BillingType.Laboratory)
            {
                continue;
            }

            try
            {
                if (item.PackageId is Guid packageId)
                {
                    shares[index] = await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken) is { IsSuccess: true, Value: { } package }
                        ? LabShareRules.LabPackage(package)
                        : null;
                }
                else if (Guid.TryParse(item.ServiceId, out var serviceId))
                {
                    shares[index] = await _diagnosticServiceService.GetByIdAsync(serviceId, cancellationToken) is { IsSuccess: true, Value: { } service }
                        ? LabShareRules.LabTest(service)
                        : null;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Billing: could not read the hospital's share of a lab line ('{ServiceId}', package '{PackageId}') — saved without one; the Lab Collection report reads Masters for it.", item.ServiceId, item.PackageId);
            }
        }

        return shares;
    }

    private async Task<LineCost?> LabPackageCostAsync(Guid packageId, Func<Guid, Task<DiagnosticServiceResponse?>> serviceAsync, CancellationToken cancellationToken)
    {
        if (await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken) is not { IsSuccess: true, Value: { } package })
        {
            return null;
        }

        var tests = new Dictionary<Guid, DiagnosticServiceResponse>();
        if (package.CostPrice <= 0)
        {
            foreach (var serviceId in package.Items.Select(i => i.ServiceId).Distinct())
            {
                if (await serviceAsync(serviceId) is { } test)
                {
                    tests[serviceId] = test;
                }
            }
        }

        return LineCostRules.LabPackage(package, tests);
    }

    /// <summary>
    /// Pays every unpaid line of <paramref name="invoice"/> from the tendered rows — staged on the
    /// tracked invoice and Payment repository, saved by the caller. Shared by CreateAsync's
    /// pay-at-creation and PayAsync, so both follow the same rules: the rows must cover what's
    /// owed, and once split only Cash may tender more than that.
    /// </summary>
    private async Task<Result> ApplyPaymentsAsync(Invoice invoice, IReadOnlyList<CreateInvoicePaymentRequest> payments, Guid? actorId, CancellationToken cancellationToken)
    {
        var unpaid = invoice.Items.Where(i => i.PaymentStatus != Contracts.PaymentStatus.Paid).ToList();
        var owed = unpaid.Sum(i => i.Total);
        var totalTendered = payments.Sum(p => p.Amount);

        if (totalTendered < owed)
        {
            return Result.Failure(
                BillingErrorCodes.PaymentAmountMismatch,
                $"The amount received ({totalTendered:C}) is less than the amount due ({owed:C}).");
        }

        // Cash is the only method that can realistically hand back change at the counter —
        // a Card/Upi/BankTransfer row can't be partially refunded on the spot, so those
        // rows must land within their actual share of the bill. E.g. a ₹700 bill paid as
        // ₹570 Upi + ₹200 Cash is fine (₹70 change comes back in cash); ₹700 Upi + ₹200 Cash
        // "just in case" isn't, since the Upi row alone already covers the whole bill with
        // nowhere for that excess to realistically come from. A single row may still
        // overtender regardless of method (this check only applies once split).
        if (payments.Count > 1)
        {
            var nonCashTendered = payments.Where(p => p.Method != PaymentMethod.Cash).Sum(p => p.Amount);
            if (nonCashTendered > owed)
            {
                return Result.Failure(
                    BillingErrorCodes.PaymentAmountMismatch,
                    $"Card, Upi, and BankTransfer amounts can't add up to more than the amount due ({owed:C}) — any extra should be paid in Cash so change can be given back.");
            }
        }

        // Waterfall: apply each row's tendered amount against line items in order. Payment
        // still records per line item (see Domain/Payment.cs), so a row here may end up
        // split across more than one item, and an item may end up covered by more than one
        // row. Non-Cash rows are consumed before Cash rows regardless of the order they
        // were entered in, so any leftover (change) always lands on Cash — the validation
        // above guarantees the non-Cash rows alone never exceed what's owed, so they're
        // always fully consumed by the time Cash rows are reached; only Cash can end up
        // with genuine, never-persisted leftover.
        var remaining = payments
            .OrderBy(p => p.Method == PaymentMethod.Cash)
            .Select(p => (p.Method, p.ReferenceNumber, Amount: p.Amount))
            .ToList();
        var payIndex = 0;
        foreach (var item in unpaid)
        {
            var itemOwed = item.Total;
            while (itemOwed > 0 && payIndex < remaining.Count)
            {
                var (method, referenceNumber, available) = remaining[payIndex];
                var applied = Math.Min(itemOwed, available);
                if (applied > 0)
                {
                    await _paymentRepository.AddAsync(Payment.Create(invoice.Id, item.Id, applied, method, referenceNumber, actorId), cancellationToken);
                    itemOwed -= applied;
                    remaining[payIndex] = (method, referenceNumber, available - applied);
                }
                if (remaining[payIndex].Amount <= 0)
                {
                    payIndex++;
                }
            }
            invoice.MarkItemPaid(item.Id, actorId);
        }

        return Result.Success();
    }

    /// <summary>
    /// ADR-103: an OP visit gets its OP No only once its consultation fee is paid. Runs after a
    /// save that may have paid a Consultation line on this invoice — a ₹0 Consultation line has
    /// nothing to pay, so it counts as paid. Asking again for a visit that already has its
    /// number changes nothing, which also means any later payment on the invoice retries one
    /// that failed. Best-effort like the lab-order hook in CreateAsync: the payment is already
    /// committed and must never fail because of this, so a failure is logged instead. Returns
    /// the visit's OP No (null if it has none: not an OP visit, fee not paid, or failed) and the
    /// OPD tokens of its paid consultations (ADR-199), given at the same moment.
    /// </summary>
    private async Task<(string? OpNumber, IReadOnlyList<OpdTokenResponse>? Tokens)> IssueOpNumberIfConsultationPaidAsync(Invoice invoice, Guid? actorId, CancellationToken cancellationToken)
    {
        // A bill with no registered visit carries the patient's own id as its VisitId (see
        // CreateInvoiceRequest.VisitId) — there's no visit to number.
        var paidConsultations = invoice.Items
            .Where(i => i.BillingType == BillingType.Consultation && (i.PaymentStatus == Contracts.PaymentStatus.Paid || i.Total == 0m))
            .ToList();
        if (invoice.VisitId == invoice.PatientId || paidConsultations.Count == 0)
        {
            return (null, null);
        }

        string? opNumber;
        try
        {
            var result = await _patientVisitService.AssignOpNumberAsync(invoice.PatientId, invoice.VisitId, actorId, cancellationToken);
            if (result is not { IsSuccess: true, Value: { } visit })
            {
                _logger.LogWarning(
                    "Patients: could not issue an OP No for visit '{VisitId}' after invoice '{InvoiceId}' paid its consultation — {ErrorCode}: {Error}",
                    invoice.VisitId, invoice.Id, result?.ErrorCode, result?.Error);
                return (null, null);
            }

            if (visit.VisitType != VisitType.OP)
            {
                return (null, null);
            }

            opNumber = visit.VisitNumber;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Patients: issuing an OP No for visit '{VisitId}' after invoice '{InvoiceId}' threw unexpectedly — the payment itself still succeeded.", invoice.VisitId, invoice.Id);
            return (null, null);
        }

        return (opNumber, await IssueTokensAsync(invoice, paidConsultations, actorId, cancellationToken));
    }

    /// <summary>
    /// ADR-199: each paid consultation's line on the visit gets its OPD token — the consultant
    /// billed (a paid line keeps it in BilledConsultantId, ADR-048) and the consultation type
    /// billed, which decides Regular or Priority. Best-effort, like the OP No above: the payment
    /// is committed and never fails because of a token, and a later payment or edit retries.
    /// </summary>
    private async Task<IReadOnlyList<OpdTokenResponse>?> IssueTokensAsync(Invoice invoice, IReadOnlyList<InvoiceLineItem> paidConsultations, Guid? actorId, CancellationToken cancellationToken)
    {
        var paid = paidConsultations
            .Select(i => (Consultant: Guid.TryParse(i.BilledConsultantId ?? i.ConsultantId, out var consultantId) ? consultantId : (Guid?)null,
                Type: Guid.TryParse(i.ServiceId, out var typeId) ? typeId : (Guid?)null))
            .Where(p => p.Consultant is not null)
            .Select(p => new PaidConsultation(p.Consultant!.Value, p.Type))
            .ToList();
        if (paid.Count == 0)
        {
            return null;
        }

        try
        {
            var result = await _patientVisitService.AssignOpTokensAsync(invoice.PatientId, invoice.VisitId, paid, actorId, cancellationToken);
            if (result is not { IsSuccess: true, Value: { } tokens })
            {
                _logger.LogWarning(
                    "Patients: could not issue OPD tokens for visit '{VisitId}' after invoice '{InvoiceId}' paid its consultation — {ErrorCode}: {Error}",
                    invoice.VisitId, invoice.Id, result?.ErrorCode, result?.Error);
                return null;
            }

            return tokens;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Patients: issuing OPD tokens for visit '{VisitId}' after invoice '{InvoiceId}' threw unexpectedly — the payment itself still succeeded.", invoice.VisitId, invoice.Id);
            return null;
        }
    }

    public Task<BillingDashboardSummaryResponse> GetDashboardSummaryAsync(int months, CancellationToken cancellationToken)
        => GetDashboardSummaryAsync(months, consultantId: null, cancellationToken);

    public async Task<BillingDashboardSummaryResponse> GetDashboardSummaryAsync(int months, string? consultantId, CancellationToken cancellationToken)
    {
        var utcNow = DateTime.UtcNow;
        var lines = await _repository.GetLineTotalsSinceAsync(MonthlySeries.StartUtc(months, utcNow), consultantId, cancellationToken);
        var currentMonthStart = MonthlySeries.StartUtc(1, utcNow);

        return new BillingDashboardSummaryResponse
        {
            MonthlyRevenue = MonthlySeries.Build(lines.Select(l => (l.CreatedAt, l.Total)), months, utcNow),
            CurrentMonthByType = lines
                .Where(l => l.CreatedAt >= currentMonthStart)
                .GroupBy(l => l.BillingType)
                .Select(g => new RevenueByBillingTypeResponse { BillingType = g.Key, Amount = g.Sum(l => l.Total) })
                .OrderByDescending(r => r.Amount)
                .ToList(),
        };
    }

    public Task<Result<InvoiceResponse>> CreateAsync(CreateInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken)
        => CreateAsync(request, new BillingActor(actorId, null, IsSuperAdmin: false), cancellationToken);

    public async Task<Result<InvoiceResponse>> CreateAsync(CreateInvoiceRequest request, BillingActor actor, CancellationToken cancellationToken)
    {
        var actorId = actor.UserId;

        if (request.Items.Count == 0)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.EmptyInvoice, "At least one billing item is required.");
        }

        if (!(await _patientService.GetByIdAsync(request.PatientId, cancellationToken)).IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.InvalidPatient, $"Patient '{request.PatientId}' was not found.");
        }

        // A bill made for a visit must be on one of this patient's own visits (ADR-117). A bill
        // with no registered visit carries the patient's own id instead (CreateInvoiceRequest.VisitId).
        VisitType? visitType = null;
        if (request.VisitId != request.PatientId)
        {
            if (await _patientVisitService.GetByIdAsync(request.PatientId, request.VisitId, cancellationToken) is not { IsSuccess: true, Value: { } visit })
            {
                return Result<InvoiceResponse>.Failure(
                    BillingErrorCodes.InvalidVisit,
                    $"Visit '{request.VisitId}' isn't one of this patient's visits. Reload the patient and choose the visit again.");
            }

            visitType = visit.VisitType;
        }

        var chargeCheck = await ValidateConsultationChargesAsync(request.Items, cancellationToken);
        if (!chargeCheck.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(chargeCheck.ErrorCode!, chargeCheck.Error!);
        }

        var offeredCheck = await ValidateConsultationTypesOfferedAsync(request.Items, cancellationToken);
        if (!offeredCheck.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(offeredCheck.ErrorCode!, offeredCheck.Error!);
        }

        var bedsideCharges = await ResolveBedsideChargesAsync(request.Items, cancellationToken);
        if (!bedsideCharges.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(bedsideCharges.ErrorCode!, bedsideCharges.Error!);
        }

        var doctorCharges = await ResolveDoctorChargesAsync(request.Items, cancellationToken);
        if (!doctorCharges.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(doctorCharges.ErrorCode!, doctorCharges.Error!);
        }

        // ADR-109: a line Discount is a discount request. Lines are always created at full price;
        // a Super Admin's discount is then applied straight away, anyone else's waits for its
        // approvers (ADR-111: the consultant for their fee, the Super Admin for the rest) — and
        // while it waits there is no settled amount to collect, so no payment is taken. Settings →
        // Billing Approvals (ADR-136) can switch discounts off, or apply everyone's at once.
        var hasDiscount = request.Items.Any(i => i.Discount > 0);
        var discountAppliesAtOnce = actor.DecidesDiscounts;
        if (hasDiscount)
        {
            var settings = await _billingSettings.GetAsync(cancellationToken);
            if (settings.DiscountsDisabled)
            {
                return Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountsDisabled, DiscountsDisabledMessage);
            }

            if (request.Items.Any(i => i.Discount > 0 && !InvoiceDiscountRules.IsDiscountable(i.BillingType)))
            {
                return Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountNotEligible, "Only OP charges (consultation, radiology, laboratory, procedure, injection, file) can be discounted.");
            }

            discountAppliesAtOnce = actor.DecidesDiscounts || !settings.DiscountsNeedApproval;
            if (!discountAppliesAtOnce && request.Payments is { Count: > 0 })
            {
                return Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountApprovalPending, "A discount needs approval first — send the bill for approval without collecting payment.");
            }
        }

        var lineCosts = await ResolveLineCostsAsync(request.Items, bedsideCharges.Value!, doctorCharges.Value!, cancellationToken);
        var labShares = await ResolveLabSharesAsync(request.Items, cancellationToken);

        // ADR-204: a consultation billed at the counter must be on a visit with its doctor, or its
        // paid fee gets no token, no OP No and no place in the doctor's OPD list. Patients adds
        // the doctor to the bill's visit when it is a current OP visit, or records today's OP
        // visit when there is none (or only an earlier day's). Done after every check above, so a
        // refused bill records nothing. Not for an IPD final bill, nor a non-OP visit.
        var billedVisitId = request.VisitId;
        var counterConsultations = CounterConsultations(request.Items);
        var isCounterBill = counterConsultations.Count > 0
            && visitType is null or VisitType.OP
            && !request.Items.Any(i => i.BillingType == BillingType.InpatientCharge);

        // ADR-229: a consultant's consultation is billed once per visit. Checked on the visit the
        // bill will be saved on — for a counter bill, the one EnsureCounterConsultationsAsync
        // picks below — and before it records anything. An Emergency visit is checked as it is;
        // IP bills aren't, since an admission can bill a consultant more than once.
        if (isCounterBill || visitType is VisitType.Emergency)
        {
            Guid? checkedVisitId = request.VisitId;
            if (isCounterBill)
            {
                var found = await _patientVisitService.FindCounterVisitAsync(
                    request.PatientId,
                    request.VisitId == request.PatientId ? null : request.VisitId,
                    counterConsultations,
                    cancellationToken);
                if (!found.IsSuccess)
                {
                    return Result<InvoiceResponse>.Failure(found.ErrorCode!, found.Error!);
                }

                checkedVisitId = found.Value;
            }

            var once = await EnsureConsultationsNotBilledAsync(request.PatientId, checkedVisitId, request.Items, exceptInvoiceId: null, consultantsToCheck: null, cancellationToken);
            if (!once.IsSuccess)
            {
                return Result<InvoiceResponse>.Failure(once.ErrorCode!, once.Error!);
            }
        }

        if (isCounterBill)
        {
            var ensured = await _patientVisitService.EnsureCounterConsultationsAsync(
                request.PatientId,
                request.VisitId == request.PatientId ? null : request.VisitId,
                counterConsultations,
                actorId,
                cancellationToken);
            if (!ensured.IsSuccess)
            {
                return Result<InvoiceResponse>.Failure(ensured.ErrorCode!, ensured.Error!);
            }

            billedVisitId = ensured.Value;
            visitType = VisitType.OP;
        }

        var invoiceNumber = await _numberGenerator.NextInvoiceNumberAsync(cancellationToken);

        var itemSpecs = request.Items
            .Select((i, index) => new InvoiceLineItemSpec(
                i.BillingType,
                i.DepartmentId,
                i.ConsultantId,
                i.ServiceId,
                i.PackageId,
                i.Quantity,
                i.UnitPrice,
                Discount: 0m,
                DiscountApproved: false,
                DiscountApprovedBy: null,
                RateOptionId: i.RateOptionId,
                RateOptionName: i.RateOptionName,
                IsBedside: i.IsBedside,
                BedsideAmount: bedsideCharges.Value![index].Amount,
                BedsideDoctorCharge: bedsideCharges.Value![index].DoctorCharge,
                UnitCost: lineCosts[index]?.UnitCost,
                UnitDoctorShare: lineCosts[index]?.UnitDoctorShare,
                DoctorCharge: doctorCharges.Value![index],
                CustomServiceName: i.CustomServiceName,
                HospitalSharePercent: labShares[index]?.HospitalSharePercent,
                OutsideLabId: labShares[index]?.OutsideLabId))
            .ToList();

        var invoice = Invoice.Create(
            invoiceNumber,
            request.PatientId,
            billedVisitId,
            request.PatientName,
            request.PatientUhid,
            itemSpecs,
            actorId,
            AccountCategoryRules.EncounterTypeFor(visitType, itemSpecs.Select(spec => spec.BillingType)));

        await _repository.AddAsync(invoice, cancellationToken);

        InvoiceDiscountRequest? discountRequest = null;
        if (hasDiscount)
        {
            // Invoice.Create keeps the request's line order, so lines pair up by position.
            var discountedLines = invoice.Items
                .Zip(request.Items, (line, requested) => (Line: line, requested.Discount))
                .Where(x => x.Discount > 0)
                .ToList();
            discountRequest = InvoiceDiscountRequest.Create(invoice, discountedLines, request.DiscountType, request.DiscountValue, request.DiscountReason!, actor.UserName, actorId);
            if (discountAppliesAtOnce)
            {
                // Recorded as approved by whoever added it — the Super Admin, or anyone while
                // discount approval is switched off (ADR-136).
                invoice.ApplyDiscount(discountRequest.LineDiscounts(), actor.UserName, actorId);
                discountRequest.ApproveAll(actorId, actor.UserName);
                InvoiceDiscountRules.SettleInvoice(invoice, discountRequest, actorId);
            }
            else
            {
                invoice.MarkDiscountPending(actorId);
            }

            await _discountRequestRepository.AddAsync(discountRequest, cancellationToken);
        }

        // Optional pay-in-full-at-creation: mark every line item Paid and record Payment rows
        // in the same save as the invoice itself, so there's no window where the invoice
        // exists with some lines paid and others not from a partial failure. An empty list is
        // the counter collecting a bill that comes to ₹0 (a free consultation, a Super Admin's
        // 100% discount): every line is marked Paid with no Payment row, as PayAsync does, and
        // ApplyPaymentsAsync refuses it if anything is owed. A discount still waiting for
        // approval leaves the bill unpaid, so an empty list changes nothing there.
        if (request.Payments is { } payments && (payments.Count > 0 || invoice.DiscountStatus != InvoiceDiscountRequestStatus.Pending))
        {
            var paid = await ApplyPaymentsAsync(invoice, payments, actorId, cancellationToken);
            if (!paid.IsSuccess)
            {
                return Result<InvoiceResponse>.Failure(paid.ErrorCode!, paid.Error!);
            }
        }

        await _repository.SaveChangesAsync(cancellationToken);

        await LogAsync(ActivityLogActions.Create, invoice, DescribeCreated(invoice), null, invoice.ToResponse(), actorId, cancellationToken);
        if (discountRequest is not null)
        {
            var verb = discountRequest.Status == InvoiceDiscountRequestStatus.Approved ? "Applied" : "Requested";
            await LogAsync(ActivityLogActions.Update, invoice, $"{verb} a discount of {ActivityLogMoney.Format(discountRequest.TotalDiscount)} on invoice {invoice.InvoiceNumber}: {discountRequest.Reason}", null, discountRequest.ToResponse(), actorId, cancellationToken);
        }

        var (opNumber, tokens) = await IssueOpNumberIfConsultationPaidAsync(invoice, actorId, cancellationToken);

        // Best-effort, not part of this invoice's atomic commit — mirrors ADR-028's Pharmacy
        // dispense billing precedent (stock/ledger commits first, billing is attempted only
        // after and never rolled back on failure). Here it's inverted: the invoice is already
        // the thing that's committed, and raising the corresponding lab order is the
        // best-effort follow-on. A Laboratory-module failure (unreachable, a genuine
        // exception, or a Result.Failure) must never fail Reception's billing/payment flow —
        // the invoice itself always still succeeds; lab/radiology staff have no path to act on
        // an un-raised order today (no manual "create lab order" screen, by design, see
        // HMS.Modules.Laboratory's own doc comments), so this is logged as a warning for
        // operational visibility rather than silently swallowed. Only Laboratory lines raise
        // it (ADR-216): radiology scans are worked on the Radiology page straight from the bill
        // line (ADR-210, ADR-211), so they stay off the Laboratory Workflow.
        if (invoice.Items.Any(RaisesLabOrder))
        {
            try
            {
                string? source = null;
                var visitResult = await _patientVisitService.GetByIdAsync(request.PatientId, invoice.VisitId, cancellationToken);
                if (visitResult.IsSuccess)
                {
                    source = visitResult.Value!.VisitType.ToString();
                }

                var lines = LabOrderLines(invoice);

                if (lines.Count > 0)
                {
                    var labOrderResult = await _labOrderService.CreateFromInvoiceAsync(
                        new CreateLabOrderFromInvoiceRequest
                        {
                            InvoiceId = invoice.Id,
                            PatientId = invoice.PatientId,
                            PatientName = invoice.PatientName,
                            PatientUhid = invoice.PatientUhid,
                            VisitId = invoice.VisitId,
                            Source = source,
                            Lines = lines,
                        },
                        actorId,
                        cancellationToken);

                    if (!labOrderResult.IsSuccess)
                    {
                        _logger.LogWarning(
                            "Laboratory: could not raise a lab order for invoice '{InvoiceId}' — {ErrorCode}: {Error}",
                            invoice.Id, labOrderResult.ErrorCode, labOrderResult.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Laboratory: raising a lab order for invoice '{InvoiceId}' threw unexpectedly — the invoice itself still succeeded.", invoice.Id);
            }
        }

        return Result<InvoiceResponse>.Success(invoice.ToResponse() with { OpNumber = opNumber, Tokens = tokens, BilledByName = await BilledByNameAsync(invoice, cancellationToken) });
    }

    /// <summary>ADR-216: only a Laboratory line goes on the bill's lab order. A Radiology line
    /// is a scan, done and labelled on the Radiology page from the bill line itself.</summary>
    private static bool RaisesLabOrder(InvoiceLineItem line) => line.BillingType == BillingType.Laboratory;

    /// <summary>The bill's Laboratory lines as lab order lines — what the lab order raised from
    /// it (CreateAsync) or kept in step with it (UpdateAsync) should hold.</summary>
    private static List<CreateLabOrderLineRequest> LabOrderLines(Invoice invoice)
        => invoice.Items
            .Where(RaisesLabOrder)
            .Select(i =>
            {
                Guid.TryParse(i.ServiceId, out var serviceId);
                Guid.TryParse(i.DepartmentId, out var departmentId);
                // ConsultantId is cleared once the line is paid (and the invoice is paid
                // in this same request), so fall back to BilledConsultantId — otherwise
                // every lab order raised from a paid invoice loses its consultant.
                Guid.TryParse(i.ConsultantId ?? i.BilledConsultantId, out var consultantId);

                return new CreateLabOrderLineRequest
                {
                    InvoiceLineItemId = i.Id,
                    ServiceId = i.PackageId is null && serviceId != Guid.Empty ? serviceId : null,
                    PackageId = i.PackageId,
                    DepartmentId = departmentId != Guid.Empty ? departmentId : null,
                    ConsultantId = consultantId != Guid.Empty ? consultantId : null,
                };
            })
            .Where(l => l.ServiceId is not null || l.PackageId is not null)
            .ToList();

    public async Task<Result<InvoiceResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(id, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{id}' was not found.");
        }

        var withTokens = await WithOpdTokensAsync([invoice.ToResponse()], cancellationToken);
        return Result<InvoiceResponse>.Success(withTokens[0] with { BilledByName = await BilledByNameAsync(invoice, cancellationToken) });
    }

    /// <summary>
    /// ADR-264: the name of whoever made the bill. Best-effort: a failed lookup leaves the name
    /// out rather than failing a bill already saved, or its read.
    /// </summary>
    private async Task<string?> BilledByNameAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.CreatedBy is not { } makerId)
        {
            return null;
        }

        try
        {
            var names = await _userNames.GetNamesAsync([makerId], cancellationToken);
            return names.TryGetValue(makerId, out var name) && name.Length > 0 ? name : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Identity: reading the name of who made invoice '{InvoiceId}' failed — the bill is shown without it.", invoice.Id);
            return null;
        }
    }

    /// <summary>
    /// ADR-200: each Consultation line gets its OPD token (ADR-199) from the visit's line for the
    /// consultant billed — one lookup for the whole page, like the encounter types below. A bill
    /// with no registered visit (VisitId = PatientId) or no consultation is skipped. Best-effort:
    /// a failed lookup leaves the tokens out rather than failing the read.
    /// </summary>
    private async Task<IReadOnlyList<InvoiceResponse>> WithOpdTokensAsync(IReadOnlyList<InvoiceResponse> invoices, CancellationToken cancellationToken)
    {
        var visitIds = invoices
            .Where(i => i.VisitId != i.PatientId && i.Items.Any(item => item.BillingType == BillingType.Consultation))
            .Select(i => i.VisitId)
            .Distinct()
            .ToList();
        if (visitIds.Count == 0)
        {
            return invoices;
        }

        IReadOnlyDictionary<Guid, IReadOnlyList<OpdTokenResponse>> tokensByVisit;
        try
        {
            tokensByVisit = await _patientVisitService.GetOpdTokensAsync(visitIds, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Patients: reading the OPD tokens of {Count} visits for a page of bills failed — the bills are shown without tokens.", visitIds.Count);
            return invoices;
        }

        if (tokensByVisit is null || tokensByVisit.Count == 0)
        {
            return invoices;
        }

        return invoices
            .Select(invoice => tokensByVisit.TryGetValue(invoice.VisitId, out var tokens)
                ? invoice with { Items = invoice.Items.Select(item => WithOpdToken(item, tokens)).ToList() }
                : invoice)
            .ToList();
    }

    private static InvoiceLineItemResponse WithOpdToken(InvoiceLineItemResponse item, IReadOnlyList<OpdTokenResponse> tokens)
    {
        if (item.BillingType != BillingType.Consultation || !Guid.TryParse(item.BilledConsultantId ?? item.ConsultantId, out var consultantId))
        {
            return item;
        }

        var token = tokens.FirstOrDefault(t => t.ConsultantId == consultantId);
        return token is null ? item : item with { TokenLabel = token.TokenLabel, TokenQueue = token.TokenQueue };
    }

    public async Task<PagedResult<InvoiceResponse>> GetPagedAsync(InvoiceListQuery query, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _repository.GetPagedAsync(query, cancellationToken);

        // The bill's saved encounter type (ADR-134) first. A bill saved without one falls back to
        // its visit's type — one lookup for the whole page (ADR-121), not one per bill.
        var unknownVisitIds = items.Where(i => i.EncounterType is null).Select(i => i.VisitId).Distinct().ToList();
        var visitTypes = unknownVisitIds.Count == 0
            ? new Dictionary<Guid, VisitType>()
            : await _patientVisitService.GetVisitTypesAsync(unknownVisitIds, cancellationToken);
        var responses = items
            .Select(i => i.ToResponse() with { EncounterType = i.EncounterType ?? (visitTypes.TryGetValue(i.VisitId, out var visitType) ? visitType : null) })
            .ToList();
        return new PagedResult<InvoiceResponse>(await WithOpdTokensAsync(responses, cancellationToken), query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<IReadOnlyList<InvoiceResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken)
    {
        if (!(await _patientService.GetByIdAsync(patientId, cancellationToken)).IsSuccess)
        {
            return Result<IReadOnlyList<InvoiceResponse>>.Failure(BillingErrorCodes.InvalidPatient, $"Patient '{patientId}' was not found.");
        }

        var invoices = await _repository.GetByPatientIdAsync(patientId, cancellationToken);
        return Result<IReadOnlyList<InvoiceResponse>>.Success(invoices.Select(i => i.ToResponse()).ToList());
    }

    public Task<Result<IReadOnlyList<RecentPatientBillResponse>>> GetRecentAsync(int count, AccountCategory? category, CancellationToken cancellationToken)
        => GetRecentAsync(count, category, consultantId: null, cancellationToken);

    public async Task<Result<IReadOnlyList<RecentPatientBillResponse>>> GetRecentAsync(int count, AccountCategory? category, string? consultantId, CancellationToken cancellationToken)
    {
        var boundedCount = Math.Clamp(count, 1, 50);
        var (invoices, _) = await _repository.GetPagedAsync(
            new InvoiceListQuery { Page = 1, PageSize = boundedCount, Sort = "-createdAt", Category = category, ConsultantId = consultantId },
            cancellationToken);

        // Each invoice's patient/visit context is fetched via the other module's public
        // service — the same in-process composition CreateAsync already uses for patient
        // validation — deduplicated by patient (several recent bills can share a patient).
        // Sequential, not parallel: IPatientService/IPatientVisitService share one scoped
        // PatientsDbContext per request, and EF Core's DbContext throws
        // InvalidOperationException ("a second operation was started...") if two queries run
        // concurrently against it — confirmed live when Task.WhenAll on both lookups was
        // tried first.
        var patientCache = new Dictionary<Guid, PatientResponse?>();
        var rows = new List<RecentPatientBillResponse>(invoices.Count);
        foreach (var invoice in invoices)
        {
            if (!patientCache.TryGetValue(invoice.PatientId, out var patient))
            {
                var patientResult = await _patientService.GetByIdAsync(invoice.PatientId, cancellationToken);
                patient = patientResult.IsSuccess ? patientResult.Value : null;
                patientCache[invoice.PatientId] = patient;
            }

            var visitResult = await _patientVisitService.GetByIdAsync(invoice.PatientId, invoice.VisitId, cancellationToken);
            var visit = visitResult.IsSuccess ? visitResult.Value : null;

            // A consultant's own login sees only their lines' discount and net amount (ADR-148).
            var amounts = consultantId is null ? invoice.ToResponse() : invoice.ToResponse().ForConsultant(consultantId);

            rows.Add(new RecentPatientBillResponse
            {
                InvoiceId = invoice.Id,
                InvoiceNumber = invoice.InvoiceNumber,
                PatientId = invoice.PatientId,
                PatientName = invoice.PatientName,
                PatientUhid = invoice.PatientUhid,
                Age = patient?.Age,
                Gender = patient?.Gender,
                ContactNumber = patient?.PrimaryPhone,
                RegistrationType = visit?.VisitType,
                Consultants = visit?.Consultations
                    .Select(c => new RecentBillConsultationResponse { DepartmentId = c.DepartmentId, ConsultantId = c.ConsultantId })
                    .ToList() ?? [],
                AppointmentDateTime = visit?.CreatedAt ?? invoice.CreatedAt,
                TotalDiscount = amounts.TotalDiscount,
                NetAmount = amounts.NetAmount,
                PaymentStatus = invoice.PaymentStatus,
                IsVoided = invoice.IsVoided,
                IsReverted = invoice.IsReverted,
                DiscountStatus = invoice.DiscountStatus,
            });
        }

        return Result<IReadOnlyList<RecentPatientBillResponse>>.Success(rows);
    }

    public Task<Result<InvoiceResponse>> RecordPaymentAsync(Guid invoiceId, Guid itemId, RecordPaymentRequest request, Guid? actorId, CancellationToken cancellationToken)
        => PayLineAsync(invoiceId, itemId, request.Method, null, actorId, cancellationToken);

    public Task<Result<InvoiceResponse>> PayLineFromAdvanceAsync(Guid invoiceId, Guid itemId, AdvancePaymentRequest request, Guid? actorId, CancellationToken cancellationToken)
        => PayLineAsync(invoiceId, itemId, request.Method, request, actorId, cancellationToken);

    private async Task<Result<InvoiceResponse>> PayLineAsync(Guid invoiceId, Guid itemId, PaymentMethod method, AdvancePaymentRequest? advance, Guid? actorId, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(invoiceId, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{invoiceId}' was not found.");
        }

        var item = invoice.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.LineItemNotFound, $"Line item '{itemId}' was not found on invoice '{invoiceId}'.");
        }

        if (invoice.IsVoided)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.InvoiceVoided, $"Invoice '{invoiceId}' has been voided and can no longer receive payments.");
        }

        if (item.PaymentStatus == Contracts.PaymentStatus.Paid)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.LineItemAlreadyPaid, $"Line item '{itemId}' is already paid.");
        }

        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountApprovalPending, DiscountPendingMessage);
        }

        if (await _revertRequestRepository.HasPendingAsync(invoice.Id, cancellationToken))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.RevertPending, RevertPendingMessage);
        }

        var before = invoice.ToResponse();

        var paidItem = invoice.MarkItemPaid(itemId, actorId);
        var reference = advance?.ReferenceNumber?.Trim();
        var payment = Payment.Create(invoice.Id, paidItem.Id, paidItem.Total, method, reference is { Length: > 100 } ? reference[..100] : reference, actorId, advance?.AdvanceId);

        await _paymentRepository.AddAsync(payment, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        var after = invoice.ToResponse();
        var summary = advance is null
            ? $"Recorded {method} payment of {ActivityLogMoney.Format(paidItem.Total)} on invoice {invoice.InvoiceNumber}"
            : $"Paid {ActivityLogMoney.Format(paidItem.Total)} on invoice {invoice.InvoiceNumber} from the IP advance ({method})";
        await LogAsync(ActivityLogActions.Payment, invoice, summary, before, after, actorId, cancellationToken);

        var (opNumber, tokens) = await IssueOpNumberIfConsultationPaidAsync(invoice, actorId, cancellationToken);

        return Result<InvoiceResponse>.Success(after with { OpNumber = opNumber, Tokens = tokens, BilledByName = await BilledByNameAsync(invoice, cancellationToken) });
    }

    private const string DiscountPendingMessage = "This bill has a discount waiting for approval — collect payment once every part of it is approved or rejected.";

    // ADR-118: money taken while a revert waits was dropped from every report once the revert was
    // approved, with no refund shown for it.
    private const string RevertPendingMessage = "This bill has a cancellation request waiting for Super Admin approval — no payment can be taken until it's approved or rejected.";

    public async Task<Result<InvoiceResponse>> PayAsync(Guid invoiceId, PayInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(invoiceId, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{invoiceId}' was not found.");
        }

        if (invoice.IsVoided)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.InvoiceVoided, $"Invoice {invoice.InvoiceNumber} has been voided and can no longer receive payments.");
        }

        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.DiscountApprovalPending, DiscountPendingMessage);
        }

        if (await _revertRequestRepository.HasPendingAsync(invoice.Id, cancellationToken))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.RevertPending, RevertPendingMessage);
        }

        var unpaid = invoice.Items.Where(i => i.PaymentStatus != Contracts.PaymentStatus.Paid).ToList();
        if (unpaid.Count == 0)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NothingToPay, $"Invoice {invoice.InvoiceNumber} is already fully paid.");
        }

        // A fully discounted bill owes nothing: an empty Payments list settles it (every line is
        // marked Paid with no Payment row, the same as a ₹0 line at creation).
        if (request.Payments.Count == 0 && unpaid.Sum(i => i.Total) > 0m)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.PaymentAmountMismatch, "Enter how the amount due was paid.");
        }

        var before = invoice.ToResponse();

        var paid = await ApplyPaymentsAsync(invoice, request.Payments, actorId, cancellationToken);
        if (!paid.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(paid.ErrorCode!, paid.Error!);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        var after = invoice.ToResponse();
        var methods = string.Join(" + ", request.Payments.Select(p => p.Method).Distinct());
        await LogAsync(ActivityLogActions.Payment, invoice, $"Collected {ActivityLogMoney.Format(unpaid.Sum(i => i.Total))} on invoice {invoice.InvoiceNumber}{(methods.Length > 0 ? $" ({methods})" : string.Empty)}", before, after, actorId, cancellationToken);

        var (opNumber, tokens) = await IssueOpNumberIfConsultationPaidAsync(invoice, actorId, cancellationToken);

        return Result<InvoiceResponse>.Success(after with { OpNumber = opNumber, Tokens = tokens, BilledByName = await BilledByNameAsync(invoice, cancellationToken) });
    }

    public async Task<Result<InvoiceResponse>> VoidAsync(Guid id, VoidInvoiceRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(id, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{id}' was not found.");
        }

        if (invoice.IsVoided)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.AlreadyVoided, "This invoice has already been voided.");
        }

        if (invoice.Items.Any(i => i.PaymentStatus == Contracts.PaymentStatus.Paid))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.HasPayments, "An invoice with a recorded payment cannot be voided. Record a refund or contact accounts first.");
        }

        var before = invoice.ToResponse();

        // A discount still waiting on this bill has nothing left to decide — cancel it in the
        // same save, so it drops out of the Super Admin's queue.
        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            var pending = (await _discountRequestRepository.GetByInvoiceIdAsync(invoice.Id, cancellationToken))
                .Where(r => r.Status == InvoiceDiscountRequestStatus.Pending);
            foreach (var discountRequest in pending)
            {
                discountRequest.Cancel(actorId, "Bill voided");
            }
        }

        invoice.Void(request.Reason, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        var after = invoice.ToResponse();
        await LogAsync(ActivityLogActions.Void, invoice, $"Voided invoice {invoice.InvoiceNumber}", before, after, actorId, cancellationToken);

        return Result<InvoiceResponse>.Success(after with { BilledByName = await BilledByNameAsync(invoice, cancellationToken) });
    }

    public async Task<PagedResult<ProcedureListItem>> GetProcedureLineItemsAsync(ProcedureListQuery query, CancellationToken cancellationToken)
    {
        var (rows, totalCount) = await _repository.GetProcedureLineItemsPagedAsync(query, cancellationToken);

        // ServiceId/ConsultantId/DepartmentId are typed as free-text on InvoiceLineItem (see
        // its own doc comment), but ServiceBillingCard.tsx's Procedure Billing form actually
        // populates ServiceId from Masters' DiagnosticTest catalog (useDiagnosticTestServices —
        // note this is DiagnosticTest, a separate Masters entity from DiagnosticService, which
        // only Radiology/Laboratory Billing use) and ConsultantId from Masters' Consultant — so
        // in practice these values are Guids, not display names. The ids themselves are returned
        // unchanged (callers that need the real id — deep-linking, filtering — must still get
        // it); ServiceName/ConsultantName/DepartmentName are resolved alongside them the same
        // N+1-per-row way OpdQueryService/AdmissionService already do at this data volume. A
        // value that isn't a parseable Guid (a genuinely free-text legacy row, if any exist)
        // resolves to itself, so the *Name field still has something sensible to show.
        var items = new List<ProcedureListItem>(rows.Count);
        foreach (var r in rows)
        {
            items.Add(new ProcedureListItem
            {
                InvoiceId = r.InvoiceId,
                InvoiceLineItemId = r.InvoiceLineItemId,
                PatientId = r.PatientId,
                PatientName = r.PatientName,
                PatientUhid = r.PatientUhid,
                ServiceId = r.ServiceId,
                ServiceName = r.CustomServiceName is { } custom ? $"Others - {custom}" : await ResolveServiceNameAsync(r.ServiceId, cancellationToken),
                ConsultantId = r.ConsultantId,
                ConsultantName = await ResolveConsultantNameAsync(r.ConsultantId, cancellationToken),
                DepartmentId = r.DepartmentId,
                DepartmentName = await ResolveProcedureDepartmentNameAsync(r.DepartmentId, r.ConsultantId, cancellationToken),
                CreatedAt = r.CreatedAt,
                PaymentStatus = r.PaymentStatus,
                Total = r.Total,
            });
        }

        return new PagedResult<ProcedureListItem>(items, query.Page, query.PageSize, totalCount);
    }

    /// <summary>Fewest digits a Radiology list search needs before it's also tried as a phone
    /// number: more than a UHID's number has (41032), so a UHID typed on its own doesn't also
    /// bring in everyone whose phone holds those digits.</summary>
    private const int MinPhoneSearchDigits = 6;

    public async Task<PagedResult<RadiologyListItem>> GetRadiologyLineItemsAsync(RadiologyListQuery query, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize is < 1 or > PagedRequest.MaxPageSize ? PagedRequest.DefaultPageSize : query.PageSize;

        // Every scan in Masters, inactive ones too (a scan billed before it was switched off is
        // still on its bill): names the lines and turns a category or a search into service ids.
        var scans = await GetAllRadiologyServicesAsync(cancellationToken);
        var scansById = new Dictionary<string, DiagnosticServiceResponse>(StringComparer.OrdinalIgnoreCase);
        foreach (var scan in scans) scansById[scan.Id.ToString()] = scan;

        IReadOnlyCollection<string>? categoryServiceIds = query.CategoryId is { } categoryId
            ? scans.Where(s => s.CategoryId == categoryId).Select(s => s.Id.ToString()).ToList()
            : null;

        var term = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        IReadOnlyCollection<string> searchServiceIds = [];
        IReadOnlyCollection<Guid> searchPatientIds = [];
        if (term is not null)
        {
            searchServiceIds = scans.Where(s => s.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(s => s.Id.ToString()).ToList();
            if (PhoneDigits(term) is { } phone)
            {
                var patients = await _patientService.GetPagedAsync(new PatientListQuery { Phone = phone, PageSize = PagedRequest.MaxPageSize }, cancellationToken);
                searchPatientIds = patients.Items.Select(p => p.Id).ToList();
            }
        }

        var consultantId = string.IsNullOrWhiteSpace(query.ConsultantId) ? null : query.ConsultantId.Trim();
        var (rows, totalCount) = await _repository.GetRadiologyLineItemsPagedAsync(
            new RadiologyLineFilter(page, pageSize, categoryServiceIds, consultantId, term, searchServiceIds, searchPatientIds),
            cancellationToken);

        var items = await ToRadiologyListItemsAsync(rows, scansById, cancellationToken);

        return new PagedResult<RadiologyListItem>(items, page, pageSize, totalCount);
    }

    /// <summary>The Radiology list's rows as the page shows them: each with its patient's
    /// details, the scan's name and category, the consultant's and department's names, and where
    /// its bill stands. A page holds 20 lines, often several for one patient or doctor, so each
    /// is read once.</summary>
    private async Task<List<RadiologyListItem>> ToRadiologyListItemsAsync(
        IReadOnlyList<RadiologyLineItemRow> rows,
        IReadOnlyDictionary<string, DiagnosticServiceResponse> scansById,
        CancellationToken cancellationToken)
    {
        var patientsById = new Dictionary<Guid, PatientResponse?>();
        var consultantNames = new Dictionary<string, string?>();
        var departmentNames = new Dictionary<(string?, string?), string?>();
        var packageNames = new Dictionary<Guid, string?>();

        var items = new List<RadiologyListItem>(rows.Count);
        foreach (var r in rows)
        {
            if (!patientsById.TryGetValue(r.PatientId, out var patient))
            {
                var patientResult = await _patientService.GetByIdAsync(r.PatientId, cancellationToken);
                patient = patientResult.IsSuccess ? patientResult.Value : null;
                patientsById[r.PatientId] = patient;
            }

            if (r.ConsultantId is { } lineConsultantId && !consultantNames.ContainsKey(lineConsultantId))
            {
                consultantNames[lineConsultantId] = await ResolveConsultantNameAsync(lineConsultantId, cancellationToken);
            }

            if (!departmentNames.ContainsKey((r.DepartmentId, r.ConsultantId)))
            {
                departmentNames[(r.DepartmentId, r.ConsultantId)] = await ResolveProcedureDepartmentNameAsync(r.DepartmentId, r.ConsultantId, cancellationToken);
            }

            string? packageName = null;
            if (r.PackageId is { } packageId)
            {
                if (!packageNames.TryGetValue(packageId, out packageName))
                {
                    var package = await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken);
                    packageName = package.IsSuccess ? package.Value!.Name : null;
                    packageNames[packageId] = packageName;
                }
            }

            var scan = r.ServiceId is not null && scansById.TryGetValue(r.ServiceId, out var found) ? found : null;
            items.Add(new RadiologyListItem
            {
                InvoiceId = r.InvoiceId,
                InvoiceLineItemId = r.InvoiceLineItemId,
                InvoiceNumber = r.InvoiceNumber,
                VisitId = r.VisitId,
                PatientId = r.PatientId,
                PatientName = r.PatientName,
                PatientUhid = r.PatientUhid,
                PatientTitle = patient?.Title,
                PatientFirstName = patient?.FirstName,
                PatientLastName = patient?.LastName,
                PatientAge = patient?.Age,
                PatientGender = patient?.Gender,
                PatientPhone = patient?.PrimaryPhone,
                ServiceId = r.ServiceId,
                ServiceName = RadiologyScanLabel(r, scan?.Name, packageName),
                CategoryId = r.CustomServiceName is null ? scan?.CategoryId : null,
                ConsultantId = r.ConsultantId,
                ConsultantName = r.ConsultantId is null ? null : consultantNames[r.ConsultantId],
                DepartmentId = r.DepartmentId,
                DepartmentName = departmentNames[(r.DepartmentId, r.ConsultantId)],
                CreatedAt = r.CreatedAt,
                BillingStatus = RadiologyBillingStatusOf(r.PaymentStatus, r.IsVoided, r.DiscountStatus),
                ScanCompletedAt = r.ScanCompletedAt,
            });
        }

        return items;
    }

    public async Task<Result<RadiologyListItem>> CompleteScanAsync(Guid invoiceId, Guid lineItemId, Guid? actorId, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(invoiceId, cancellationToken);
        var line = invoice?.Items.FirstOrDefault(i => i.Id == lineItemId);
        if (invoice is null || line is null)
        {
            return Result<RadiologyListItem>.Failure(BillingErrorCodes.LineItemNotFound, "This scan was not found on the bill. Reload the list.");
        }

        if (line.BillingType != BillingType.Radiology)
        {
            return Result<RadiologyListItem>.Failure(BillingErrorCodes.NotAScan, "Only a scan (a Radiology line) can be marked done.");
        }

        if (invoice.IsVoided)
        {
            return Result<RadiologyListItem>.Failure(BillingErrorCodes.InvoiceVoided, "This scan's bill was cancelled, so the scan can't be marked done.");
        }

        if (line.PaymentStatus != PaymentStatus.Paid)
        {
            return Result<RadiologyListItem>.Failure(BillingErrorCodes.ScanNotPaid, "This scan isn't paid for yet. Collect the payment at the counter first.");
        }

        if (line.ScanCompletedAt is { } doneAt)
        {
            return Result<RadiologyListItem>.Failure(
                BillingErrorCodes.ScanAlreadyCompleted,
                $"This scan was already marked done at {CompletedScanLock.FormatIndiaTime(doneAt)}.");
        }

        line.CompleteScan(_clock.GetUtcNow().UtcDateTime, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        var row = new RadiologyLineItemRow(
            invoice.Id, line.Id, invoice.InvoiceNumber, invoice.PatientId, invoice.PatientName, invoice.PatientUhid,
            line.ServiceId, line.PackageId, line.CustomServiceName, line.RateOptionName, line.IsBedside,
            line.BilledConsultantId, line.DepartmentId, invoice.CreatedAt, line.PaymentStatus, invoice.IsVoided,
            invoice.DiscountStatus, line.ScanCompletedAt, invoice.VisitId);
        var scans = await GetAllRadiologyServicesAsync(cancellationToken);
        var scansById = new Dictionary<string, DiagnosticServiceResponse>(StringComparer.OrdinalIgnoreCase);
        foreach (var scan in scans) scansById[scan.Id.ToString()] = scan;
        var items = await ToRadiologyListItemsAsync([row], scansById, cancellationToken);
        return Result<RadiologyListItem>.Success(items[0]);
    }

    /// <summary>Where a scan's bill stands (ADR-210): a voided or reverted bill is Cancelled
    /// whatever was paid on it; a paid line is Paid; an unpaid one is OnHold while a discount on
    /// its bill waits for approval (it can't be paid until then, ADR-109), NotPaid otherwise.</summary>
    internal static RadiologyBillingStatus RadiologyBillingStatusOf(PaymentStatus paymentStatus, bool isVoided, InvoiceDiscountRequestStatus? discountStatus)
    {
        if (isVoided) return RadiologyBillingStatus.Cancelled;
        if (paymentStatus == PaymentStatus.Paid) return RadiologyBillingStatus.Paid;
        return discountStatus == InvoiceDiscountRequestStatus.Pending ? RadiologyBillingStatus.OnHold : RadiologyBillingStatus.NotPaid;
    }

    /// <summary>A scan line as the Radiology list names it — the way the bill does
    /// (describeBillingItem's withRateDetails): "Others - …" for a scan typed at the counter,
    /// else the package's or the Masters scan's name, followed by its rate option and "bedside"
    /// in brackets when it has them.</summary>
    internal static string? RadiologyScanLabel(RadiologyLineItemRow row, string? scanName, string? packageName)
    {
        if (row.CustomServiceName is { } custom) return $"Others - {custom}";
        var name = packageName ?? scanName ?? row.ServiceId;
        if (name is null) return null;
        var details = new[] { row.RateOptionName, row.IsBedside ? "bedside" : null }.Where(d => !string.IsNullOrWhiteSpace(d)).ToList();
        return details.Count > 0 ? $"{name} ({string.Join(", ", details)})" : name;
    }

    /// <summary>The digits of a search that reads as (part of) a phone number — digits, with any
    /// spaces, dashes or a leading +, at least <see cref="MinPhoneSearchDigits"/> of them — or
    /// null for any other search.</summary>
    internal static string? PhoneDigits(string term)
    {
        var digits = new string(term.Where(char.IsAsciiDigit).ToArray());
        var onlyPhoneCharacters = term.All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or '+');
        return onlyPhoneCharacters && digits.Length >= MinPhoneSearchDigits ? digits : null;
    }

    private async Task<IReadOnlyList<DiagnosticServiceResponse>> GetAllRadiologyServicesAsync(CancellationToken cancellationToken)
    {
        var all = new List<DiagnosticServiceResponse>();
        for (var page = 1; ; page++)
        {
            var result = await _diagnosticServiceService.GetPagedAsync(
                new DiagnosticServiceListQuery { ServiceType = DiagnosticTestServiceType.Radiology, Page = page, PageSize = PagedRequest.MaxPageSize },
                cancellationToken);
            all.AddRange(result.Items);
            if (result.Items.Count == 0 || page >= result.TotalPages) return all;
        }
    }

    /// <summary>Longest period one Collection Summary request may cover — a year, leap day included.</summary>
    private const int MaxCollectionRangeDays = 366;

    public async Task<Result<IReadOnlyList<CollectionPaymentResponse>>> GetCollectionsAsync(CollectionListQuery query, Guid? scopedConsultantId, CancellationToken cancellationToken)
    {
        if (query.From is not { } from || query.To is not { } to || to <= from || (to - from).TotalDays > MaxCollectionRangeDays)
        {
            return Result<IReadOnlyList<CollectionPaymentResponse>>.Failure(
                BillingErrorCodes.InvalidDateRange,
                $"Give a From and a To, with To after From and no more than {MaxCollectionRangeDays} days apart.");
        }

        var taken = await _repository.GetPaymentsTakenAsync(from.UtcDateTime, to.UtcDateTime, cancellationToken);

        var rows = new List<(Payment Payment, Invoice Invoice, InvoiceLineItem Line)>(taken.Count);
        foreach (var (payment, invoice) in taken)
        {
            // A lab test taken off a paid bill (ADR-224) keeps its payment on the day it was paid
            // and its refund on the day it was taken off, so the line is looked up removed or not.
            var line = invoice.FindLineIncludingRemoved(payment.InvoiceLineItemId);
            if (line is null) continue;
            // Same rule as the Procedures List: a consultant's own login sees only their lines.
            if (scopedConsultantId is { } consultantId && line.BilledConsultantId != consultantId.ToString()) continue;
            rows.Add((payment, invoice, line));
        }

        // Saved encounter type first (ADR-134), the visit's current type for bills saved without one.
        var unknownVisitIds = rows.Where(r => r.Invoice.EncounterType is null).Select(r => r.Invoice.VisitId).Distinct().ToList();
        var visitTypes = unknownVisitIds.Count == 0
            ? new Dictionary<Guid, VisitType>()
            : await _patientVisitService.GetVisitTypesAsync(unknownVisitIds, cancellationToken);

        var responses = rows
            .Select(r => new CollectionPaymentResponse
            {
                PaymentId = r.Payment.Id,
                PaidAt = r.Payment.CreatedAt,
                Amount = r.Payment.Amount,
                Method = r.Payment.Method,
                ReferenceNumber = r.Payment.ReferenceNumber,
                InvoiceId = r.Invoice.Id,
                InvoiceNumber = r.Invoice.InvoiceNumber,
                PatientId = r.Invoice.PatientId,
                PatientName = r.Invoice.PatientName,
                PatientUhid = r.Invoice.PatientUhid,
                EncounterType = r.Invoice.EncounterType ?? (visitTypes.TryGetValue(r.Invoice.VisitId, out var visitType) ? visitType : null),
                LineItem = r.Line.ToResponse(),
                Source = r.Payment.AdvanceId is null ? CollectionSource.Counter : CollectionSource.FromIpAdvance,
            })
            .ToList();

        // ADR-257: an IP advance is money taken on the day it's taken, so it's listed then, before
        // there's a bill; the final-bill lines it later pays are FromIpAdvance, not counted again.
        // It names no consultant, so a consultant's own login doesn't see it.
        if (_ipAdvances is not null && scopedConsultantId is null)
        {
            var advances = await _ipAdvances.GetTakenAsync(from.UtcDateTime, to.UtcDateTime, cancellationToken);
            responses.AddRange(advances.Select(ToCollection));
            responses = [.. responses.OrderBy(r => r.PaidAt)];
        }

        return Result<IReadOnlyList<CollectionPaymentResponse>>.Success(responses);
    }

    private static CollectionPaymentResponse ToCollection(IpAdvanceReceipt advance) => new()
    {
        PaymentId = advance.AdvanceId,
        PaidAt = advance.TakenAt,
        Amount = advance.Amount,
        Method = advance.Method,
        ReferenceNumber = advance.ReferenceNumber,
        InvoiceNumber = advance.AdmissionNumber,
        PatientId = advance.PatientId,
        PatientName = advance.PatientName,
        PatientUhid = advance.PatientUhid,
        EncounterType = VisitType.IP,
        LineItem = new InvoiceLineItemResponse
        {
            Id = advance.AdvanceId,
            BillingType = BillingType.InpatientCharge,
            ServiceId = "IP advance",
            Quantity = 1,
            UnitPrice = advance.Amount,
            Total = advance.Amount,
            PaymentStatus = Contracts.PaymentStatus.Paid,
        },
        Source = CollectionSource.IpAdvance,
    };

    private async Task<string?> ResolveServiceNameAsync(string? serviceId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(serviceId, out var id)) return serviceId;
        var service = await _diagnosticTestService.GetByIdAsync(id, cancellationToken);
        return service.Value?.Name ?? serviceId;
    }

    private async Task<string?> ResolveConsultantNameAsync(string? consultantId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(consultantId, out var id)) return consultantId;
        var consultant = await _consultantService.GetByIdAsync(id, cancellationToken);
        return consultant.Value?.Name ?? consultantId;
    }

    /// <summary>Procedure Billing rows don't capture a department (only Consultation rows do), so
    /// DepartmentId is normally empty here — fall back to the billed consultant's own department
    /// so the Procedures List's Department column isn't blank.</summary>
    private async Task<string?> ResolveProcedureDepartmentNameAsync(string? departmentId, string? consultantId, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(departmentId)) return await ResolveDepartmentNameAsync(departmentId, cancellationToken);
        if (!Guid.TryParse(consultantId, out var id)) return null;

        var consultant = await _consultantService.GetByIdAsync(id, cancellationToken);
        var consultantDepartmentId = consultant.Value?.DepartmentId;
        if (consultantDepartmentId is null) return null;

        var department = await _departmentService.GetByIdAsync(consultantDepartmentId.Value, cancellationToken);
        return department.Value?.Name;
    }

    private async Task<string?> ResolveDepartmentNameAsync(string? departmentId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(departmentId, out var id)) return departmentId;
        var department = await _departmentService.GetByIdAsync(id, cancellationToken);
        return department.Value?.Name ?? departmentId;
    }
}
