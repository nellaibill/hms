using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.OpdConsultation.Application.Abstractions;
using HMS.Modules.OpdConsultation.Application.Mapping;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.OpdConsultation.Domain;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.OpdConsultation.Application;

/// <summary>
/// Public (not internal): OpdConsultationsController requires a public constructor dependency
/// (CS0051 otherwise). Interface and implementation share this file, matching
/// DischargeSummaryService's convention.
/// </summary>
public interface IOpdConsultationService
{
    /// <summary>Fetches the note for a consultation, auto-creating an empty Draft one on first
    /// call — there is no separate "Create" action a user triggers themselves (unlike
    /// DischargeSummary, where creating one is its own deliberate step from a list of
    /// discharged admissions); opening the form is itself the first save point. Fails with
    /// InvalidConsultation if the consultation doesn't exist.</summary>
    Task<Result<OpdConsultationDetailResponse>> GetOrCreateByConsultationIdAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Every consultation note already recorded for a patient, each with the same
    /// header GetOrCreate returns — the Patient Details page's Medical Information tab. Strictly
    /// read-only: unlike GetOrCreate it never creates a note, so browsing a patient's history
    /// can't leave empty drafts behind. A note whose consultation can no longer be resolved is
    /// skipped rather than failing the whole list.</summary>
    Task<Result<IReadOnlyList<OpdConsultationDetailResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>Completed consultations with prescriptions in a time window, newest first —
    /// for the pharmacy's prescription queue. Capped at 200.</summary>
    Task<IReadOnlyList<OpdPrescriptionQueueItemResponse>> GetPrescriptionQueueAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Upcoming scheduled visits across every patient — each consultation's review
    /// date from <see cref="ScheduledVisitQuery.From"/> up to <see cref="ScheduledVisitQuery.To"/>
    /// (no end when To is empty), soonest first, filtered by department/consultant/search. Never
    /// earlier than the hospital's today: a From in the past
    /// (or none) starts the list today, so a past review date never shows. Capped at the 500
    /// soonest review dates.</summary>
    Task<IReadOnlyList<ScheduledVisitResponse>> GetScheduledVisitsAsync(ScheduledVisitQuery query, CancellationToken cancellationToken);

    /// <summary>Every consultation whose patient is marked, newest mark first, filtered by the
    /// days the marks were made (From/To, hospital calendar days) and department/consultant/search.
    /// Capped at the 500 most recent marks.</summary>
    Task<IReadOnlyList<MarkedPatientResponse>> GetMarkedPatientsAsync(MarkedPatientQuery query, CancellationToken cancellationToken);

