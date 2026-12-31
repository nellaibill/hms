namespace HMS.Modules.DischargeSummary.Contracts;

/// <summary>
/// One discharge medication line, as submitted on Update. The full list is replaced
/// wholesale each time (list-sync, no separate per-line CRUD) — see
/// DischargeSummary.ReplaceMedications.
/// </summary>
public record DischargeMedicationRequest
{
    public int SortOrder { get; init; }
    public string DrugName { get; init; } = string.Empty;
    public string Dose { get; init; } = string.Empty;
    public string Route { get; init; } = string.Empty;
    public decimal MorningQty { get; init; }
    public decimal NoonQty { get; init; }
    public decimal EveningQty { get; init; }
    public decimal NightQty { get; init; }
    public int DurationDays { get; init; }
    public FoodInstruction FoodInstruction { get; init; }

    /// <summary>"TDS", "SOS"… as written in the Frequency column of the Orthopaedic, Obstetrics and
    /// Gynaecology forms (ADR-283). Null on a line entered through the standard form.</summary>
    public string? Frequency { get; init; }

    /// <summary>How much to give in all, "10 tabs" — only on the Obstetrics and Gynaecology forms
    /// (ADR-284).</summary>
    public string? Quantity { get; init; }
}

/// <summary>One discharge medication line, as returned on Get/Update/Finalize.</summary>
public record DischargeMedicationResponse
{
    public Guid Id { get; init; }
    public int SortOrder { get; init; }
    public string DrugName { get; init; } = string.Empty;
    public string Dose { get; init; } = string.Empty;
    public string Route { get; init; } = string.Empty;
    public decimal MorningQty { get; init; }
    public decimal NoonQty { get; init; }
    public decimal EveningQty { get; init; }
    public decimal NightQty { get; init; }
    public int DurationDays { get; init; }
    public FoodInstruction FoodInstruction { get; init; }

    /// <summary>"TDS", "SOS"… as written in the Frequency column of the Orthopaedic, Obstetrics and
    /// Gynaecology forms (ADR-283). Null on a line entered through the standard form.</summary>
    public string? Frequency { get; init; }

    /// <summary>How much to give in all, "10 tabs" — only on the Obstetrics and Gynaecology forms
    /// (ADR-284).</summary>
    public string? Quantity { get; init; }
}

/// <summary>
/// The patient and admission details printed at the top of a department's own form (ADR-283), as
/// text; each form prints the ones it has room for. Null means "print what the patient's and admission's own records say"; a value, even an
/// empty one, is what the doctor typed over it on this summary. The records are never changed.
/// </summary>
public record DischargeSummaryReportHeader
{
    public string? PatientName { get; init; }
    public string? Uhid { get; init; }
    public string? Address { get; init; }
    public string? AgeGender { get; init; }
    public string? DateOfAdmission { get; init; }
    public string? WardBed { get; init; }
    public string? Consultant { get; init; }
    public string? DateOfDischarge { get; init; }

    /// <summary>Filled at Create time from the admission's visit when a doctor referred the
    /// patient.</summary>
    public string? ReferralDoctor { get; init; }
    public string? DischargeStatus { get; init; }
    public string? DrugAllergy { get; init; }

    // Only on the Obstetrics and Gynaecology forms (ADR-284).
    public string? Age { get; init; }

    /// <summary>The form's "W/O".</summary>
    public string? HusbandName { get; init; }
    public string? IpNumber { get; init; }
    public string? ContactNumber { get; init; }
    public string? BloodGroup { get; init; }
}

/// <summary>
/// What only the Obstetrics and Gynaecology forms ask for (ADR-284), all as text. The two share
/// one record so that a summary moved from one form to the other keeps what was typed; each form
/// shows and prints its own part. Everything the other forms have too (diagnosis, past and family
/// history, P/A, vitals, course, operative notes, follow-up…) stays in the summary's own fields.
/// </summary>
public record ObstetricsGynaecologyDetails
{
    /// <summary>Why the procedure was done.</summary>
    public string? Indication { get; init; }

