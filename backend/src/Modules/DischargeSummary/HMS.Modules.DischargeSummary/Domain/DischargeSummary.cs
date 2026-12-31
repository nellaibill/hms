using HMS.Modules.DischargeSummary.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.DischargeSummary.Domain;

/// <summary>
/// The discharge summary aggregate root for one IPD admission. AdmissionId/PatientId are
/// bare Guids validated at the Application layer through IPD's/Patients' public service
/// interfaces — never a real cross-schema DB foreign key (docs/DatabaseArchitecture.md §7,
/// mirrors HMS.Modules.Pharmacy.Domain.PharmacyStockTransaction's identical treatment of
/// PatientId/AdmissionId). Draft → Finalized is the only state transition; once Finalized,
/// the caller (DischargeSummaryService) is responsible for rejecting updates that
/// DischargeSummaryEditRule no longer allows — this entity itself does not re-check its own
/// Status before applying a mutation, same convention as
/// HMS.Modules.IPD.Domain.Admission.TransferBed/Discharge.
/// </summary>
internal class DischargeSummary : Entity
{
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public DischargeSummaryStatus Status { get; private set; }

    /// <summary>Pre-filled from Admission.FinalDiagnosis at <see cref="Create"/> time by the
    /// caller (DischargeSummaryService) — independently editable from that point via
    /// UpdateClinicalDetails, never re-read from Admission after creation.</summary>
    public string? FinalDiagnosis { get; private set; }

    /// <summary>A serialized Contracts.DischargeSummaryReportHeader: what the doctor typed over
    /// the patient/admission details a department's own form prints (ADR-283). Null when nothing
    /// was, so the printout follows the records.</summary>
    public string? ReportHeaderJson { get; private set; }

    /// <summary>The form chosen for a department that covers both Obstetrics and Gynaecology
    /// (ADR-284). Null for every other department, whose name decides.</summary>
    public DischargeSummaryTemplate? ChosenTemplate { get; private set; }

    /// <summary>A serialized Contracts.ObstetricsGynaecologyDetails (ADR-284). Null when none of it
    /// is filled in.</summary>
    public string? ObstetricsGynaecologyJson { get; private set; }

    /// <summary>The "Procedure(s) Done" line of the departments' own forms — see also
    /// ProcedureName.</summary>
    public string? ProceduresDone { get; private set; }

    // Clinical.
    public string? ChiefComplaints { get; private set; }
    public string? HistoryOfPresentingIllness { get; private set; }
    public string? PastMedicalHistory { get; private set; }
    public string? PastSurgicalHistory { get; private set; }
    public string? FamilyHistory { get; private set; }
    public string? PersonalHistory { get; private set; }
    public string? DevelopmentalHistory { get; private set; }
    public string? ImmunizationHistory { get; private set; }

    // Examination — mirrors the source PDF's actual section headings rather than one blob.
    public string? GeneralExamination { get; private set; }
    public string? HeadToFootExamination { get; private set; }
    public string? CvsFindings { get; private set; }
    public string? RsFindings { get; private set; }
    public string? PaFindings { get; private set; }
    public string? CnsFindings { get; private set; }
    public string? LocalExamination { get; private set; }
    public string? Gait { get; private set; }

    // Vitals — a single snapshot, not a repeating observations table (out of scope per the
    // approved plan).
    public decimal? HeightCm { get; private set; }
    public decimal? WeightKg { get; private set; }
    public int? PulseRate { get; private set; }
    public int? RespiratoryRate { get; private set; }
    public decimal? TemperatureF { get; private set; }
    public int? SpO2Percent { get; private set; }
    public string? BloodPressure { get; private set; }

    /// <summary>Single narrative field — the structured chronological-event alternative
    /// needs richer IPD daily-event data that doesn't exist yet (deferred phase per the
    /// approved plan).</summary>
    public string? CourseInHospital { get; private set; }

    // Surgical Details — plain manual fields; there is no OT module yet to integrate with
    // (Modules/OT has zero files, confirmed at plan time).
    public string? ProcedureName { get; private set; }
    public DateTime? ProcedureDateTime { get; private set; }
    public string? PrimarySurgeon { get; private set; }
    public string? AssistantSurgeons { get; private set; }
    public string? Anaesthetist { get; private set; }
    public string? Anaesthesia { get; private set; }
    public string? ScrubNurse { get; private set; }
    public string? SurgicalPosition { get; private set; }
    public string? IntraOperativeFindings { get; private set; }
    public string? OperativeNotes { get; private set; }

    // Discharge Advice.
    public string? Diet { get; private set; }
    public string? WoundCare { get; private set; }
    public string? Activity { get; private set; }
    public string? Physiotherapy { get; private set; }
    public string? ReviewInstructions { get; private set; }
    public string? EmergencyInstructions { get; private set; }
    public string? ConditionAtDischarge { get; private set; }

