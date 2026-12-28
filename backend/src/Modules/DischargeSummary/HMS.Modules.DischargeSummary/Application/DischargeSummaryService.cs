using HMS.Modules.DischargeSummary.Application.Abstractions;
using HMS.Modules.DischargeSummary.Application.Mapping;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>
/// Orchestrates DischargeSummary use cases: expected failures (not found, admission not
/// discharged, duplicate, already finalized) are returned as <see cref="Result"/> failures,
/// never thrown — see docs/Architecture.md's exception handling strategy.
/// </summary>
internal class DischargeSummaryService : IDischargeSummaryService
{
    private readonly IDischargeSummaryRepository _repository;
    private readonly IAdmissionService _admissionService;
    private readonly IPatientService _patientService;
    private readonly IDischargeSummaryTemplateResolver _templateResolver;
    private readonly IDischargeSummaryPrefillService _prefillService;
    private readonly ILogger<DischargeSummaryService> _logger;

    public DischargeSummaryService(
        IDischargeSummaryRepository repository,
        IAdmissionService admissionService,
        IPatientService patientService,
        IDischargeSummaryTemplateResolver templateResolver,
        IDischargeSummaryPrefillService prefillService,
        ILogger<DischargeSummaryService> logger)
    {
        _repository = repository;
        _admissionService = admissionService;
        _patientService = patientService;
        _templateResolver = templateResolver;
        _prefillService = prefillService;
        _logger = logger;
    }

