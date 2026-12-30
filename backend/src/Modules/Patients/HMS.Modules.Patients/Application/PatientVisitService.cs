using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Patients.Application.Abstractions;
using HMS.Modules.Patients.Application.Mapping;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Patients.Application;

/// <summary>
/// Orchestrates recording a patient visit (Registration Details). Department/Consultant/
/// AppointmentType/ConsultationType are cross-module references into HMS.Modules.Masters'
/// reference data — each is checked to actually exist before the visit is created, the same
/// pattern PatientService.ValidateAddressReferencesAsync already uses for State/District.
/// </summary>
internal class PatientVisitService : IPatientVisitService
{
    private readonly IPatientVisitRepository _repository;
    private readonly IPatientRepository _patientRepository;
    private readonly IPatientIdentifierGenerator _identifierGenerator;
    private readonly IDepartmentService _departmentService;
    private readonly IConsultantService _consultantService;
    private readonly IAppointmentTypeService _appointmentTypeService;
    private readonly IConsultationTypeService _consultationTypeService;
    private readonly IActivityLogService _activityLog;
    private readonly ILogger<PatientVisitService> _logger;

    public PatientVisitService(
        IPatientVisitRepository repository,
        IPatientRepository patientRepository,
        IPatientIdentifierGenerator identifierGenerator,
        IDepartmentService departmentService,
        IConsultantService consultantService,
        IAppointmentTypeService appointmentTypeService,
        IConsultationTypeService consultationTypeService,
        IActivityLogService activityLog,
        ILogger<PatientVisitService> logger)
    {
        _activityLog = activityLog;
        _repository = repository;
        _patientRepository = patientRepository;
        _identifierGenerator = identifierGenerator;
        _departmentService = departmentService;
        _consultantService = consultantService;
        _appointmentTypeService = appointmentTypeService;
        _consultationTypeService = consultationTypeService;
        _logger = logger;
    }

    public async Task<Result<PatientVisitResponse>> CreateAsync(Guid patientId, CreatePatientVisitRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        if (!await _patientRepository.ExistsAsync(patientId, cancellationToken))
        {
            return Result<PatientVisitResponse>.Failure(PatientErrorCodes.NotFound, $"Patient '{patientId}' was not found.");
        }

        // An imported patient's placeholder details (phone, address, emergency contact) must be
        // checked before their first visit. The front desk screen already asks for it
        // (VerifyPatientDialog); the API now holds the same line, so no caller can skip it
        // (ADR-148; the 25 Nov staging test added visits to unverified patients straight through).
        if (await _patientRepository.RequiresDataVerificationAsync(patientId, cancellationToken))
        {
            return Result<PatientVisitResponse>.Failure(
                PatientErrorCodes.DataVerificationRequired,
                "This patient was imported with placeholder details. Edit and save the patient's details first, then add the visit.");
        }

        if (request.AppointmentTypeId.HasValue)
        {
            var appointmentType = await _appointmentTypeService.GetByIdAsync(request.AppointmentTypeId.Value, cancellationToken);
            if (!appointmentType.IsSuccess)
            {
                return Result<PatientVisitResponse>.Failure(PatientErrorCodes.InvalidAppointmentType, $"Appointment type '{request.AppointmentTypeId}' was not found.");
            }
        }

        var consultationsCheck = await ValidateConsultationsAsync(request.Consultations, cancellationToken);
        if (!consultationsCheck.IsSuccess)
        {
            return Result<PatientVisitResponse>.Failure(consultationsCheck.ErrorCode!, consultationsCheck.Error!);
        }

        // Only an Emergency visit is numbered as it is recorded — its care and MLC paperwork can't
        // wait for a payment. An OP visit gets its OP No once its consultation fee is paid
        // (ADR-103, AssignOpNumberAsync), an IP/Day Care/Observation visit its IP No once the
        // advance on its admission is paid (ADR-104, AssignIpNumberAsync). The Emergency IP No is
        // drawn only now, after every check above has passed, so a rejected request doesn't burn
        // one. A failed save below still can — sequences are gap-tolerant by design, same as the UHID.
        var visitNumber = request.VisitType == VisitType.Emergency
            ? await _identifierGenerator.NextVisitNumberAsync(request.VisitType, cancellationToken)
            : null;

        var visit = PatientVisit.Create(patientId, request.VisitType, request.AppointmentTypeId, actorId, visitNumber);
        visit.SetEmergencyType(request.EmergencyType);
        visit.SetAdmissionDetails(
            request.AdmissionType,
            request.ArNumber,
            request.IsReferred,
            request.ReferredBy,
            request.ReferralName,
            request.ReferralMobile,
            request.Category);
        foreach (var line in request.Consultations)
        {
            visit.AddConsultation(PatientVisitConsultation.Create(visit.Id, line.DepartmentId, line.ConsultantId, line.ConsultationTypeId, line.AppointmentTime), actorId);
        }

        await _repository.AddAsync(visit, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Recorded visit {VisitId} ({VisitNumber}) for patient {PatientId} with {ConsultationCount} consultation(s)",
            visit.Id, visit.VisitNumber, patientId, visit.Consultations.Count);

        return Result<PatientVisitResponse>.Success(visit.ToResponse());
    }