    public Guid? PreparedByUserId { get; private set; }
    public Guid? CheckedByUserId { get; private set; }
    public Guid? ConsultantApprovedByUserId { get; private set; }
    public DateTime? FinalizedAt { get; private set; }
    public Guid? FinalizedByUserId { get; private set; }

    /// <summary>1:many child, real DB FK (unlike AdmissionId/PatientId above) — see
    /// DischargeMedication's own doc comment. Only ever loaded/replaced through this
    /// aggregate (DischargeSummaryRepository.GetByIdAsync/GetByAdmissionIdAsync both
    /// Include this navigation), same pattern as Patient.Allergies/EmergencyContacts.
    /// </summary>
    private readonly List<DischargeMedication> _medications = [];
    public IReadOnlyCollection<DischargeMedication> Medications => _medications.AsReadOnly();

    // Required by EF Core materialization.
    private DischargeSummary()
    {
    }

    private DischargeSummary(Guid id, Guid admissionId, Guid patientId, string? finalDiagnosis, Guid? createdBy)
        : base(id, createdBy)
    {
        AdmissionId = admissionId;
        PatientId = patientId;
        FinalDiagnosis = Normalize(finalDiagnosis);
        Status = DischargeSummaryStatus.Draft;
    }

    /// <summary>Caller (DischargeSummaryService) is responsible for confirming the admission
    /// is Discharged and that no other DischargeSummary already exists for it before calling
    /// this — see docs/DecisionLog.md.</summary>
    public static DischargeSummary Create(Guid admissionId, Guid patientId, string? finalDiagnosisPrefill, Guid? createdBy)
        // Time-ordered UUID per docs/DatabaseArchitecture.md §4.
        => new(Guid.CreateVersion7(), admissionId, patientId, finalDiagnosisPrefill, createdBy);

    /// <summary>Replaces every clinical/examination/vitals/course/surgical/advice field in
    /// one call — the PUT endpoint is a full-record update, not per-field PATCH (matches the
    /// approved plan's MVP scope). Caller (DischargeSummaryService) is responsible for
    /// rejecting this call when DischargeSummaryEditRule says so — this entity does not re-check
    /// its own Status, same convention as <see cref="Finalize"/> and
    /// HMS.Modules.IPD.Domain.Admission.TransferBed/Discharge. Free-text fields are trimmed
    /// and normalized to null when blank, so "cleared" and "never entered" read identically.
    /// </summary>
    public void UpdateClinicalDetails(
        string? finalDiagnosis,
        string? chiefComplaints,
        string? historyOfPresentingIllness,
        string? pastMedicalHistory,
        string? pastSurgicalHistory,
        string? familyHistory,
        string? personalHistory,
        string? generalExamination,
        string? cvsFindings,
        string? rsFindings,
        string? paFindings,
        string? cnsFindings,
        string? localExamination,
        string? gait,
        decimal? heightCm,
        decimal? weightKg,
        int? pulseRate,
        int? respiratoryRate,
        decimal? temperatureF,
        int? spO2Percent,
        string? bloodPressure,
        string? courseInHospital,
        string? procedureName,
        DateTime? procedureDateTime,
        string? primarySurgeon,
        string? assistantSurgeons,
        string? anaesthetist,
        string? anaesthesia,
        string? surgicalPosition,
        string? intraOperativeFindings,
        string? operativeNotes,
        string? diet,
        string? woundCare,
        string? activity,
        string? physiotherapy,
        string? reviewInstructions,
        string? emergencyInstructions,
        string? conditionAtDischarge,
        Guid? updatedBy)
    {
        FinalDiagnosis = Normalize(finalDiagnosis);
        ChiefComplaints = Normalize(chiefComplaints);
        HistoryOfPresentingIllness = Normalize(historyOfPresentingIllness);
        PastMedicalHistory = Normalize(pastMedicalHistory);
        PastSurgicalHistory = Normalize(pastSurgicalHistory);
        FamilyHistory = Normalize(familyHistory);
        PersonalHistory = Normalize(personalHistory);

        GeneralExamination = Normalize(generalExamination);
        CvsFindings = Normalize(cvsFindings);
        RsFindings = Normalize(rsFindings);
        PaFindings = Normalize(paFindings);
        CnsFindings = Normalize(cnsFindings);
        LocalExamination = Normalize(localExamination);
        Gait = Normalize(gait);

        HeightCm = heightCm;
        WeightKg = weightKg;
        PulseRate = pulseRate;
        RespiratoryRate = respiratoryRate;
        TemperatureF = temperatureF;
        SpO2Percent = spO2Percent;
        BloodPressure = Normalize(bloodPressure);

        CourseInHospital = Normalize(courseInHospital);

        ProcedureName = Normalize(procedureName);
        ProcedureDateTime = procedureDateTime;
        PrimarySurgeon = Normalize(primarySurgeon);
        AssistantSurgeons = Normalize(assistantSurgeons);
        Anaesthetist = Normalize(anaesthetist);
        Anaesthesia = Normalize(anaesthesia);
        SurgicalPosition = Normalize(surgicalPosition);
        IntraOperativeFindings = Normalize(intraOperativeFindings);
        OperativeNotes = Normalize(operativeNotes);

        Diet = Normalize(diet);
        WoundCare = Normalize(woundCare);
        Activity = Normalize(activity);
        Physiotherapy = Normalize(physiotherapy);
        ReviewInstructions = Normalize(reviewInstructions);
        EmergencyInstructions = Normalize(emergencyInstructions);
        ConditionAtDischarge = Normalize(conditionAtDischarge);

        MarkUpdated(updatedBy);
    }

