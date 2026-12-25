using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.IPD.Domain;
using HMS.Modules.Masters.Application;
using HMS.Modules.Patients.Application;
using HMS.Shared.Kernel;
using IpNumberTrigger = HMS.Modules.Patients.Contracts.IpNumberTrigger;
using PatientVisitType = HMS.Modules.Patients.Contracts.VisitType;

namespace HMS.Modules.IPD.Application;

/// <summary>
/// Public (not internal): AdmissionsController — which ASP.NET Core requires to be a public
/// class with a public constructor for controller discovery/DI activation — takes this as
/// a constructor dependency; a public constructor cannot have an internal parameter type
/// (CS0051).
/// </summary>
public interface IAdmissionService
{
    Task<Result<AdmissionResponse>> CreateAsync(CreateAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<AdmissionResponse>> UpdateAsync(Guid id, UpdateAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<AdmissionResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<AdmissionResponse>> GetPagedAsync(AdmissionListQuery query, CancellationToken cancellationToken);

    Task<Result<AdmissionResponse>> TransferBedAsync(Guid id, TransferBedRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<AdmissionResponse>> DischargeAsync(Guid id, DischargeAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<BedTransferHistoryResponse>>> GetTransferHistoryAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<AdmissionBedStayResponse>>> GetBedStayHistoryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Raises a Requested admission — no ward/bed chosen yet, so none of CreateAsync's
    /// Ward/Bed existence/availability checks apply here. Typically filed from OPD once a
    /// consultant decides a patient needs to be admitted; IPD later fulfils it via
    /// AssignBedAsync.</summary>
    Task<Result<AdmissionResponse>> RequestAdmissionAsync(RequestAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Fulfils a Requested admission by picking its ward/bed — the same Ward/Bed
    /// existence/availability checks and bed-occupied/bed-stay side effects CreateAsync already
    /// runs for a direct admission, just triggered here instead once IPD has a bed to offer.</summary>
    Task<Result<AdmissionResponse>> AssignBedAsync(Guid id, AssignBedRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Issues the linked visit's IP No with no advance paid — cashless insurance, a
    /// waived deposit (ADR-104). A supervisor action; the Patients module records it in the
    /// activity log. Fails if the admission has no linked visit.</summary>
    Task<Result<AdmissionResponse>> IssueIpNumberWithoutAdvanceAsync(Guid id, Guid? actorId, CancellationToken cancellationToken);
}

internal class AdmissionService : IAdmissionService
{
    private readonly IAdmissionRepository _repository;
    private readonly IWardRepository _wardRepository;
    private readonly IBedRepository _bedRepository;
    private readonly IBedTransferHistoryRepository _transferHistoryRepository;
    private readonly IAdmissionBedStayRepository _bedStayRepository;
    private readonly IAdmissionChargeRepository _chargeRepository;
    private readonly IAdmissionIdentifierGenerator _identifierGenerator;
    private readonly IPatientService _patientService;
    private readonly IPatientVisitService _patientVisitService;
    private readonly IDepartmentService _departmentService;
    private readonly IConsultantService _consultantService;

    public AdmissionService(
        IAdmissionRepository repository,
        IWardRepository wardRepository,
        IBedRepository bedRepository,
        IBedTransferHistoryRepository transferHistoryRepository,
        IAdmissionBedStayRepository bedStayRepository,
        IAdmissionChargeRepository chargeRepository,
        IAdmissionIdentifierGenerator identifierGenerator,
        IPatientService patientService,
        IPatientVisitService patientVisitService,
        IDepartmentService departmentService,
        IConsultantService consultantService)
    {
        _patientVisitService = patientVisitService;
        _repository = repository;
        _wardRepository = wardRepository;
        _bedRepository = bedRepository;
        _transferHistoryRepository = transferHistoryRepository;
        _bedStayRepository = bedStayRepository;
        _chargeRepository = chargeRepository;
        _identifierGenerator = identifierGenerator;
        _patientService = patientService;
        _departmentService = departmentService;
        _consultantService = consultantService;
    }

    public async Task<Result<AdmissionResponse>> CreateAsync(CreateAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var patientResult = await _patientService.GetByIdAsync(request.PatientId, cancellationToken);
        if (!patientResult.IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidPatient, $"Patient '{request.PatientId}' was not found.");
        }

        if (!(await _departmentService.GetByIdAsync(request.DepartmentId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidDepartment, $"Department '{request.DepartmentId}' was not found.");
        }

        if (!(await _consultantService.GetByIdAsync(request.ConsultantId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidConsultant, $"Consultant '{request.ConsultantId}' was not found.");
        }

        if (await _wardRepository.GetByIdAsync(request.WardId, cancellationToken) is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidWard, $"Ward '{request.WardId}' was not found.");
        }

        var bed = await _bedRepository.GetByIdAsync(request.BedId, cancellationToken);
        if (bed is null || bed.WardId != request.WardId)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidBed, $"Bed '{request.BedId}' was not found in ward '{request.WardId}'.");
        }

        if (bed.Status != BedStatus.Available)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.BedNotAvailable, $"Bed '{bed.BedNumber}' is not available.");
        }

        if (await _repository.GetActiveByPatientIdAsync(request.PatientId, cancellationToken) is not null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.PatientAlreadyAdmitted, "This patient already has an active admission.");
        }

        // ADR-104: the linked visit gets its IP No once an advance is paid on this admission, so
        // it must be a visit that has one to give — this patient's, not OP — and not one another
        // admission already claimed.
        if (request.VisitId is { } visitId)
        {
            var visit = await _patientVisitService.GetByIdAsync(request.PatientId, visitId, cancellationToken);
            if (!visit.IsSuccess || visit.Value!.VisitType == PatientVisitType.OP)
            {
                return Result<AdmissionResponse>.Failure(
                    IPDErrorCodes.InvalidVisit,
                    $"Visit '{visitId}' is not one of this patient's IP, Day Care, Observation or Emergency visits.");
            }

            if (await _repository.IsVisitLinkedAsync(visitId, cancellationToken))
            {
                return Result<AdmissionResponse>.Failure(IPDErrorCodes.VisitAlreadyAdmitted, "This visit already has an admission.");
            }
        }

        var admissionNumber = await _identifierGenerator.NextAdmissionNumberAsync(cancellationToken);
        var admissionDateTime = request.AdmissionDateTime ?? DateTime.UtcNow;

        var admission = Admission.Create(
            admissionNumber,
            request.PatientId,
            request.DepartmentId,
            request.ConsultantId,
            request.WardId,
            request.BedId,
            admissionDateTime,
            request.AdmissionType,
            request.ReasonForAdmission,
            actorId);

        if (request.VisitId is { } linkedVisitId)
        {
            admission.LinkVisit(linkedVisitId);
        }

        bed.SetStatus(BedStatus.Occupied, actorId);

        var bedStay = AdmissionBedStay.Create(admission.Id, bed.Id, admissionDateTime, bed.DailyCharge, actorId);
        await _bedStayRepository.AddAsync(bedStay, cancellationToken);

        await _repository.AddAsync(admission, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<Result<AdmissionResponse>> RequestAdmissionAsync(RequestAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var patientResult = await _patientService.GetByIdAsync(request.PatientId, cancellationToken);
        if (!patientResult.IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidPatient, $"Patient '{request.PatientId}' was not found.");
        }

        if (!(await _departmentService.GetByIdAsync(request.DepartmentId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidDepartment, $"Department '{request.DepartmentId}' was not found.");
        }

        if (!(await _consultantService.GetByIdAsync(request.ConsultantId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidConsultant, $"Consultant '{request.ConsultantId}' was not found.");
        }

        if (await _repository.GetActiveByPatientIdAsync(request.PatientId, cancellationToken) is not null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.PatientAlreadyAdmitted, "This patient already has an active admission.");
        }

        var admissionNumber = await _identifierGenerator.NextAdmissionNumberAsync(cancellationToken);
        var requestedDateTime = request.RequestedDateTime ?? DateTime.UtcNow;

        var admission = Admission.CreateRequest(
            admissionNumber,
            request.PatientId,
            request.DepartmentId,
            request.ConsultantId,
            requestedDateTime,
            request.AdmissionType,
            request.ReasonForAdmission,
            actorId);

        await _repository.AddAsync(admission, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<Result<AdmissionResponse>> AssignBedAsync(Guid id, AssignBedRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        if (admission.Status != AdmissionStatus.Requested)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.AdmissionNotRequested, "Only a Requested admission can be assigned a bed.");
        }

        if (await _wardRepository.GetByIdAsync(request.WardId, cancellationToken) is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidWard, $"Ward '{request.WardId}' was not found.");
        }

        var bed = await _bedRepository.GetByIdAsync(request.BedId, cancellationToken);
        if (bed is null || bed.WardId != request.WardId)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidBed, $"Bed '{request.BedId}' was not found in ward '{request.WardId}'.");
        }

        if (bed.Status != BedStatus.Available)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.BedNotAvailable, $"Bed '{bed.BedNumber}' is not available.");
        }

        var admissionDateTime = request.AdmissionDateTime ?? DateTime.UtcNow;

        bed.SetStatus(BedStatus.Occupied, actorId);

        var bedStay = AdmissionBedStay.Create(admission.Id, bed.Id, admissionDateTime, bed.DailyCharge, actorId);
        await _bedStayRepository.AddAsync(bedStay, cancellationToken);

        admission.AssignBed(request.WardId, request.BedId, admissionDateTime, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<Result<AdmissionResponse>> UpdateAsync(Guid id, UpdateAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        if (!(await _departmentService.GetByIdAsync(request.DepartmentId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidDepartment, $"Department '{request.DepartmentId}' was not found.");
        }

        if (!(await _consultantService.GetByIdAsync(request.ConsultantId, cancellationToken)).IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidConsultant, $"Consultant '{request.ConsultantId}' was not found.");
        }

        admission.Update(request.DepartmentId, request.ConsultantId, request.AdmissionType, request.ReasonForAdmission, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<Result<AdmissionResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        return admission is null
            ? Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.")
            : Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<PagedResult<AdmissionResponse>> GetPagedAsync(AdmissionListQuery query, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _repository.GetPagedAsync(query, cancellationToken);

        // MVP-scale N+1 lookups (one Patient/Consultant/Ward/Bed round-trip per row) to
        // denormalize display fields — acceptable at IPD's current admitted-patient volumes;
        // revisit with a bulk lookup if this list grows large enough to matter.
        var responses = new List<AdmissionResponse>(items.Count);
        foreach (var admission in items)
        {
            responses.Add(await BuildResponseAsync(admission, cancellationToken));
        }

        return new PagedResult<AdmissionResponse>(responses, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<AdmissionResponse>> TransferBedAsync(Guid id, TransferBedRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        if (admission.Status != AdmissionStatus.Admitted)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.AdmissionAlreadyDischarged, "Only an active admission can be transferred.");
        }

        if (await _wardRepository.GetByIdAsync(request.NewWardId, cancellationToken) is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidWard, $"Ward '{request.NewWardId}' was not found.");
        }

        var newBed = await _bedRepository.GetByIdAsync(request.NewBedId, cancellationToken);
        if (newBed is null || newBed.WardId != request.NewWardId)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidBed, $"Bed '{request.NewBedId}' was not found in ward '{request.NewWardId}'.");
        }

        if (newBed.Status != BedStatus.Available)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.BedNotAvailable, $"Bed '{newBed.BedNumber}' is not available.");
        }

        // An Admitted admission always has both set (Create/AssignBed both require them before
        // moving to Admitted) — the guard above already rejected any other status.
        var oldWardId = admission.WardId!.Value;
        var oldBedId = admission.BedId!.Value;

        var oldBed = await _bedRepository.GetByIdAsync(oldBedId, cancellationToken);
        oldBed?.SetStatus(BedStatus.Available, actorId);
        newBed.SetStatus(BedStatus.Occupied, actorId);

        admission.TransferBed(request.NewWardId, request.NewBedId, actorId);

        var history = BedTransferHistory.Create(
            admission.Id,
            oldWardId,
            oldBedId,
            request.NewWardId,
            request.NewBedId,
            request.TransferReason,
            actorId);
        await _transferHistoryRepository.AddAsync(history, cancellationToken);

        var transferDateTime = DateTime.UtcNow;
        var activeStay = await _bedStayRepository.GetActiveByAdmissionIdAsync(admission.Id, cancellationToken);
        activeStay?.Close(transferDateTime, actorId);

        var newStay = AdmissionBedStay.Create(admission.Id, newBed.Id, transferDateTime, newBed.DailyCharge, actorId);
        await _bedStayRepository.AddAsync(newStay, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    public async Task<Result<IReadOnlyList<BedTransferHistoryResponse>>> GetTransferHistoryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await _repository.GetByIdAsync(id, cancellationToken) is null)
        {
            return Result<IReadOnlyList<BedTransferHistoryResponse>>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        var history = await _transferHistoryRepository.GetByAdmissionIdAsync(id, cancellationToken);
        var responses = new List<BedTransferHistoryResponse>(history.Count);
        foreach (var entry in history)
        {
            var oldWard = await _wardRepository.GetByIdAsync(entry.OldWardId, cancellationToken);
            var oldBed = await _bedRepository.GetByIdAsync(entry.OldBedId, cancellationToken);
            var newWard = await _wardRepository.GetByIdAsync(entry.NewWardId, cancellationToken);
            var newBed = await _bedRepository.GetByIdAsync(entry.NewBedId, cancellationToken);

            responses.Add(new BedTransferHistoryResponse
            {
                Id = entry.Id,
                AdmissionId = entry.AdmissionId,
                OldWardId = entry.OldWardId,
                OldWardName = oldWard?.Name ?? string.Empty,
                OldBedId = entry.OldBedId,
                OldBedNumber = oldBed?.BedNumber ?? string.Empty,
                NewWardId = entry.NewWardId,
                NewWardName = newWard?.Name ?? string.Empty,
                NewBedId = entry.NewBedId,
                NewBedNumber = newBed?.BedNumber ?? string.Empty,
                TransferReason = entry.TransferReason,
                TransferredAt = entry.CreatedAt,
            });
        }

        return Result<IReadOnlyList<BedTransferHistoryResponse>>.Success(responses);
    }

    public async Task<Result<IReadOnlyList<AdmissionBedStayResponse>>> GetBedStayHistoryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await _repository.GetByIdAsync(id, cancellationToken) is null)
        {
            return Result<IReadOnlyList<AdmissionBedStayResponse>>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        var stays = await _bedStayRepository.GetByAdmissionIdAsync(id, cancellationToken);
        var responses = new List<AdmissionBedStayResponse>(stays.Count);
        foreach (var stay in stays)
        {
            var bed = await _bedRepository.GetByIdAsync(stay.BedId, cancellationToken);
            var ward = bed is null ? null : await _wardRepository.GetByIdAsync(bed.WardId, cancellationToken);

            responses.Add(new AdmissionBedStayResponse
            {
                Id = stay.Id,
                AdmissionId = stay.AdmissionId,
                BedId = stay.BedId,
                BedNumber = bed?.BedNumber ?? string.Empty,
                WardId = bed?.WardId ?? Guid.Empty,
                WardName = ward?.Name ?? string.Empty,
                FromDateTime = stay.FromDateTime,
                ToDateTime = stay.ToDateTime,
                DailyCharge = stay.DailyCharge,
            });
        }

        return Result<IReadOnlyList<AdmissionBedStayResponse>>.Success(responses);
    }

    public async Task<Result<AdmissionResponse>> DischargeAsync(Guid id, DischargeAdmissionRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        if (admission.Status != AdmissionStatus.Admitted)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.AdmissionAlreadyDischarged, "This admission has already been discharged.");
        }

        if (request.DischargeDateTime < admission.AdmissionDateTime)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.InvalidDischargeDate, "Discharge date/time cannot be before the admission date/time.");
        }

        // An Admitted admission always has a bed set (Create/AssignBed both require one before
        // moving to Admitted) — the guard above already rejected any other status.
        var bed = await _bedRepository.GetByIdAsync(admission.BedId!.Value, cancellationToken);
        bed?.SetStatus(BedStatus.Available, actorId);

        var activeStay = await _bedStayRepository.GetActiveByAdmissionIdAsync(admission.Id, cancellationToken);
        activeStay?.Close(request.DischargeDateTime, actorId);

        admission.Discharge(request.DischargeDateTime, request.DischargeType, request.FinalDiagnosis, request.DischargeNotes, request.FollowUpAdvice, actorId);

        await GenerateBedChargesAsync(admission.Id, request.DischargeDateTime, actorId, cancellationToken);

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    /// <summary>
    /// Highest Room Per Day: groups every AdmissionBedStay by calendar date, charges the
    /// highest DailyCharge occupied that day, and posts one BedCharge line item per date.
    /// </summary>
    private async Task GenerateBedChargesAsync(Guid admissionId, DateTime dischargeDateTime, Guid? actorId, CancellationToken cancellationToken)
    {
        var stays = await _bedStayRepository.GetByAdmissionIdAsync(admissionId, cancellationToken);

        var maxChargeByDate = new Dictionary<DateOnly, decimal>();
        foreach (var stay in stays)
        {
            var fromDate = DateOnly.FromDateTime(stay.FromDateTime);
            var toDate = DateOnly.FromDateTime(stay.ToDateTime ?? dischargeDateTime);

            for (var date = fromDate; date <= toDate; date = date.AddDays(1))
            {
                maxChargeByDate[date] = maxChargeByDate.TryGetValue(date, out var existing)
                    ? Math.Max(existing, stay.DailyCharge)
                    : stay.DailyCharge;
            }
        }

        foreach (var (date, amount) in maxChargeByDate.OrderBy(kv => kv.Key))
        {
            var charge = AdmissionCharge.Create(
                admissionId,
                ChargeType.BedCharge,
                amount,
                $"Bed charge - {date:yyyy-MM-dd} (Highest room tariff)",
                actorId);
            await _chargeRepository.AddAsync(charge, cancellationToken);
        }
    }

    public async Task<Result<AdmissionResponse>> IssueIpNumberWithoutAdvanceAsync(Guid id, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _repository.GetByIdAsync(id, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{id}' was not found.");
        }

        if (admission.VisitId is not { } visitId)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.NoLinkedVisit, "This admission isn't linked to a visit, so there is no IP No to issue.");
        }

        var assigned = await _patientVisitService.AssignIpNumberAsync(admission.PatientId, visitId, IpNumberTrigger.IssuedWithoutAdvance, actorId, cancellationToken);
        if (!assigned.IsSuccess)
        {
            return Result<AdmissionResponse>.Failure(IPDErrorCodes.IpNumberNotIssued, $"The IP No could not be issued: {assigned.Error}");
        }

        return Result<AdmissionResponse>.Success(await BuildResponseAsync(admission, cancellationToken));
    }

    private async Task<AdmissionResponse> BuildResponseAsync(Admission admission, CancellationToken cancellationToken)
    {
        var patientResult = await _patientService.GetByIdAsync(admission.PatientId, cancellationToken);
        var consultantResult = await _consultantService.GetByIdAsync(admission.ConsultantId, cancellationToken);
        var ward = admission.WardId.HasValue ? await _wardRepository.GetByIdAsync(admission.WardId.Value, cancellationToken) : null;
        var bed = admission.BedId.HasValue ? await _bedRepository.GetByIdAsync(admission.BedId.Value, cancellationToken) : null;
        var visitResult = admission.VisitId.HasValue
            ? await _patientVisitService.GetByIdAsync(admission.PatientId, admission.VisitId.Value, cancellationToken)
            : null;

        var patient = patientResult.Value;

        return new AdmissionResponse
        {
            Id = admission.Id,
            AdmissionNumber = admission.AdmissionNumber,
            PatientId = admission.PatientId,
            Uhid = patient?.Uhid ?? string.Empty,
            PatientName = patient is null ? string.Empty : $"{patient.FirstName} {patient.LastName}",
            Age = patient?.Age ?? 0,
            Gender = patient?.Gender.ToString() ?? string.Empty,
            PatientAddress = patient?.Address,
            DepartmentId = admission.DepartmentId,
            ConsultantId = admission.ConsultantId,
            ConsultantName = consultantResult.Value?.Name ?? string.Empty,
            WardId = admission.WardId,
            WardName = ward?.Name ?? string.Empty,
            BedId = admission.BedId,
            BedNumber = bed?.BedNumber ?? string.Empty,
            AdmissionDateTime = admission.AdmissionDateTime,
            AdmissionType = admission.AdmissionType,
            ReasonForAdmission = admission.ReasonForAdmission,
            Status = admission.Status,
            DischargeDateTime = admission.DischargeDateTime,
            DischargeType = admission.DischargeType,
            FinalDiagnosis = admission.FinalDiagnosis,
            DischargeNotes = admission.DischargeNotes,
            FollowUpAdvice = admission.FollowUpAdvice,
            FinalInvoiceId = admission.FinalInvoiceId,
            VisitId = admission.VisitId,
            IpNumber = visitResult is { IsSuccess: true, Value: { } visit } ? visit.VisitNumber : null,
            CreatedAt = admission.CreatedAt,
            UpdatedAt = admission.UpdatedAt,
        };
    }
}