    public async Task<Result<PatientVisitResponse>> GetByIdAsync(Guid patientId, Guid visitId, CancellationToken cancellationToken)
    {
        var visit = await _repository.GetByIdAsync(visitId, cancellationToken);
        if (visit is null || visit.PatientId != patientId)
        {
            return Result<PatientVisitResponse>.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{visitId}' was not found for this patient.");
        }

        return Result<PatientVisitResponse>.Success(visit.ToResponse());
    }

    public Task<Result<PatientVisitResponse>> AssignOpNumberAsync(Guid patientId, Guid visitId, Guid? actorId, CancellationToken cancellationToken)
        => AssignVisitNumberAsync(patientId, visitId, opSeries: true, "after its consultation fee was paid", actorId, cancellationToken);

    public Task<Result<PatientVisitResponse>> AssignIpNumberAsync(Guid patientId, Guid visitId, IpNumberTrigger trigger, Guid? actorId, CancellationToken cancellationToken)
        => AssignVisitNumberAsync(
            patientId,
            visitId,
            opSeries: false,
            trigger == IpNumberTrigger.AdvancePaid ? "after the advance on its admission was paid" : "without an advance",
            actorId,
            cancellationToken);

    /// <summary>Shared by AssignOpNumberAsync/AssignIpNumberAsync. Each only ever numbers its own
    /// series — a paid consultation never gives an IP visit its IP No, an advance never gives an
    /// OP visit its OP No — and only a visit that has none yet. The number is drawn while the
    /// visit's row is locked, so two payments for the same visit arriving together can't both
    /// use one up.</summary>
    private async Task<Result<PatientVisitResponse>> AssignVisitNumberAsync(Guid patientId, Guid visitId, bool opSeries, string reason, Guid? actorId, CancellationToken cancellationToken)
    {
        string? assigned = null;

        var visit = await _repository.LockAndUpdateAsync(
            visitId,
            async locked =>
            {
                if (locked.PatientId != patientId || (locked.VisitType == VisitType.OP) != opSeries || locked.VisitNumber is not null)
                {
                    return;
                }

                var visitNumber = await _identifierGenerator.NextVisitNumberAsync(locked.VisitType, cancellationToken);
                if (locked.AssignVisitNumber(visitNumber, actorId))
                {
                    assigned = visitNumber;
                }
            },
            cancellationToken);

        if (visit is null || visit.PatientId != patientId)
        {
            return Result<PatientVisitResponse>.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{visitId}' was not found for this patient.");
        }

        if (assigned is not null)
        {
            _logger.LogInformation("Assigned {VisitNumber} to visit {VisitId} for patient {PatientId} {Reason}", assigned, visitId, patientId, reason);

            // Best-effort audit write (never throws — see IActivityLogService); the number is
            // already saved.
            await _activityLog.LogAsync(new ActivityLogRequest
            {
                Action = ActivityLogActions.Update,
                Module = ActivityLogModules.Patients,
                EntityType = "PatientVisit",
                EntityId = visit.Id.ToString(),
                EntityReference = assigned,
                Description = $"Issued {(opSeries ? "OP No" : "IP No")} {assigned} {reason}",
                NewValues = new { VisitNumber = assigned },
                UserId = actorId,
            }, cancellationToken);
        }

        return Result<PatientVisitResponse>.Success(visit.ToResponse());
    }

