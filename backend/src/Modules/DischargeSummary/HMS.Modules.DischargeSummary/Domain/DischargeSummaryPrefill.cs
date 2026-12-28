namespace HMS.Modules.DischargeSummary.Domain;

/// <summary>What a new draft on a department's own form starts with, gathered from the patient's
/// existing records by Application.DischargeSummaryPrefillService (ADR-283, ADR-284). Anything not
/// on record stays null.</summary>
internal record DischargeSummaryPrefill
{
    public string? ReportHeaderJson { get; init; }
    public string? ObstetricsGynaecologyJson { get; init; }
    public string? ProceduresDone { get; init; }
    public string? ChiefComplaints { get; init; }
    public string? HistoryOfPresentingIllness { get; init; }
    public string? GeneralExamination { get; init; }
    public decimal? HeightCm { get; init; }
    public decimal? WeightKg { get; init; }
    public int? PulseRate { get; init; }
    public int? RespiratoryRate { get; init; }
    public decimal? TemperatureF { get; init; }
    public int? SpO2Percent { get; init; }
    public string? BloodPressure { get; init; }
    public string? CourseInHospital { get; init; }
    public string? ReviewInstructions { get; init; }
}