    /// <summary>Obstetrics only.</summary>
    public string? AntenatalHistory { get; init; }
    public string? MedicineOnAdmission { get; init; }

    // Menstrual history.
    public string? MenstrualCycles { get; init; }

    /// <summary>Heavy menstrual bleeding. Gynaecology only.</summary>
    public string? Hmb { get; init; }

    /// <summary>Gynaecology only.</summary>
    public string? Dysmenorrhoea { get; init; }

    /// <summary>Last menstrual period.</summary>
    public string? Lmp { get; init; }

    /// <summary>Previous menstrual period. Gynaecology only.</summary>
    public string? Pmp { get; init; }

    /// <summary>Expected date of confinement. Obstetrics only.</summary>
    public string? Edc { get; init; }

    public string? MaritalHistory { get; init; }

    /// <summary>The parity index on the Obstetrics form, the whole history on the Gynaecology
    /// one.</summary>
    public string? ObstetricHistory { get; init; }

    /// <summary>The Obstetrics form's table, one row per earlier delivery.</summary>
    public IReadOnlyList<PreviousDelivery> PreviousDeliveries { get; init; } = [];

    /// <summary>Per speculum. Gynaecology only.</summary>
    public string? PsFindings { get; init; }

    /// <summary>Per vaginum.</summary>
    public string? PvFindings { get; init; }

    public string? Investigations { get; init; }
    public string? TreatmentGiven { get; init; }

    // Condition at discharge.
    public string? HbAtDischarge { get; init; }
    public string? BpAtDischarge { get; init; }

    public string? DischargeAdvice { get; init; }
}

/// <summary>One row of the Obstetrics form's obstetric history table.</summary>
public record PreviousDelivery
{
    public string? Year { get; init; }

    /// <summary>GA on the form.</summary>
    public string? GestationalAge { get; init; }
    public string? ModeOfDelivery { get; init; }
    public string? Indication { get; init; }
    public string? BabyDetails { get; init; }
}

/// <summary>
/// Full-record update — every clinical/examination/vitals/course/surgical/advice field,
/// submitted together on every PUT (matches the approved plan's MVP scope: no per-field
/// PATCH). Only allowed while Status is Draft; rejected once Finalized
/// (DischargeSummaryErrorCodes.NotDraft).
/// </summary>
public record UpdateDischargeSummaryRequest
{
    /// <summary>The form chosen for this summary. Only looked at where the admission's department
    /// leaves a choice (DischargeSummaryResponse.TemplateChoices); null keeps the earlier one.</summary>
    public DischargeSummaryTemplate? Template { get; init; }

    /// <summary>What was typed over the printed patient/admission details; null for none.</summary>
    public DischargeSummaryReportHeader? ReportHeader { get; init; }

    /// <summary>Independently editable from its Create-time prefill (Admission.
    /// FinalDiagnosis) — see docs/DecisionLog.md.</summary>
    public string? FinalDiagnosis { get; init; }

    /// <summary>The "Procedure(s) Done" line under the diagnosis on the Orthopaedic form —
    /// separate from ProcedureName, which heads the surgical details.</summary>
    public string? ProceduresDone { get; init; }

    // Clinical.
    public string? ChiefComplaints { get; init; }
    public string? HistoryOfPresentingIllness { get; init; }
    public string? PastMedicalHistory { get; init; }
    public string? PastSurgicalHistory { get; init; }
    public string? FamilyHistory { get; init; }
    public string? PersonalHistory { get; init; }
    public string? DevelopmentalHistory { get; init; }
    public string? ImmunizationHistory { get; init; }

    // Examination.
    public string? GeneralExamination { get; init; }
    public string? HeadToFootExamination { get; init; }
    public string? CvsFindings { get; init; }
    public string? RsFindings { get; init; }
    public string? PaFindings { get; init; }
    public string? CnsFindings { get; init; }
    public string? LocalExamination { get; init; }
    public string? Gait { get; init; }