    /// <summary>Marks the consultation's patient with an optional reason, or updates the reason
    /// when already marked. Allowed on a Draft or Completed note — the mark isn't part of the
    /// clinical record the Completed lock protects. Fails with NotFound if no note exists yet.</summary>
    Task<Result<OpdConsultationNoteResponse>> MarkPatientAsync(Guid consultationId, MarkPatientRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Clears the consultation's mark. A no-op success when it isn't marked. Fails with
    /// NotFound if no note exists yet.</summary>
    Task<Result<OpdConsultationNoteResponse>> UnmarkPatientAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Full-record save with no required fields. Fails with NotDraft once
    /// Completed.</summary>
    Task<Result<OpdConsultationNoteResponse>> SaveDraftAsync(Guid consultationId, SaveOpdConsultationRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Same full-record save as SaveDraft, with no required fields either (ADR-192), and
    /// additionally transitions the owning PatientVisitConsultation to Completed via Patients'
    /// public IOpdQueryService — the clinical note and the OPD queue entry complete together.
    /// Fails with AlreadyCompleted if already Completed.</summary>
    Task<Result<OpdConsultationNoteResponse>> CompleteAsync(Guid consultationId, SaveOpdConsultationRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>The inverse of CompleteAsync — moves a Completed note back to Draft so it can
    /// be edited again, and reverts the owning PatientVisitConsultation's queue status from
    /// Completed back to InConsultation via Patients' public IOpdQueryService, same seam
    /// CompleteAsync uses going the other direction. Fails with NotCompleted if the note isn't
    /// currently Completed. Permission-gated at the controller to clinical-care.edit — the same
    /// gate SaveDraft/Complete already use.</summary>
    Task<Result<OpdConsultationNoteResponse>> ReopenAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Structures a dictated/typed transcript into the note's narrative fields via
    /// IClinicalNoteAiClient — the result is returned for the form to merge into its own draft
    /// state, never saved by this call itself (the existing SaveDraft/Complete calls remain the
    /// only persistence path). Fails with NotFound if no note exists yet (GET first, same as
    /// SaveDraft/Complete), or NotDraft once Completed — matches SaveDraft's guard, since there's
    /// no reason to keep dictating into a note that can no longer be edited.</summary>
    Task<Result<StructuredConsultationNoteResponse>> StructureNoteFromTranscriptAsync(Guid consultationId, string transcript, CancellationToken cancellationToken);

    /// <summary>Active Diagnosis-catalog entries matching a name or ICD code (all active entries,
    /// up to 100, when search is empty) — the consultation form's diagnosis picker (OPD-03).</summary>
    Task<IReadOnlyList<OpdDiagnosisOptionResponse>> SearchDiagnosesAsync(string? search, CancellationToken cancellationToken);

    /// <summary>Adds a diagnosis to the catalog from the consultation form. Returns the existing
    /// entry instead when one with the same name (case-insensitive) already exists, so two doctors
    /// adding the same diagnosis never fail or duplicate it (OPD-03).</summary>
    Task<Result<OpdDiagnosisOptionResponse>> CreateDiagnosisAsync(CreateOpdDiagnosisRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Every active Laboratory or Radiology catalog service — the consultation form's
    /// investigation picker (OPD-01).</summary>
    Task<IReadOnlyList<OpdInvestigationServiceOptionResponse>> GetInvestigationServicesAsync(OpdInvestigationDepartment department, CancellationToken cancellationToken);

    /// <summary>The catalog-linked investigations ordered on one visit's consultation notes, for
    /// OPD Billing Entry to pre-add (OPD-01). One entry per distinct service per visit.</summary>
    Task<IReadOnlyList<BillableInvestigationResponse>> GetBillableInvestigationsAsync(Guid visitId, CancellationToken cancellationToken);

    /// <summary>What an "OP test done" label prints about the patient and the visit a scan or lab
    /// test was billed on (ADR-273). The token, visit time and case come from the visit's
    /// consultation with <paramref name="consultantId"/> (the doctor the test was billed to), or
    /// its first consultation when that doctor isn't on the visit. Read-only: it never creates a
    /// note, and leaves out whatever can't be found rather than failing.</summary>
    Task<VisitLabelResponse> GetVisitLabelAsync(Guid patientId, Guid visitId, Guid? consultantId, CancellationToken cancellationToken);
}

internal class OpdConsultationService : IOpdConsultationService
{
    private readonly IOpdConsultationRepository _repository;
    private readonly IOpdQueryService _opdQueryService;
    private readonly IPatientService _patientService;
    private readonly IPatientVisitService _patientVisitService;
    private readonly IDiagnosisService _diagnosisService;
    private readonly IDiagnosticServiceService _diagnosticServiceService;
    private readonly IDepartmentService _departmentService;
    private readonly IConsultantService _consultantService;
    private readonly IClinicalNoteAiClient _clinicalNoteAiClient;
    private readonly TimeProvider _clock;

    public OpdConsultationService(
        IOpdConsultationRepository repository,
        IOpdQueryService opdQueryService,
        IPatientService patientService,
        IPatientVisitService patientVisitService,
        IDiagnosisService diagnosisService,
        IDiagnosticServiceService diagnosticServiceService,
        IDepartmentService departmentService,
        IConsultantService consultantService,
        IClinicalNoteAiClient clinicalNoteAiClient,
        TimeProvider clock)
    {
        _repository = repository;
        _opdQueryService = opdQueryService;
        _patientService = patientService;
        _patientVisitService = patientVisitService;
        _diagnosisService = diagnosisService;
        _diagnosticServiceService = diagnosticServiceService;
        _departmentService = departmentService;
        _consultantService = consultantService;
        _clinicalNoteAiClient = clinicalNoteAiClient;
        _clock = clock;
    }

    /// <summary>The hospital-local calendar day it is now — India Standard Time, not the
    /// server's zone (UTC on the VPS, which trails IST by 5½ hours; same rule as PharmacyClock).</summary>
    private DateOnly HospitalToday()
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(_clock.GetUtcNow().UtcDateTime, MonthlySeries.HospitalTimeZone));

    /// <summary>The UTC instant a hospital-local (India Standard Time) calendar day starts at.</summary>
    private static DateTime HospitalDayStartUtc(DateOnly day)
        => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), MonthlySeries.HospitalTimeZone);

    public async Task<Result<OpdConsultationDetailResponse>> GetOrCreateByConsultationIdAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken)
    {
        var detailResult = await _opdQueryService.GetConsultationDetailAsync(consultationId, cancellationToken);
        if (!detailResult.IsSuccess)
        {
            return Result<OpdConsultationDetailResponse>.Failure(OpdConsultationErrorCodes.InvalidConsultation, $"Consultation '{consultationId}' was not found.");
        }

        var item = detailResult.Value!;

        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            note = OpdConsultationNote.Create(consultationId, item.PatientId, item.VisitId, actorId);
            await _repository.AddAsync(note, cancellationToken);
            await _repository.SaveChangesAsync(cancellationToken);
        }