    public async Task<Result<IReadOnlyList<OpdTokenResponse>>> AssignOpTokensAsync(
        Guid patientId,
        Guid visitId,
        IReadOnlyList<PaidConsultation> paidConsultations,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        if (paidConsultations.Count == 0)
        {
            return Result<IReadOnlyList<OpdTokenResponse>>.Success([]);
        }

        var queues = new Dictionary<Guid, OpdTokenQueue>();
        var matched = new List<OpdTokenResponse>();
        var issued = new List<OpdTokenResponse>();

        // Drawn while the visit's row is locked: two payments for the same visit arriving
        // together can't both give one line a token.
        var visit = await _repository.LockAndUpdateAsync(
            visitId,
            async locked =>
            {
                if (locked.PatientId != patientId || locked.VisitType != VisitType.OP)
                {
                    return;
                }

                foreach (var line in locked.Consultations.Where(c => c.Status != OpdConsultationStatus.Cancelled))
                {
                    var paid = paidConsultations.FirstOrDefault(p => p.ConsultantId == line.ConsultantId);
                    if (paid is null)
                    {
                        continue;
                    }

                    // The billed type decides the queue (the bill may say Priority where the
                    // registration said Regular); a bill line with no type falls back to the
                    // line's own. The token's day is the appointment's hospital day, so a visit
                    // booked for tomorrow joins tomorrow's queue.
                    var queue = await TokenQueueOfAsync(paid.ConsultationTypeId ?? line.ConsultationTypeId, queues, cancellationToken);
                    var date = HospitalTimeZone.DateAt(line.AppointmentTime);
                    if (!line.HasToken(date, queue))
                    {
                        var number = await _repository.NextTokenNumberAsync(date, line.ConsultantId, queue, cancellationToken);
                        line.AssignToken(date, queue, number);
                        issued.Add(ToToken(line));
                    }

                    matched.Add(ToToken(line));
                }
            },
            cancellationToken);

        if (visit is null || visit.PatientId != patientId)
        {
            return Result<IReadOnlyList<OpdTokenResponse>>.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{visitId}' was not found for this patient.");
        }

        foreach (var token in issued)
        {
            _logger.LogInformation("Issued OPD token {Token} for {Date} to visit {VisitId} (consultant {ConsultantId})", token.TokenLabel, token.TokenDate, visitId, token.ConsultantId);

            // Best-effort audit write (never throws — see IActivityLogService); the token is
            // already saved.
            await _activityLog.LogAsync(new ActivityLogRequest
            {
                Action = ActivityLogActions.Update,
                Module = ActivityLogModules.Patients,
                EntityType = "PatientVisit",
                EntityId = visit.Id.ToString(),
                EntityReference = visit.VisitNumber,
                Description = $"Issued OPD token {token.TokenLabel} for {token.TokenDate:dd MMM yyyy} after its consultation fee was paid",
                NewValues = token,
                UserId = actorId,
            }, cancellationToken);
        }

        return Result<IReadOnlyList<OpdTokenResponse>>.Success(matched);
    }