    // Vitals — a single snapshot, not a repeating observations table.
    public decimal? HeightCm { get; init; }
    public decimal? WeightKg { get; init; }
    public int? PulseRate { get; init; }
    public int? RespiratoryRate { get; init; }
    public decimal? TemperatureF { get; init; }
    public int? SpO2Percent { get; init; }

    /// <summary>Free-text, e.g. "130/80".</summary>
    public string? BloodPressure { get; init; }

    public string? CourseInHospital { get; init; }

    // Surgical Details — plain manual fields (no OT module yet).
    public string? ProcedureName { get; init; }
    public DateTime? ProcedureDateTime { get; init; }
    public string? PrimarySurgeon { get; init; }
    public string? AssistantSurgeons { get; init; }
    public string? Anaesthetist { get; init; }
    public string? Anaesthesia { get; init; }
    public string? ScrubNurse { get; init; }
    public string? SurgicalPosition { get; init; }
    public string? IntraOperativeFindings { get; init; }
    public string? OperativeNotes { get; init; }

    // Discharge Advice.
    public string? Diet { get; init; }
    public string? WoundCare { get; init; }
    public string? Activity { get; init; }
    public string? Physiotherapy { get; init; }
    public string? ReviewInstructions { get; init; }
    public string? EmergencyInstructions { get; init; }
    public string? ConditionAtDischarge { get; init; }

    /// <summary>What only the Obstetrics and Gynaecology forms ask for; null for none.</summary>
    public ObstetricsGynaecologyDetails? ObstetricsGynaecology { get; init; }

    /// <summary>The full medication list — replaces whatever was there before in one call
    /// (list-sync, no separate per-line CRUD). An empty list clears every medication line.
    /// </summary>
    public IReadOnlyList<DischargeMedicationRequest> Medications { get; init; } = [];
}

/// <summary>
/// Sign-off captured once, at Finalize — not a multi-step approval workflow (see
/// docs/DecisionLog.md). All three fields are optional: a hospital that only ever fills in
/// "Prepared By" still gets a valid, finalized summary.
/// </summary>
public record FinalizeDischargeSummaryRequest
{
    public Guid? PreparedByUserId { get; init; }
    public Guid? CheckedByUserId { get; init; }
    public Guid? ConsultantApprovedByUserId { get; init; }
}

/// <summary>
/// Deliberately carries only this aggregate's own authored content — no live-joined
/// Patient/Admission display fields (name, UHID, ward/bed, consultant, etc.). Per the
/// approved plan, those are fetched separately by the frontend from
/// GET /api/v1/patients/{id} and GET /api/v1/ipd/admissions/{id} at render time, never
/// duplicated here.
/// </summary>
public record DischargeSummaryResponse
{
    public Guid Id { get; init; }
    public Guid AdmissionId { get; init; }
    public Guid PatientId { get; init; }
    public DischargeSummaryStatus Status { get; init; }

    /// <summary>Whether it isn't locked for the caller (ADR-285): a draft, or finalized today, or on
    /// any day for an Admin or Super Admin. Saving still needs discharge-summary.edit.</summary>
    public bool CanEdit { get; init; }

    /// <summary>The form this summary is filled in and printed on, from the admission's
    /// department.</summary>
    public DischargeSummaryTemplate Template { get; init; }

    /// <summary>The forms to choose from when the department covers both Obstetrics and
    /// Gynaecology (ADR-284) — empty for every other. Template stays Standard until one is
    /// chosen.</summary>
    public IReadOnlyList<DischargeSummaryTemplate> TemplateChoices { get; init; } = [];

    public DischargeSummaryReportHeader ReportHeader { get; init; } = new();

    /// <summary>Pre-filled from Admission.FinalDiagnosis at Create time, independently
    /// editable from that point — see docs/DecisionLog.md.</summary>
    public string? FinalDiagnosis { get; init; }

