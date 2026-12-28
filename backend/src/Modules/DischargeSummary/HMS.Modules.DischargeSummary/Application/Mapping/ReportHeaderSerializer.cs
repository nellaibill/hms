using System.Text.Json;
using System.Text.Json.Serialization;
using HMS.Modules.DischargeSummary.Contracts;

namespace HMS.Modules.DischargeSummary.Application.Mapping;

/// <summary>Reads and writes DischargeSummary.ReportHeaderJson.</summary>
internal static class ReportHeaderSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly DischargeSummaryReportHeader Empty = new();

    /// <summary>Null when nothing was typed over the records. Text is trimmed but an emptied field
    /// stays "", so a detail the doctor cleared stays off the printout.</summary>
    public static string? Serialize(DischargeSummaryReportHeader? header)
    {
        if (header is null) return null;

        var trimmed = new DischargeSummaryReportHeader
        {
            PatientName = header.PatientName?.Trim(),
            Uhid = header.Uhid?.Trim(),
            Address = header.Address?.Trim(),
            AgeGender = header.AgeGender?.Trim(),
            DateOfAdmission = header.DateOfAdmission?.Trim(),
            WardBed = header.WardBed?.Trim(),
            Consultant = header.Consultant?.Trim(),
            DateOfDischarge = header.DateOfDischarge?.Trim(),
            ReferralDoctor = header.ReferralDoctor?.Trim(),
            DischargeStatus = header.DischargeStatus?.Trim(),
            DrugAllergy = header.DrugAllergy?.Trim(),
            Age = header.Age?.Trim(),
            HusbandName = header.HusbandName?.Trim(),
            IpNumber = header.IpNumber?.Trim(),
            ContactNumber = header.ContactNumber?.Trim(),
            BloodGroup = header.BloodGroup?.Trim(),
        };

        return trimmed == Empty ? null : JsonSerializer.Serialize(trimmed, Options);
    }

    public static DischargeSummaryReportHeader Deserialize(string? json)
        => string.IsNullOrEmpty(json) ? Empty : JsonSerializer.Deserialize<DischargeSummaryReportHeader>(json, Options) ?? Empty;
}
