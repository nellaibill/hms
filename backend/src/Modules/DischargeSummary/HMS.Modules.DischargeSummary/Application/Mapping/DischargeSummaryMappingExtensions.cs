using HMS.Modules.DischargeSummary.Contracts;

namespace HMS.Modules.DischargeSummary.Application.Mapping;

/// <summary>
/// Manual entity-to-DTO mapping. A single entity doesn't justify a mapping library
/// (Mapster/AutoMapper) at MVP scale — see docs/DecisionLog.md ADR-003.
/// </summary>
internal static class DischargeSummaryMappingExtensions
{
    public static DischargeSummaryResponse ToResponse(
        this Domain.DischargeSummary summary, IReadOnlyList<DischargeSummaryTemplate> forms, bool canEdit) => new()
    {
        Id = summary.Id,
        AdmissionId = summary.AdmissionId,
        PatientId = summary.PatientId,
        Status = summary.Status,
        CanEdit = canEdit,
        Template = DischargeSummaryTemplateResolver.Pick(forms, summary.ChosenTemplate),
        TemplateChoices = forms.Count > 1 ? forms : [],
        ReportHeader = ReportHeaderSerializer.Deserialize(summary.ReportHeaderJson),
        FinalDiagnosis = summary.FinalDiagnosis,
        ProceduresDone = summary.ProceduresDone,
        ChiefComplaints = summary.ChiefComplaints,
        HistoryOfPresentingIllness = summary.HistoryOfPresentingIllness,
        PastMedicalHistory = summary.PastMedicalHistory,
        PastSurgicalHistory = summary.PastSurgicalHistory,
        FamilyHistory = summary.FamilyHistory,
        PersonalHistory = summary.PersonalHistory,
        DevelopmentalHistory = summary.DevelopmentalHistory,
        ImmunizationHistory = summary.ImmunizationHistory,
        GeneralExamination = summary.GeneralExamination,
        HeadToFootExamination = summary.HeadToFootExamination,
        CvsFindings = summary.CvsFindings,
        RsFindings = summary.RsFindings,
        PaFindings = summary.PaFindings,
        CnsFindings = summary.CnsFindings,
        LocalExamination = summary.LocalExamination,
        Gait = summary.Gait,
        HeightCm = summary.HeightCm,
        WeightKg = summary.WeightKg,
        PulseRate = summary.PulseRate,
        RespiratoryRate = summary.RespiratoryRate,
        TemperatureF = summary.TemperatureF,
        SpO2Percent = summary.SpO2Percent,
        BloodPressure = summary.BloodPressure,
        CourseInHospital = summary.CourseInHospital,
        ProcedureName = summary.ProcedureName,
        ProcedureDateTime = summary.ProcedureDateTime,
        PrimarySurgeon = summary.PrimarySurgeon,
        AssistantSurgeons = summary.AssistantSurgeons,
        Anaesthetist = summary.Anaesthetist,
        Anaesthesia = summary.Anaesthesia,
        ScrubNurse = summary.ScrubNurse,
        SurgicalPosition = summary.SurgicalPosition,
        IntraOperativeFindings = summary.IntraOperativeFindings,
        OperativeNotes = summary.OperativeNotes,
        Diet = summary.Diet,
        WoundCare = summary.WoundCare,
        Activity = summary.Activity,
        Physiotherapy = summary.Physiotherapy,
        ReviewInstructions = summary.ReviewInstructions,
        EmergencyInstructions = summary.EmergencyInstructions,
        ConditionAtDischarge = summary.ConditionAtDischarge,
        ObstetricsGynaecology = ObstetricsGynaecologySerializer.Deserialize(summary.ObstetricsGynaecologyJson),
        Medications = summary.Medications
            .OrderBy(m => m.SortOrder)
            .Select(m => new DischargeMedicationResponse
            {
                Id = m.Id,
                SortOrder = m.SortOrder,
                DrugName = m.DrugName,
                Dose = m.Dose,
                Route = m.Route,
                MorningQty = m.MorningQty,
                NoonQty = m.NoonQty,
                EveningQty = m.EveningQty,
                NightQty = m.NightQty,
                DurationDays = m.DurationDays,
                FoodInstruction = m.FoodInstruction,
                Frequency = m.Frequency,
                Quantity = m.Quantity,
            })
            .ToList(),
        PreparedByUserId = summary.PreparedByUserId,
        CheckedByUserId = summary.CheckedByUserId,
        ConsultantApprovedByUserId = summary.ConsultantApprovedByUserId,
        FinalizedAt = summary.FinalizedAt,
        FinalizedByUserId = summary.FinalizedByUserId,
        CreatedAt = summary.CreatedAt,
        UpdatedAt = summary.UpdatedAt,
    };
}