    public async Task<Result> MoveConsultationAsync(
        Guid patientId,
        Guid visitId,
        Guid fromConsultantId,
        Guid toConsultantId,
        Guid toDepartmentId,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        if (fromConsultantId == toConsultantId)
        {
            return Result.Success();
        }

        string? clearedToken = null;
        var moved = false;
        var visit = await _repository.LockAndUpdateAsync(
            visitId,
            locked =>
            {
                if (locked.PatientId != patientId
                    || locked.Consultations.Any(c => c.ConsultantId == toConsultantId && c.Status != OpdConsultationStatus.Cancelled))
                {
                    return Task.CompletedTask;
                }

                var line = locked.Consultations.FirstOrDefault(c => c.ConsultantId == fromConsultantId && c.CanChangeConsultant);
                if (line is not null)
                {
                    clearedToken = OpdTokenLabel.Format(line.TokenQueue, line.TokenNumber);
                    line.ChangeConsultant(toDepartmentId, toConsultantId);
                    moved = true;
                }

                return Task.CompletedTask;
            },
            cancellationToken);

        if (visit is null || visit.PatientId != patientId)
        {
            return Result.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{visitId}' was not found for this patient.");
        }

        if (moved)
        {
            var from = await _consultantService.GetByIdAsync(fromConsultantId, cancellationToken);
            var to = await _consultantService.GetByIdAsync(toConsultantId, cancellationToken);
            await _activityLog.LogAsync(new ActivityLogRequest
            {
                Action = ActivityLogActions.Update,
                Module = ActivityLogModules.Patients,
                EntityType = "PatientVisit",
                EntityId = visit.Id.ToString(),
                EntityReference = visit.VisitNumber,
                Description = $"Moved the consultation from {from.Value?.Name ?? "the old consultant"} to {to.Value?.Name ?? "the new consultant"} after the bill's consultant was changed"
                    + (clearedToken is null ? string.Empty : $"; token {clearedToken} given up"),
                NewValues = new { FromConsultantId = fromConsultantId, ToConsultantId = toConsultantId },
                UserId = actorId,
            }, cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>The token queue a consultation type joins (Masters' Token queue, ADR-199). No
    /// type, or one no longer found, is Regular.</summary>
    private async Task<OpdTokenQueue> TokenQueueOfAsync(Guid? consultationTypeId, Dictionary<Guid, OpdTokenQueue> cache, CancellationToken cancellationToken)
    {
        if (consultationTypeId is not { } typeId)
        {
            return OpdTokenQueue.Regular;
        }

        if (!cache.TryGetValue(typeId, out var queue))
        {
            var type = await _consultationTypeService.GetByIdAsync(typeId, cancellationToken);
            queue = type is { IsSuccess: true, Value.TokenQueue: Masters.Contracts.ConsultationTokenQueue.Priority }
                ? OpdTokenQueue.Priority
                : OpdTokenQueue.Regular;
            cache[typeId] = queue;
        }

        return queue;
    }

    private static OpdTokenResponse ToToken(PatientVisitConsultation line) => new()
    {
        ConsultationId = line.Id,
        ConsultantId = line.ConsultantId,
        TokenDate = line.TokenDate!.Value,
        TokenQueue = line.TokenQueue!.Value,
        TokenNumber = line.TokenNumber!.Value,
        TokenLabel = OpdTokenLabel.Format(line.TokenQueue.Value, line.TokenNumber.Value),
    };

    public async Task<Result<IReadOnlyList<PatientVisitResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var visits = await _repository.GetByPatientIdAsync(patientId, cancellationToken);
        return Result<IReadOnlyList<PatientVisitResponse>>.Success(visits.Select(v => v.ToResponse()).ToList());
    }

    public async Task<IReadOnlyList<MonthlyTotal>> GetMonthlyCountsAsync(VisitType visitType, int months, CancellationToken cancellationToken)
    {
        var utcNow = DateTime.UtcNow;
        var timestamps = await _repository.GetCreatedAtSinceAsync(visitType, MonthlySeries.StartUtc(months, utcNow), cancellationToken);
        return MonthlySeries.Build(timestamps.Select(t => (t, 1m)), months, utcNow);
    }

    public Task<IReadOnlyDictionary<Guid, VisitType>> GetVisitTypesAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken)
        => _repository.GetVisitTypesAsync(visitIds, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<OpdTokenResponse>>> GetOpdTokensAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken)
    {
        var lines = await _repository.GetTokenedConsultationsAsync(visitIds, cancellationToken);
        return lines
            .GroupBy(line => line.VisitId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<OpdTokenResponse>)group.Select(ToToken).ToList());
    }

    public async Task<PagedResult<PatientVisitResponse>> GetAllAsync(PatientVisitListQuery query, CancellationToken cancellationToken)
    {
        var (items, totalCount) = await _repository.GetPagedAsync(query, cancellationToken);
        var mapped = items.Select(v => v.ToResponse()).ToList();
        return new PagedResult<PatientVisitResponse>(mapped, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<Guid?>> FindCounterVisitAsync(
        Guid patientId,
        Guid? visitId,
        IReadOnlyList<VisitConsultationRequest> consultations,
        CancellationToken cancellationToken)
    {
        var found = await ResolveCounterVisitAsync(patientId, visitId, consultations, cancellationToken);
        return found.IsSuccess
            ? Result<Guid?>.Success(found.Value?.Id)
            : Result<Guid?>.Failure(found.ErrorCode!, found.Error!);
    }

    public async Task<Result<Guid>> EnsureCounterConsultationsAsync(
        Guid patientId,
        Guid? visitId,
        IReadOnlyList<VisitConsultationRequest> consultations,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        var wanted = consultations.DistinctBy(c => c.ConsultantId).ToList();
        var found = await ResolveCounterVisitAsync(patientId, visitId, wanted, cancellationToken);
        if (!found.IsSuccess)
        {
            return Result<Guid>.Failure(found.ErrorCode!, found.Error!);
        }

        if (found.Value is { } existing)
        {
            var id = existing.Id;
            var missing = existing.VisitType == VisitType.OP
                ? wanted.Where(c => !HasLiveLineFor(existing, c.ConsultantId)).ToList()
                : [];
            if (missing.Count == 0)
            {
                return Result<Guid>.Success(id);
            }

            var check = await ValidateConsultationsAsync(missing, cancellationToken);
            if (!check.IsSuccess)
            {
                return Result<Guid>.Failure(check.ErrorCode!, check.Error!);
            }

            // Today's visit: the doctor is seen from now. A visit booked for a later day: on
            // that day, so the token joins that day's queue (ADR-199).
            var today = HospitalTimeZone.Today;
            var bookedAhead = existing.Consultations
                .Where(c => c.Status != OpdConsultationStatus.Cancelled && HospitalTimeZone.DateAt(c.AppointmentTime) > today)
                .Select(c => (DateTime?)c.AppointmentTime)
                .Min();
            var appointment = bookedAhead ?? DateTime.UtcNow;
            var added = new List<Guid>();
            var visit = await _repository.LockAndUpdateAsync(
                id,
                locked =>
                {
                    foreach (var line in missing.Where(line => !HasLiveLineFor(locked, line.ConsultantId)))
                    {
                        locked.AddConsultation(PatientVisitConsultation.Create(locked.Id, line.DepartmentId, line.ConsultantId, line.ConsultationTypeId, appointment), actorId);
                        added.Add(line.ConsultantId);
                    }

                    return Task.CompletedTask;
                },
                cancellationToken);
            if (visit is null)
            {
                return Result<Guid>.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{id}' was not found for this patient.");
            }

            if (added.Count > 0)
            {
                await LogCounterConsultationsAsync(visit, added, recorded: false, actorId, cancellationToken);
            }

            return Result<Guid>.Success(id);
        }

        // No visit that takes the bill: the consultation is today's, so it gets today's visit,
        // recorded as Add Visit records one.
        var created = await CreateAsync(
            patientId,
            new CreatePatientVisitRequest { VisitType = VisitType.OP, Consultations = wanted.Select(c => c with { AppointmentTime = null }).ToList() },
            actorId,
            cancellationToken);
        if (!created.IsSuccess)
        {
            return Result<Guid>.Failure(created.ErrorCode!, created.Error!);
        }

        var newVisit = await _repository.GetByIdAsync(created.Value!.VisitId, cancellationToken);
        if (newVisit is not null)
        {
            await LogCounterConsultationsAsync(newVisit, wanted.Select(c => c.ConsultantId).ToList(), recorded: true, actorId, cancellationToken);
        }

        return Result<Guid>.Success(created.Value.VisitId);
    }

    /// <summary>
    /// The visit a counter bill's consultations go on (ADR-204), when it already exists — null
    /// when a new visit has to be recorded for them. Changes nothing. Shared by
    /// FindCounterVisitAsync and EnsureCounterConsultationsAsync, so Billing checks for an
    /// already-billed consultation (ADR-229) on the very visit the bill is then saved on.
    /// <list type="bullet">
    /// <item>The visit asked for, when it isn't OP (left as it is) or is current.</item>
    /// <item>Otherwise — no visit, or an earlier day's — today's OP visit that already has one
    /// of these doctors (ADR-229): a billing screen opened before Add Visit, or before another
    /// desk billed the visit, sends no visit or an old one, and the consultation still belongs
    /// on today's visit with that doctor's token, not on a second visit with a second token.</item>
    /// </list>
    /// </summary>
    private async Task<Result<PatientVisit?>> ResolveCounterVisitAsync(
        Guid patientId,
        Guid? visitId,
        IReadOnlyList<VisitConsultationRequest> consultations,
        CancellationToken cancellationToken)
    {
        var today = HospitalTimeZone.Today;
        if (visitId is { } id)
        {
            var existing = await _repository.GetByIdAsync(id, cancellationToken);
            if (existing is null || existing.PatientId != patientId)
            {
                return Result<PatientVisit?>.Failure(PatientErrorCodes.VisitNotFound, $"Visit '{id}' was not found for this patient.");
            }

            if (existing.VisitType != VisitType.OP || IsCurrentVisit(existing, today))
            {
                return Result<PatientVisit?>.Success(existing);
            }
        }

        var doctors = consultations.Select(c => c.ConsultantId).ToHashSet();
        var visits = await _repository.GetByPatientIdAsync(patientId, cancellationToken) ?? [];
        var todays = visits.FirstOrDefault(visit =>
            visit.VisitType == VisitType.OP
            && visit.Consultations.Any(c =>
                c.Status != OpdConsultationStatus.Cancelled
                && doctors.Contains(c.ConsultantId)
                && HospitalTimeZone.DateAt(c.AppointmentTime) == today));
        return Result<PatientVisit?>.Success(todays);
    }

    /// <summary>A current visit takes a counter bill; one from an earlier day doesn't, even with
    /// the same doctor on it: a returning patient's consultation is today's, with today's token,
    /// not the old visit's. Its doctors' appointment days say which it is; a visit with no doctor
    /// yet goes by the day it was recorded.</summary>
    private static bool IsCurrentVisit(PatientVisit visit, DateOnly today)
    {
        var liveLines = visit.Consultations.Where(c => c.Status != OpdConsultationStatus.Cancelled).ToList();
        return liveLines.Count > 0
            ? liveLines.Any(c => HospitalTimeZone.DateAt(c.AppointmentTime) >= today)
            : HospitalTimeZone.DateAt(visit.CreatedAt) == today;
    }

    private static bool HasLiveLineFor(PatientVisit visit, Guid consultantId)
        => visit.Consultations.Any(c => c.ConsultantId == consultantId && c.Status != OpdConsultationStatus.Cancelled);

    /// <summary>Best-effort audit line for EnsureCounterConsultationsAsync (never throws — see
    /// IActivityLogService); the visit is already saved.</summary>
    private async Task LogCounterConsultationsAsync(PatientVisit visit, IReadOnlyList<Guid> consultantIds, bool recorded, Guid? actorId, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        foreach (var consultantId in consultantIds)
        {
            var consultant = await _consultantService.GetByIdAsync(consultantId, cancellationToken);
            names.Add(consultant.Value?.Name ?? "a consultant");
        }

        var doctors = string.Join(", ", names);
        _logger.LogInformation(
            "{Action} visit {VisitId} for patient {PatientId} when {Count} consultation(s) were billed at the counter",
            recorded ? "Recorded" : "Added consultations to", visit.Id, visit.PatientId, consultantIds.Count);
        await _activityLog.LogAsync(new ActivityLogRequest
        {
            Action = recorded ? ActivityLogActions.Create : ActivityLogActions.Update,
            Module = ActivityLogModules.Patients,
            EntityType = "PatientVisit",
            EntityId = visit.Id.ToString(),
            EntityReference = visit.VisitNumber,
            Description = recorded
                ? $"Recorded an OP visit with {doctors} when their consultation was billed without one"
                : $"Added {doctors} to this visit when their consultation was billed",
            NewValues = new { ConsultantIds = consultantIds },
            UserId = actorId,
        }, cancellationToken);
    }

    /// <summary>Each consultation line's department, consultant and type exist, and the
    /// consultant offers that type. Shared by CreateAsync and EnsureCounterConsultationsAsync.</summary>
    private async Task<Result> ValidateConsultationsAsync(IEnumerable<VisitConsultationRequest> consultations, CancellationToken cancellationToken)
    {
        foreach (var line in consultations)
        {
            var department = await _departmentService.GetByIdAsync(line.DepartmentId, cancellationToken);
            if (!department.IsSuccess)
            {
                return Result.Failure(PatientErrorCodes.InvalidDepartment, $"Department '{line.DepartmentId}' was not found.");
            }

            var consultant = await _consultantService.GetByIdAsync(line.ConsultantId, cancellationToken);
            if (!consultant.IsSuccess)
            {
                return Result.Failure(PatientErrorCodes.InvalidConsultant, $"Consultant '{line.ConsultantId}' was not found.");
            }

            if (line.ConsultationTypeId.HasValue)
            {
                var consultationType = await _consultationTypeService.GetByIdAsync(line.ConsultationTypeId.Value, cancellationToken);
                if (!consultationType.IsSuccess)
                {
                    return Result.Failure(PatientErrorCodes.InvalidConsultationType, $"Consultation type '{line.ConsultationTypeId}' was not found.");
                }

                // The consultant's own Consultation Types (Masters → Consultant Edit) are the one
                // source of truth for which types can be booked with them — the same rule the
                // Registration, Add Visit and Billing pickers apply, enforced here so no page (or
                // direct API call) can record a type the doctor doesn't offer.
                if (!consultant.Value!.ConsultationTypeCharges.Any(c => c.ConsultationTypeId == line.ConsultationTypeId.Value))
                {
                    return Result.Failure(
                        PatientErrorCodes.ConsultationTypeNotOffered,
                        $"{consultant.Value.Name} does not offer '{consultationType.Value!.Name}'. Pick one of the consultant's consultation types (Masters → Consultants).");
                }
            }
        }

        return Result.Success();
    }
}