    /// <summary>Replaces the fields only the Orthopaedic form shows (ADR-283), alongside
    /// <see cref="UpdateClinicalDetails"/> and under the same rules: a full replacement, with the
    /// caller responsible for rejecting it.</summary>
    public void UpdateOrthopaedicDetails(
        string? reportHeaderJson,
        string? proceduresDone,
        string? developmentalHistory,
        string? immunizationHistory,
        string? headToFootExamination,
        string? scrubNurse,
        Guid? updatedBy)
    {
        ReportHeaderJson = reportHeaderJson;
        ProceduresDone = Normalize(proceduresDone);
        DevelopmentalHistory = Normalize(developmentalHistory);
        ImmunizationHistory = Normalize(immunizationHistory);
        HeadToFootExamination = Normalize(headToFootExamination);
        ScrubNurse = Normalize(scrubNurse);

        MarkUpdated(updatedBy);
    }

    /// <summary>Replaces what only the Obstetrics and Gynaecology forms hold (ADR-284), under the
    /// same rules as <see cref="UpdateClinicalDetails"/>. A null template keeps the one chosen
    /// before; the caller checks that the department offers it.</summary>
    public void UpdateObstetricsGynaecologyDetails(DischargeSummaryTemplate? chosenTemplate, string? detailsJson, Guid? updatedBy)
    {
        ChosenTemplate = chosenTemplate ?? ChosenTemplate;
        ObstetricsGynaecologyJson = detailsJson;

        MarkUpdated(updatedBy);
    }

    /// <summary>Fills a new draft with what the hospital already has on record (ADR-283). Only
    /// for a summary that has just been created — it overwrites these fields. Not an edit, so
    /// UpdatedAt stays empty.</summary>
    public void Prefill(DischargeSummaryPrefill prefill)
    {
        ReportHeaderJson = prefill.ReportHeaderJson;
        ObstetricsGynaecologyJson = prefill.ObstetricsGynaecologyJson;
        ProceduresDone = Normalize(prefill.ProceduresDone);
        ChiefComplaints = Normalize(prefill.ChiefComplaints);
        HistoryOfPresentingIllness = Normalize(prefill.HistoryOfPresentingIllness);
        GeneralExamination = Normalize(prefill.GeneralExamination);
        HeightCm = prefill.HeightCm;
        WeightKg = prefill.WeightKg;
        PulseRate = prefill.PulseRate;
        RespiratoryRate = prefill.RespiratoryRate;
        TemperatureF = prefill.TemperatureF;
        SpO2Percent = prefill.SpO2Percent;
        BloodPressure = Normalize(prefill.BloodPressure);
        CourseInHospital = Normalize(prefill.CourseInHospital);
        ReviewInstructions = Normalize(prefill.ReviewInstructions);
    }

    /// <summary>Fully replaces the medication list — delete-then-reinsert list-sync, no
    /// separate per-line CRUD endpoints (matches the approved plan's MVP scope). Caller
    /// (DischargeSummaryService) constructs each new DischargeMedication via
    /// DischargeMedication.Create beforehand, already carrying this aggregate's Id and the
    /// intended SortOrder. Caller is responsible for rejecting this call, same convention as
    /// UpdateClinicalDetails.</summary>
    public void ReplaceMedications(IEnumerable<DischargeMedication> medications, Guid? updatedBy)
    {
        _medications.Clear();
        _medications.AddRange(medications);
        MarkUpdated(updatedBy);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Caller (DischargeSummaryService) is responsible for rejecting this call while
    /// already Finalized.</summary>
    public void Finalize(
        Guid? preparedByUserId,
        Guid? checkedByUserId,
        Guid? consultantApprovedByUserId,
        DateTime finalizedAt,
        Guid? finalizedByUserId)
    {
        Status = DischargeSummaryStatus.Finalized;
        PreparedByUserId = preparedByUserId;
        CheckedByUserId = checkedByUserId;
        ConsultantApprovedByUserId = consultantApprovedByUserId;
        FinalizedAt = finalizedAt;
        FinalizedByUserId = finalizedByUserId;
        MarkUpdated(finalizedByUserId);
    }
}