        var header = ToHeader(item);

        return Result<OpdConsultationDetailResponse>.Success(new OpdConsultationDetailResponse { Header = header, Note = await ToResponseAsync(note, cancellationToken) });
    }

    public async Task<Result<IReadOnlyList<OpdConsultationDetailResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var notes = await _repository.GetByPatientIdAsync(patientId, cancellationToken);

        var details = new List<OpdConsultationDetailResponse>(notes.Count);
        foreach (var note in notes)
        {
            var detailResult = await _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, cancellationToken);
            if (!detailResult.IsSuccess)
            {
                continue;
            }

            details.Add(new OpdConsultationDetailResponse { Header = ToHeader(detailResult.Value!), Note = await ToResponseAsync(note, cancellationToken) });
        }

        return Result<IReadOnlyList<OpdConsultationDetailResponse>>.Success(details);
    }

    public async Task<IReadOnlyList<ScheduledVisitResponse>> GetScheduledVisitsAsync(ScheduledVisitQuery query, CancellationToken cancellationToken)
    {
        // From today on, whatever the caller asks — a past From would otherwise list visits
        // whose day has already gone. A later From (narrowing the list) is kept.
        var today = HospitalToday();
        var from = query.From is { } asked && asked > today ? asked : today;

        // A To before the (today-clamped) From — e.g. a range that has entirely gone — has nothing in it.
        if (query.To is { } to && to < from)
        {
            return [];
        }

        var notes = await _repository.GetWithReviewDateFromAsync(from, query.To, take: 500, cancellationToken);
        var search = query.Search?.Trim();

        // The note itself carries no patient/department/consultant — those come from the
        // consultation's header (Patients' OPD read side), so the filters apply after the lookup.
        var visits = new List<ScheduledVisitResponse>(notes.Count);
        foreach (var note in notes)
        {
            var detailResult = await _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, cancellationToken);
            if (!detailResult.IsSuccess)
            {
                continue;
            }

            var item = detailResult.Value!;
            if ((query.DepartmentId is { } departmentId && item.DepartmentId != departmentId)
                || (query.ConsultantId is { } consultantId && item.ConsultantId != consultantId)
                || (!string.IsNullOrEmpty(search)
                    && !item.PatientName.Contains(search, StringComparison.OrdinalIgnoreCase)
                    && !item.Uhid.Contains(search, StringComparison.OrdinalIgnoreCase)
                    && !item.PhoneNumber.Contains(search, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            visits.Add(new ScheduledVisitResponse
            {
                ConsultationId = note.ConsultationId,
                PatientId = note.PatientId,
                VisitId = note.VisitId,
                ScheduledDate = note.ReviewDate!.Value,
                PatientName = item.PatientName,
                Age = item.Age,
                Gender = item.Gender.ToString(),
                Uhid = item.Uhid,
                PhoneNumber = item.PhoneNumber,
                DepartmentId = item.DepartmentId,
                DepartmentName = item.DepartmentName,
                ConsultantId = item.ConsultantId,
                ConsultantName = item.ConsultantName,
                Notes = note.FollowUpInstructions,
            });
        }

        return visits;
    }

    public async Task<IReadOnlyList<MarkedPatientResponse>> GetMarkedPatientsAsync(MarkedPatientQuery query, CancellationToken cancellationToken)
    {
        if (query.From is { } first && query.To is { } last && last < first)
        {
            return [];
        }

        // From/To are hospital calendar days; MarkedAt is UTC, so compare against the UTC instants
        // those IST days start at (To's end is the start of the day after it).
        var notes = await _repository.GetMarkedAsync(
            query.From is { } from ? HospitalDayStartUtc(from) : null,
            query.To is { } to ? HospitalDayStartUtc(to.AddDays(1)) : null,
            take: 500,
            cancellationToken);
        var search = query.Search?.Trim();

        // Same shape as GetScheduledVisitsAsync: patient/department/consultant come from the
        // consultation's header, so the filters apply after the lookup.
        var patients = new List<MarkedPatientResponse>(notes.Count);
        foreach (var note in notes)
        {
            var detailResult = await _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, cancellationToken);
            if (!detailResult.IsSuccess)
            {
                continue;
            }

            var item = detailResult.Value!;
            if ((query.DepartmentId is { } departmentId && item.DepartmentId != departmentId)
                || (query.ConsultantId is { } consultantId && item.ConsultantId != consultantId)
                || (!string.IsNullOrEmpty(search)
                    && !item.PatientName.Contains(search, StringComparison.OrdinalIgnoreCase)
                    && !item.Uhid.Contains(search, StringComparison.OrdinalIgnoreCase)
                    && !item.PhoneNumber.Contains(search, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            patients.Add(new MarkedPatientResponse
            {
                ConsultationId = note.ConsultationId,
                PatientId = note.PatientId,
                VisitId = note.VisitId,
                MarkedAt = note.MarkedAt!.Value,
                Reason = note.MarkReason,
                AppointmentTime = item.AppointmentTime,
                PatientName = item.PatientName,
                Age = item.Age,
                Gender = item.Gender.ToString(),
                Uhid = item.Uhid,
                PhoneNumber = item.PhoneNumber,
                DepartmentId = item.DepartmentId,
                DepartmentName = item.DepartmentName,
                ConsultantId = item.ConsultantId,
                ConsultantName = item.ConsultantName,
            });
        }

        return patients;
    }

    public async Task<Result<OpdConsultationNoteResponse>> MarkPatientAsync(Guid consultationId, MarkPatientRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        note.Mark(request.Reason, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<OpdConsultationNoteResponse>.Success(await ToResponseAsync(note, cancellationToken));
    }

    public async Task<Result<OpdConsultationNoteResponse>> UnmarkPatientAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        if (note.IsMarked)
        {
            note.Unmark(actorId);
            await _repository.SaveChangesAsync(cancellationToken);
        }

        return Result<OpdConsultationNoteResponse>.Success(await ToResponseAsync(note, cancellationToken));
    }

    public async Task<IReadOnlyList<OpdPrescriptionQueueItemResponse>> GetPrescriptionQueueAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var notes = await _repository.GetCompletedWithPrescriptionsAsync(fromUtc, toUtc, take: 200, cancellationToken);

        var items = new List<OpdPrescriptionQueueItemResponse>(notes.Count);
        foreach (var note in notes)
        {
            var detailResult = await _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, cancellationToken);
            if (!detailResult.IsSuccess)
            {
                continue;
            }

            var header = ToHeader(detailResult.Value!);
            items.Add(new OpdPrescriptionQueueItemResponse
            {
                ConsultationId = note.ConsultationId,
                PatientId = note.PatientId,
                Uhid = header.Uhid,
                PatientName = header.PatientName,
                PhoneNumber = header.PhoneNumber,
                ConsultantName = header.ConsultantName,
                DepartmentName = header.DepartmentName,
                PrescribedAt = note.UpdatedAt ?? note.CreatedAt,
                Prescriptions = note.Prescriptions
                    .Select(p => new OpdConsultationPrescriptionResponse
                    {
                        Id = p.Id,
                        DrugName = p.DrugName,
                        Dose = p.Dose,
                        Route = p.Route,
                        Frequency = p.Frequency,
                        DurationDays = p.DurationDays,
                        Instructions = p.Instructions,
                    })
                    .ToList(),
            });
        }

        return items;
    }

    public async Task<Result<OpdConsultationNoteResponse>> SaveDraftAsync(Guid consultationId, SaveOpdConsultationRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        if (note.Status != OpdConsultationNoteStatus.Draft)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotDraft, "This consultation has already been completed and can no longer be edited.");
        }

        var validationFailure = await ValidateReferencesAsync(request, cancellationToken);
        if (validationFailure is not null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(validationFailure.Value.Code, validationFailure.Value.Message);
        }

        ApplyRequest(note, request, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<OpdConsultationNoteResponse>.Success(await ToResponseAsync(note, cancellationToken));
    }

    public async Task<Result<OpdConsultationNoteResponse>> CompleteAsync(Guid consultationId, SaveOpdConsultationRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        if (note.Status == OpdConsultationNoteStatus.Completed)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.AlreadyCompleted, $"Consultation '{consultationId}' has already been completed.");
        }

        // No field is required to complete (ADR-192): a doctor may complete a note with only what
        // they chose to write. Formats are still checked by SaveOpdConsultationRequestValidator.
        var validationFailure = await ValidateReferencesAsync(request, cancellationToken);
        if (validationFailure is not null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(validationFailure.Value.Code, validationFailure.Value.Message);
        }

        ApplyRequest(note, request, actorId);
        note.Complete(actorId);

        // The clinical note and the OPD queue entry complete together — reuses the existing
        // Waiting/CheckedIn/InConsultation -> Completed status machine already built for the
        // OPD Patient List's "Consult" action, rather than duplicating it.
        var transitionResult = await _opdQueryService.TransitionAsync(consultationId, "complete", actorId, cancellationToken);
        if (!transitionResult.IsSuccess)
        {
            return Result<OpdConsultationNoteResponse>.Failure(transitionResult.ErrorCode!, transitionResult.Error!);
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return Result<OpdConsultationNoteResponse>.Success(await ToResponseAsync(note, cancellationToken));
    }

    public async Task<Result<OpdConsultationNoteResponse>> ReopenAsync(Guid consultationId, Guid? actorId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        if (note.Status != OpdConsultationNoteStatus.Completed)
        {
            return Result<OpdConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotCompleted, "Only a completed consultation can be reopened.");
        }

        // The clinical note and the OPD queue entry move back together — mirrors CompleteAsync's
        // own use of this same transition seam going the other direction.
        var transitionResult = await _opdQueryService.TransitionAsync(consultationId, "reopen", actorId, cancellationToken);
        if (!transitionResult.IsSuccess)
        {
            return Result<OpdConsultationNoteResponse>.Failure(transitionResult.ErrorCode!, transitionResult.Error!);
        }

        note.Reopen(actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        return Result<OpdConsultationNoteResponse>.Success(await ToResponseAsync(note, cancellationToken));
    }

    public async Task<Result<StructuredConsultationNoteResponse>> StructureNoteFromTranscriptAsync(Guid consultationId, string transcript, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return Result<StructuredConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotFound, $"No consultation note exists for consultation '{consultationId}'.");
        }

        if (note.Status != OpdConsultationNoteStatus.Draft)
        {
            return Result<StructuredConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.NotDraft, "This consultation has already been completed and can no longer be edited.");
        }

        return await _clinicalNoteAiClient.StructureAsync(transcript, cancellationToken);
    }

    private static OpdConsultationHeader ToHeader(OpdPatientListItem item) => new()
    {
        ConsultationId = item.ConsultationId,
        VisitId = item.VisitId,
        PatientId = item.PatientId,
        Uhid = item.Uhid,
        PatientName = item.PatientName,
        PhoneNumber = item.PhoneNumber,
        Age = item.Age,
        Gender = item.Gender.ToString(),
        AppointmentTime = item.AppointmentTime,
        DepartmentId = item.DepartmentId,
        DepartmentName = item.DepartmentName,
        ConsultantId = item.ConsultantId,
        ConsultantName = item.ConsultantName,
        ConsultationStatus = item.Status.ToString(),
        TokenLabel = item.TokenLabel,
        TokenQueue = item.TokenQueue?.ToString(),
    };

    private void ApplyRequest(OpdConsultationNote note, SaveOpdConsultationRequest request, Guid? actorId)
    {
        note.SaveDetails(
            request.HeightCm,
            request.WeightKg,
            request.PulseRate,
            request.BloodPressure,
            request.TemperatureF,
            request.SpO2Percent,
            request.PresentingComplaints,
            request.ClinicalHistory,
            request.ExaminationFindings,
            request.PlanOfManagement,
            request.ReviewDate,
            request.FollowUpInstructions,
            request.EmergencyReviewInstructions,
            request.ReferralDepartmentId,
            request.ReferralConsultantId,
            request.ReferralReason,
            actorId);

        var diagnoses = request.Diagnoses.Select(d => OpdConsultationDiagnosis.Create(note.Id, d.DiagnosisId, d.Type));
        note.ReplaceDiagnoses(diagnoses, actorId);

        var investigations = request.Investigations.Select(i => OpdConsultationInvestigation.Create(note.Id, i.Name, i.Department, i.Priority, i.ServiceId));
        note.ReplaceInvestigations(investigations, actorId);

        var prescriptions = request.Prescriptions.Select(p => OpdConsultationPrescription.Create(note.Id, p.DrugName, p.Dose, p.Route, p.Frequency, p.DurationDays, p.Instructions));
        note.ReplacePrescriptions(prescriptions, actorId);
    }

    /// <summary>Maps a note to its response with each diagnosis line's catalog name/ICD code
    /// resolved from Masters — the form, print-out and Medical Information tab show names from
    /// here rather than from the admin-only Masters endpoints (OPD-03).</summary>
    private async Task<OpdConsultationNoteResponse> ToResponseAsync(OpdConsultationNote note, CancellationToken cancellationToken)
    {
        var labels = new Dictionary<Guid, (string Name, string? IcdCode)>();
        foreach (var diagnosisId in note.Diagnoses.Select(d => d.DiagnosisId).Distinct())
        {
            var diagnosis = await _diagnosisService.GetByIdAsync(diagnosisId, cancellationToken);
            if (diagnosis is { IsSuccess: true, Value: not null })
            {
                labels[diagnosisId] = (diagnosis.Value.Name, diagnosis.Value.IcdCode);
            }
        }

        return note.ToResponse(labels);
    }

    public async Task<IReadOnlyList<OpdDiagnosisOptionResponse>> SearchDiagnosesAsync(string? search, CancellationToken cancellationToken)
    {
        var page = await _diagnosisService.GetPagedAsync(
            new DiagnosisListQuery { IsActive = true, Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(), PageSize = PagedRequest.MaxPageSize },
            cancellationToken);

        return page.Items.Select(d => new OpdDiagnosisOptionResponse { Id = d.Id, Name = d.Name, IcdCode = d.IcdCode }).ToList();
    }

    public async Task<Result<OpdDiagnosisOptionResponse>> CreateDiagnosisAsync(CreateOpdDiagnosisRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        var existing = await _diagnosisService.GetPagedAsync(new DiagnosisListQuery { Search = name, PageSize = PagedRequest.MaxPageSize }, cancellationToken);
        var match = existing.Items.FirstOrDefault(d => string.Equals(d.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return Result<OpdDiagnosisOptionResponse>.Success(new OpdDiagnosisOptionResponse { Id = match.Id, Name = match.Name, IcdCode = match.IcdCode });
        }

        var icdCode = string.IsNullOrWhiteSpace(request.IcdCode) ? null : request.IcdCode.Trim();
        var created = await _diagnosisService.CreateAsync(new CreateDiagnosisRequest { Name = name, IcdCode = icdCode, IsActive = true }, actorId, cancellationToken);
        if (!created.IsSuccess || created.Value is null)
        {
            return Result<OpdDiagnosisOptionResponse>.Failure(OpdConsultationErrorCodes.InvalidDiagnosis, created.Error ?? "The diagnosis could not be added.");
        }

        return Result<OpdDiagnosisOptionResponse>.Success(new OpdDiagnosisOptionResponse { Id = created.Value.Id, Name = created.Value.Name, IcdCode = created.Value.IcdCode });
    }

    public async Task<IReadOnlyList<OpdInvestigationServiceOptionResponse>> GetInvestigationServicesAsync(OpdInvestigationDepartment department, CancellationToken cancellationToken)
    {
        var serviceType = ToServiceType(department);
        var options = new List<OpdInvestigationServiceOptionResponse>();

        // The catalog runs to a few hundred services, beyond one page (MaxPageSize) — page through
        // it so the picker's client-side search sees every test.
        for (var pageNumber = 1; ; pageNumber++)
        {
            var page = await _diagnosticServiceService.GetPagedAsync(
                new DiagnosticServiceListQuery { ServiceType = serviceType, IsActive = true, Page = pageNumber, PageSize = PagedRequest.MaxPageSize },
                cancellationToken);

            options.AddRange(page.Items.Select(s => new OpdInvestigationServiceOptionResponse { Id = s.Id, Code = s.Code, Name = s.Name, Department = department }));

            if (page.Items.Count < PagedRequest.MaxPageSize || options.Count >= page.TotalCount)
            {
                break;
            }
        }

        return options.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<BillableInvestigationResponse>> GetBillableInvestigationsAsync(Guid visitId, CancellationToken cancellationToken)
    {
        var notes = await _repository.GetByVisitIdAsync(visitId, cancellationToken);
        var billable = new List<BillableInvestigationResponse>();

        foreach (var note in notes)
        {
            var linked = note.Investigations.Where(i => i.ServiceId.HasValue).ToList();
            if (linked.Count == 0)
            {
                continue;
            }

            var detail = await _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, cancellationToken);
            if (!detail.IsSuccess || detail.Value is null)
            {
                continue;
            }

            foreach (var investigation in linked)
            {
                var serviceId = investigation.ServiceId!.Value;
                if (billable.Any(b => b.ServiceId == serviceId))
                {
                    continue;
                }

                billable.Add(new BillableInvestigationResponse
                {
                    ConsultationId = note.ConsultationId,
                    ConsultantId = detail.Value.ConsultantId,
                    ServiceId = serviceId,
                    Name = investigation.Name,
                    Department = investigation.Department,
                    Priority = investigation.Priority,
                });
            }
        }

        return billable;
    }

    public async Task<VisitLabelResponse> GetVisitLabelAsync(Guid patientId, Guid visitId, Guid? consultantId, CancellationToken cancellationToken)
    {
        var patientResult = await _patientService.GetByIdAsync(patientId, cancellationToken);
        var patient = patientResult.IsSuccess ? patientResult.Value : null;
        var visitResult = await _patientVisitService.GetByIdAsync(patientId, visitId, cancellationToken);
        var visit = visitResult.IsSuccess ? visitResult.Value : null;

        var lines = visit?.Consultations.Where(c => c.Status != OpdConsultationStatus.Cancelled).ToList() ?? [];
        var line = lines.FirstOrDefault(c => c.ConsultantId == consultantId)
            ?? lines.FirstOrDefault(c => c.TokenLabel is not null)
            ?? lines.FirstOrDefault();

        string? consultantName = null;
        if ((consultantId ?? line?.ConsultantId) is { } namedConsultantId)
        {
            var consultant = await _consultantService.GetByIdAsync(namedConsultantId, cancellationToken);
            consultantName = consultant.IsSuccess ? consultant.Value?.Name : null;
        }

        return new VisitLabelResponse
        {
            PatientName = patient is null ? null : $"{patient.FirstName} {patient.LastName}".Trim(),
            Age = patient?.Age,
            Gender = patient?.Gender,
            VisitType = visit?.VisitType,
            VisitNumber = visit?.VisitNumber,
            TokenLabel = line?.TokenLabel,
            VisitedAt = line?.AppointmentTime ?? visit?.CreatedAt,
            ConsultantName = consultantName,
            Case = line is null ? null : await FindCaseAsync(line.Id, cancellationToken),
        };
    }

    /// <summary>A consultation's case for a label: its main (Primary) diagnosis, else any other
    /// diagnosis, else the presenting complaints on one line — or null while the doctor has
    /// entered none of them.</summary>
    private async Task<string?> FindCaseAsync(Guid consultationId, CancellationToken cancellationToken)
    {
        var note = await _repository.GetByConsultationIdAsync(consultationId, cancellationToken);
        if (note is null)
        {
            return null;
        }

        foreach (var diagnosis in note.Diagnoses.OrderBy(d => d.Type == OpdDiagnosisType.Primary ? 0 : 1))
        {
            var entry = await _diagnosisService.GetByIdAsync(diagnosis.DiagnosisId, cancellationToken);
            if (entry is { IsSuccess: true, Value: not null })
            {
                return entry.Value.Name;
            }
        }

        var complaints = string.Join(' ', (note.PresentingComplaints ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return complaints.Length > 0 ? complaints : null;
    }

    private static DiagnosticTestServiceType ToServiceType(OpdInvestigationDepartment department) => department switch
    {
        OpdInvestigationDepartment.Radiology => DiagnosticTestServiceType.Radiology,
        _ => DiagnosticTestServiceType.Laboratory,
    };

    /// <summary>Validates every cross-module reference the request carries — each Diagnosis
    /// line's DiagnosisId (Masters), and ReferralDepartmentId/ReferralConsultantId if set
    /// (Masters) — returning the first failure found, or null if everything resolves.</summary>
    private async Task<(string Code, string Message)?> ValidateReferencesAsync(SaveOpdConsultationRequest request, CancellationToken cancellationToken)
    {
        foreach (var diagnosisId in request.Diagnoses.Select(d => d.DiagnosisId).Distinct())
        {
            if (!(await _diagnosisService.GetByIdAsync(diagnosisId, cancellationToken)).IsSuccess)
            {
                return (OpdConsultationErrorCodes.InvalidDiagnosis, $"Diagnosis '{diagnosisId}' was not found.");
            }
        }

        // Catalog-linked investigations must point at a real, active service of the line's own
        // department — OPD Billing Entry bills exactly these ids (OPD-01).
        foreach (var investigation in request.Investigations.Where(i => i.ServiceId.HasValue))
        {
            var service = await _diagnosticServiceService.GetByIdAsync(investigation.ServiceId!.Value, cancellationToken);
            if (service is not { IsSuccess: true, Value: not null } || !service.Value.IsActive || service.Value.ServiceType != ToServiceType(investigation.Department))
            {
                return (OpdConsultationErrorCodes.InvalidInvestigation, $"Investigation '{investigation.Name}' does not match an active {investigation.Department} service.");
            }
        }

        if (request.ReferralDepartmentId.HasValue && !(await _departmentService.GetByIdAsync(request.ReferralDepartmentId.Value, cancellationToken)).IsSuccess)
        {
            return (OpdConsultationErrorCodes.InvalidReferral, $"Department '{request.ReferralDepartmentId}' was not found.");
        }

        if (request.ReferralConsultantId.HasValue && !(await _consultantService.GetByIdAsync(request.ReferralConsultantId.Value, cancellationToken)).IsSuccess)
        {
            return (OpdConsultationErrorCodes.InvalidReferral, $"Consultant '{request.ReferralConsultantId}' was not found.");
        }

        return null;
    }
}
