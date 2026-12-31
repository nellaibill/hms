using System.Text.Json;
using System.Text.Json.Serialization;
using HMS.Modules.DischargeSummary.Contracts;

namespace HMS.Modules.DischargeSummary.Application.Mapping;

/// <summary>Reads and writes DischargeSummary.ObstetricsGynaecologyJson.</summary>
internal static class ObstetricsGynaecologySerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Null when nothing is filled in, so a summary on any other form stores nothing. Text
    /// is trimmed, blank is not stored, and rows of the deliveries table left empty are dropped.</summary>
    public static string? Serialize(ObstetricsGynaecologyDetails? details)
    {
        if (details is null) return null;

        var deliveries = details.PreviousDeliveries.Select(Clean).Where(row => row != new PreviousDelivery()).ToList();
        var clean = new ObstetricsGynaecologyDetails
        {
            Indication = Clean(details.Indication),
            AntenatalHistory = Clean(details.AntenatalHistory),
            MedicineOnAdmission = Clean(details.MedicineOnAdmission),
            MenstrualCycles = Clean(details.MenstrualCycles),
            Hmb = Clean(details.Hmb),
            Dysmenorrhoea = Clean(details.Dysmenorrhoea),
            Lmp = Clean(details.Lmp),
            Pmp = Clean(details.Pmp),
            Edc = Clean(details.Edc),
            MaritalHistory = Clean(details.MaritalHistory),
            ObstetricHistory = Clean(details.ObstetricHistory),
            PreviousDeliveries = deliveries,
            PsFindings = Clean(details.PsFindings),
            PvFindings = Clean(details.PvFindings),
            Investigations = Clean(details.Investigations),
            TreatmentGiven = Clean(details.TreatmentGiven),
            HbAtDischarge = Clean(details.HbAtDischarge),
            BpAtDischarge = Clean(details.BpAtDischarge),
            DischargeAdvice = Clean(details.DischargeAdvice),
        };

        var isEmpty = deliveries.Count == 0 && clean with { PreviousDeliveries = Empty.PreviousDeliveries } == Empty;
        return isEmpty ? null : JsonSerializer.Serialize(clean, Options);
    }

    public static ObstetricsGynaecologyDetails Deserialize(string? json)
        => string.IsNullOrEmpty(json) ? Empty : JsonSerializer.Deserialize<ObstetricsGynaecologyDetails>(json, Options) ?? Empty;

    private static readonly ObstetricsGynaecologyDetails Empty = new();

    private static PreviousDelivery Clean(PreviousDelivery row) => new()
    {
        Year = Clean(row.Year),
        GestationalAge = Clean(row.GestationalAge),
        ModeOfDelivery = Clean(row.ModeOfDelivery),
        Indication = Clean(row.Indication),
        BabyDetails = Clean(row.BabyDetails),
    };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