    public async Task<Result<DischargeSummaryResponse>> CreateDraftAsync(Guid admissionId, Guid? actorId, CancellationToken cancellationToken)
    {
        var admissionResult = await _admissionService.GetByIdAsync(admissionId, cancellationToken);
        if (!admissionResult.IsSuccess)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.InvalidAdmission,
                $"Admission '{admissionId}' was not found.");
        }

        var admission = admissionResult.Value!;
        if (admission.Status != AdmissionStatus.Discharged)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.AdmissionNotDischarged,
                "A discharge summary can only be created once the admission has been discharged.");
        }

        var existing = await _repository.GetByAdmissionIdAsync(admissionId, cancellationToken);
        if (existing is not null)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.AlreadyExists,
                $"A discharge summary already exists for admission '{admissionId}'.");
        }

        var patientResult = await _patientService.GetByIdAsync(admission.PatientId, cancellationToken);
        if (!patientResult.IsSuccess)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.InvalidPatient,
                $"Patient '{admission.PatientId}' was not found.");
        }

        var summary = Domain.DischargeSummary.Create(admissionId, admission.PatientId, admission.FinalDiagnosis, actorId);

        var forms = await _templateResolver.GetFormsForDepartmentAsync(admission.DepartmentId, cancellationToken);
        if (forms.Contains(DischargeSummaryTemplate.Orthopaedic))
        {
            summary.Prefill(await _prefillService.BuildOrthopaedicAsync(admission, cancellationToken));
        }
        else if (forms.Contains(DischargeSummaryTemplate.Obstetrics) || forms.Contains(DischargeSummaryTemplate.Gynaecology))
        {
            // The two are filled in alike, so this doesn't have to wait for the choice between them.
            summary.Prefill(await _prefillService.BuildObstetricsGynaecologyAsync(admission, cancellationToken));
        }

        await _repository.AddAsync(summary, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created discharge summary {DischargeSummaryId} for admission {AdmissionId}", summary.Id, admissionId);

        return Result<DischargeSummaryResponse>.Success(ToResponse(summary, forms, canEditAnyDay: false));
    }

    public async Task<Result<DischargeSummaryResponse>> GetByIdAsync(Guid id, bool canEditAnyDay, CancellationToken cancellationToken)
    {
        var summary = await _repository.GetByIdAsync(id, cancellationToken);
        return summary is null
            ? Result<DischargeSummaryResponse>.Failure(DischargeSummaryErrorCodes.NotFound, $"Discharge summary '{id}' was not found.")
            : Result<DischargeSummaryResponse>.Success(await ToResponseAsync(summary, canEditAnyDay, cancellationToken));
    }

    public async Task<Result<DischargeSummaryResponse>> GetByAdmissionIdAsync(Guid admissionId, bool canEditAnyDay, CancellationToken cancellationToken)
    {
        var summary = await _repository.GetByAdmissionIdAsync(admissionId, cancellationToken);
        return summary is null
            ? Result<DischargeSummaryResponse>.Failure(DischargeSummaryErrorCodes.NotFound, $"No discharge summary exists for admission '{admissionId}'.")
            : Result<DischargeSummaryResponse>.Success(await ToResponseAsync(summary, canEditAnyDay, cancellationToken));
    }

    public async Task<Result<DischargeSummaryResponse>> UpdateAsync(
        Guid id, UpdateDischargeSummaryRequest request, Guid? actorId, bool canEditAnyDay, CancellationToken cancellationToken)
    {
        var summary = await _repository.GetByIdAsync(id, cancellationToken);
        if (summary is null)
        {
            return Result<DischargeSummaryResponse>.Failure(DischargeSummaryErrorCodes.NotFound, $"Discharge summary '{id}' was not found.");
        }

        if (!CanEdit(summary, canEditAnyDay))
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.NotDraft,
                "This discharge summary was finalized on an earlier day. Only an Admin or Super Admin can edit it now.");
        }

        var isDraft = summary.Status == DischargeSummaryStatus.Draft;

        summary.UpdateClinicalDetails(
            request.FinalDiagnosis,
            request.ChiefComplaints,
            request.HistoryOfPresentingIllness,
            request.PastMedicalHistory,
            request.PastSurgicalHistory,
            request.FamilyHistory,
            request.PersonalHistory,
            request.GeneralExamination,
            request.CvsFindings,
            request.RsFindings,
            request.PaFindings,
            request.CnsFindings,
            request.LocalExamination,
            request.Gait,
            request.HeightCm,
            request.WeightKg,
            request.PulseRate,
            request.RespiratoryRate,
            request.TemperatureF,
            request.SpO2Percent,
            request.BloodPressure,
            request.CourseInHospital,
            request.ProcedureName,
            request.ProcedureDateTime,
            request.PrimarySurgeon,
            request.AssistantSurgeons,
            request.Anaesthetist,
            request.Anaesthesia,
            request.SurgicalPosition,
            request.IntraOperativeFindings,
            request.OperativeNotes,
            request.Diet,
            request.WoundCare,
            request.Activity,
            request.Physiotherapy,
            request.ReviewInstructions,
            request.EmergencyInstructions,
            request.ConditionAtDischarge,
            actorId);
        summary.UpdateOrthopaedicDetails(
            ReportHeaderSerializer.Serialize(request.ReportHeader),
            request.ProceduresDone,
            request.DevelopmentalHistory,
            request.ImmunizationHistory,
            request.HeadToFootExamination,
            request.ScrubNurse,
            actorId);

        var forms = await _templateResolver.GetFormsForAdmissionAsync(summary.AdmissionId, cancellationToken);
        summary.UpdateObstetricsGynaecologyDetails(
            // Kept only where the department leaves a choice; anywhere else its name decides.
            // Finalizing settles it.
            isDraft && forms.Count > 1 && request.Template is { } chosen && forms.Contains(chosen) ? chosen : null,
            ObstetricsGynaecologySerializer.Serialize(request.ObstetricsGynaecology),
            actorId);

        var medications = request.Medications
            .Select(line => Domain.DischargeMedication.Create(
                summary.Id,
                line.SortOrder,
                line.DrugName,
                line.Dose,
                line.Route,
                line.MorningQty,
                line.NoonQty,
                line.EveningQty,
                line.NightQty,
                line.DurationDays,
                line.FoodInstruction,
                actorId,
                line.Frequency,
                line.Quantity))
            .ToList();
        summary.ReplaceMedications(medications, actorId);

        await _repository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Updated {Status} discharge summary {DischargeSummaryId} by {ActorId}", summary.Status, summary.Id, actorId);

        return Result<DischargeSummaryResponse>.Success(ToResponse(summary, forms, canEditAnyDay));
    }

    public async Task<Result<DischargeSummaryResponse>> FinalizeAsync(Guid id, FinalizeDischargeSummaryRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var summary = await _repository.GetByIdAsync(id, cancellationToken);
        if (summary is null)
        {
            return Result<DischargeSummaryResponse>.Failure(DischargeSummaryErrorCodes.NotFound, $"Discharge summary '{id}' was not found.");
        }

        if (summary.Status == DischargeSummaryStatus.Finalized)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.AlreadyFinalized,
                $"Discharge summary '{id}' has already been finalized.");
        }

        var forms = await _templateResolver.GetFormsForAdmissionAsync(summary.AdmissionId, cancellationToken);
        if (forms.Count > 1 && DischargeSummaryTemplateResolver.Pick(forms, summary.ChosenTemplate) == DischargeSummaryTemplate.Standard)
        {
            return Result<DischargeSummaryResponse>.Failure(
                DischargeSummaryErrorCodes.FormNotChosen,
                "Choose the Obstetrics or the Gynaecology form and save before finalizing.");
        }

        summary.Finalize(
            request.PreparedByUserId,
            request.CheckedByUserId,
            request.ConsultantApprovedByUserId,
            DateTime.UtcNow,
            actorId);

        await _repository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Finalized discharge summary {DischargeSummaryId}", summary.Id);

        return Result<DischargeSummaryResponse>.Success(ToResponse(summary, forms, canEditAnyDay: false));
    }

    private async Task<DischargeSummaryResponse> ToResponseAsync(Domain.DischargeSummary summary, bool canEditAnyDay, CancellationToken cancellationToken)
        => ToResponse(summary, await _templateResolver.GetFormsForAdmissionAsync(summary.AdmissionId, cancellationToken), canEditAnyDay);

    // A summary just created or finalized is open to everyone the rest of the day, so those
    // callers don't need to say who is asking.
    private static DischargeSummaryResponse ToResponse(
        Domain.DischargeSummary summary, IReadOnlyList<DischargeSummaryTemplate> forms, bool canEditAnyDay)
        => summary.ToResponse(forms, CanEdit(summary, canEditAnyDay));

    private static bool CanEdit(Domain.DischargeSummary summary, bool canEditAnyDay)
        => DischargeSummaryEditRule.CanEdit(summary.Status, summary.FinalizedAt, canEditAnyDay, HospitalTimeZone.Today);
}