    /// <summary>The "Procedure(s) Done" line under the diagnosis on the Orthopaedic form —
    /// separate from ProcedureName, which heads the surgical details.</summary>
    public string? ProceduresDone { get; init; }

    // Clinical.
    public string? ChiefComplaints { get; init; }
    public string? HistoryOfPresentingIllness { get; init; }
    public string? PastMedicalHistory { get; init; }
    public string? PastSurgicalHistory { get; init; }
    public string? FamilyHistory { get; init; }
    public string? PersonalHistory { get; init; }
    public string? DevelopmentalHistory { get; init; }
    public string? ImmunizationHistory { get; init; }

    // Examination.
    public string? GeneralExamination { get; init; }
    public string? HeadToFootExamination { get; init; }
    public string? CvsFindings { get; init; }
    public string? RsFindings { get; init; }
    public string? PaFindings { get; init; }
    public string? CnsFindings { get; init; }
    public string? LocalExamination { get; init; }
    public string? Gait { get; init; }

    // Vitals.
    public decimal? HeightCm { get; init; }
    public decimal? WeightKg { get; init; }
    public int? PulseRate { get; init; }
    public int? RespiratoryRate { get; init; }
    public decimal? TemperatureF { get; init; }
    public int? SpO2Percent { get; init; }
    public string? BloodPressure { get; init; }

    public string? CourseInHospital { get; init; }

    // Surgical Details.
    public string? ProcedureName { get; init; }
    public DateTime? ProcedureDateTime { get; init; }
    public string? PrimarySurgeon { get; init; }
    public string? AssistantSurgeons { get; init; }
    public string? Anaesthetist { get; init; }
    public string? Anaesthesia { get; init; }
    public string? ScrubNurse { get; init; }
    public string? SurgicalPosition { get; init; }
    public string? IntraOperativeFindings { get; init; }
    public string? OperativeNotes { get; init; }

    // Discharge Advice.
    public string? Diet { get; init; }
    public string? WoundCare { get; init; }
    public string? Activity { get; init; }
    public string? Physiotherapy { get; init; }
    public string? ReviewInstructions { get; init; }
    public string? EmergencyInstructions { get; init; }
    public string? ConditionAtDischarge { get; init; }

    public ObstetricsGynaecologyDetails ObstetricsGynaecology { get; init; } = new();

    public IReadOnlyList<DischargeMedicationResponse> Medications { get; init; } = [];

    public Guid? PreparedByUserId { get; init; }
    public Guid? CheckedByUserId { get; init; }
    public Guid? ConsultantApprovedByUserId { get; init; }
    public DateTime? FinalizedAt { get; init; }
    public Guid? FinalizedByUserId { get; init; }

    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

/// <summary>
/// AI-suggested values for a Draft discharge summary — never persisted by the call that produces
/// it; the form merges these into its own state and still saves through Update. Narrative fields
/// come from the AI provider; the vitals fields are copied verbatim from the admission's most
/// recent IPD vitals reading (no AI involved). Discharge medications are deliberately absent:
/// inpatient orders are not discharge prescriptions.
/// </summary>
public record DischargeSummaryDraftSuggestion
{
    public string? ChiefComplaints { get; init; }
    public string? HistoryOfPresentingIllness { get; init; }
    public string? CourseInHospital { get; init; }
    public string? ConditionAtDischarge { get; init; }
    public string? Diet { get; init; }
    public string? WoundCare { get; init; }
    public string? Activity { get; init; }
    public string? Physiotherapy { get; init; }
    public string? ReviewInstructions { get; init; }
    public string? EmergencyInstructions { get; init; }

    public decimal? HeightCm { get; init; }
    public decimal? WeightKg { get; init; }
    public int? PulseRate { get; init; }
    public int? RespiratoryRate { get; init; }
    public decimal? TemperatureF { get; init; }
    public int? SpO2Percent { get; init; }
    public string? BloodPressure { get; init; }
}
