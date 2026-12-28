using FluentValidation;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.DischargeSummary.Application.Validators;

/// <summary>
/// Server-side validation — the authoritative check — mirroring the max lengths enforced by
/// DischargeSummaryConfiguration and simple sanity ranges for the vitals fields. Every field
/// is optional (a doctor fills sections in over time before Finalize), so nothing here uses
/// NotEmpty.
/// </summary>
internal class UpdateDischargeSummaryRequestValidator : AbstractValidator<UpdateDischargeSummaryRequest>
{
    public UpdateDischargeSummaryRequestValidator()
    {
        RuleFor(x => x.FinalDiagnosis).MaximumLength(2000);
        RuleFor(x => x.ProceduresDone).MaximumLength(2000);
        RuleFor(x => x.ReportHeader!).SetValidator(new DischargeSummaryReportHeaderValidator()).When(x => x.ReportHeader is not null);

        RuleFor(x => x.ChiefComplaints).MaximumLength(2000);
        RuleFor(x => x.HistoryOfPresentingIllness).MaximumLength(8000);
        RuleFor(x => x.PastMedicalHistory).MaximumLength(2000);
        RuleFor(x => x.PastSurgicalHistory).MaximumLength(2000);
        RuleFor(x => x.FamilyHistory).MaximumLength(2000);
        RuleFor(x => x.PersonalHistory).MaximumLength(2000);
        RuleFor(x => x.DevelopmentalHistory).MaximumLength(2000);
        RuleFor(x => x.ImmunizationHistory).MaximumLength(2000);

        RuleFor(x => x.GeneralExamination).MaximumLength(2000);
        RuleFor(x => x.HeadToFootExamination).MaximumLength(2000);
        RuleFor(x => x.CvsFindings).MaximumLength(1000);
        RuleFor(x => x.RsFindings).MaximumLength(1000);
        RuleFor(x => x.PaFindings).MaximumLength(1000);
        RuleFor(x => x.CnsFindings).MaximumLength(1000);
        RuleFor(x => x.LocalExamination).MaximumLength(2000);
        RuleFor(x => x.Gait).MaximumLength(500);

        RuleFor(x => x.HeightCm).InclusiveBetween(0, 300).When(x => x.HeightCm.HasValue);
        RuleFor(x => x.WeightKg).InclusiveBetween(0, 500).When(x => x.WeightKg.HasValue);
        RuleFor(x => x.PulseRate).InclusiveBetween(0, 300).When(x => x.PulseRate.HasValue);
        RuleFor(x => x.RespiratoryRate).InclusiveBetween(0, 150).When(x => x.RespiratoryRate.HasValue);
        RuleFor(x => x.TemperatureF).InclusiveBetween(70, 115).When(x => x.TemperatureF.HasValue);
        RuleFor(x => x.SpO2Percent).InclusiveBetween(0, 100).When(x => x.SpO2Percent.HasValue);
        RuleFor(x => x.BloodPressure).MaximumLength(20)
            .Must(BloodPressureFormat.IsValidOrEmpty).WithMessage(BloodPressureFormat.Message);

        RuleFor(x => x.CourseInHospital).MaximumLength(8000);

        RuleFor(x => x.ProcedureName).MaximumLength(500);
        RuleFor(x => x.PrimarySurgeon).MaximumLength(500);
        RuleFor(x => x.AssistantSurgeons).MaximumLength(1000);
        RuleFor(x => x.Anaesthetist).MaximumLength(500);
        RuleFor(x => x.Anaesthesia).MaximumLength(500);
        RuleFor(x => x.ScrubNurse).MaximumLength(500);
        RuleFor(x => x.SurgicalPosition).MaximumLength(500);
        RuleFor(x => x.IntraOperativeFindings).MaximumLength(8000);
        RuleFor(x => x.OperativeNotes).MaximumLength(8000);

        RuleFor(x => x.Diet).MaximumLength(2000);
        RuleFor(x => x.WoundCare).MaximumLength(2000);
        RuleFor(x => x.Activity).MaximumLength(2000);
        RuleFor(x => x.Physiotherapy).MaximumLength(2000);
        RuleFor(x => x.ReviewInstructions).MaximumLength(2000);
        RuleFor(x => x.EmergencyInstructions).MaximumLength(2000);
        RuleFor(x => x.ConditionAtDischarge).MaximumLength(2000);

        RuleFor(x => x.Template).IsInEnum();
        RuleFor(x => x.ObstetricsGynaecology!).SetValidator(new ObstetricsGynaecologyDetailsValidator()).When(x => x.ObstetricsGynaecology is not null);

        RuleForEach(x => x.Medications).SetValidator(new DischargeMedicationRequestValidator());
    }
}

/// <summary>The header is stored as one jsonb value, so these are the only length limits it has.</summary>
internal class DischargeSummaryReportHeaderValidator : AbstractValidator<DischargeSummaryReportHeader>
{
    public DischargeSummaryReportHeaderValidator()
    {
        RuleFor(x => x.PatientName).MaximumLength(200);
        RuleFor(x => x.Uhid).MaximumLength(50);
        RuleFor(x => x.Address).MaximumLength(1000);
        RuleFor(x => x.AgeGender).MaximumLength(100);
        RuleFor(x => x.DateOfAdmission).MaximumLength(100);
        RuleFor(x => x.WardBed).MaximumLength(200);
        RuleFor(x => x.Consultant).MaximumLength(200);
        RuleFor(x => x.DateOfDischarge).MaximumLength(100);
        RuleFor(x => x.ReferralDoctor).MaximumLength(200);
        RuleFor(x => x.DischargeStatus).MaximumLength(200);
        RuleFor(x => x.DrugAllergy).MaximumLength(1000);
        RuleFor(x => x.Age).MaximumLength(100);
        RuleFor(x => x.HusbandName).MaximumLength(200);
        RuleFor(x => x.IpNumber).MaximumLength(50);
        RuleFor(x => x.ContactNumber).MaximumLength(100);
        RuleFor(x => x.BloodGroup).MaximumLength(50);
    }
}

/// <summary>Stored as one jsonb value too, so its limits are only here (ADR-284).</summary>
internal class ObstetricsGynaecologyDetailsValidator : AbstractValidator<ObstetricsGynaecologyDetails>
{
    internal const int MaxPreviousDeliveries = 20;

    public ObstetricsGynaecologyDetailsValidator()
    {
        RuleFor(x => x.Indication).MaximumLength(2000);
        RuleFor(x => x.AntenatalHistory).MaximumLength(4000);
        RuleFor(x => x.MedicineOnAdmission).MaximumLength(2000);
        RuleFor(x => x.MenstrualCycles).MaximumLength(500);
        RuleFor(x => x.Hmb).MaximumLength(500);
        RuleFor(x => x.Dysmenorrhoea).MaximumLength(500);
        RuleFor(x => x.Lmp).MaximumLength(100);
        RuleFor(x => x.Pmp).MaximumLength(100);
        RuleFor(x => x.Edc).MaximumLength(100);
        RuleFor(x => x.MaritalHistory).MaximumLength(1000);
        RuleFor(x => x.ObstetricHistory).MaximumLength(2000);
        RuleFor(x => x.PsFindings).MaximumLength(2000);
        RuleFor(x => x.PvFindings).MaximumLength(2000);
        RuleFor(x => x.Investigations).MaximumLength(4000);
        RuleFor(x => x.TreatmentGiven).MaximumLength(4000);
        RuleFor(x => x.HbAtDischarge).MaximumLength(50);
        RuleFor(x => x.BpAtDischarge).MaximumLength(50);
        RuleFor(x => x.DischargeAdvice).MaximumLength(4000);

        RuleFor(x => x.PreviousDeliveries).NotNull()
            .Must(rows => rows is null || rows.Count <= MaxPreviousDeliveries)
            .WithMessage($"No more than {MaxPreviousDeliveries} previous deliveries can be entered.");
        RuleForEach(x => x.PreviousDeliveries).NotNull().ChildRules(row =>
        {
            row.RuleFor(x => x.Year).MaximumLength(50);
            row.RuleFor(x => x.GestationalAge).MaximumLength(100);
            row.RuleFor(x => x.ModeOfDelivery).MaximumLength(200);
            row.RuleFor(x => x.Indication).MaximumLength(500);
            row.RuleFor(x => x.BabyDetails).MaximumLength(500);
        });
    }
}

/// <summary>
/// Mirrors DischargeMedicationConfiguration's column max lengths. DrugName/Dose/Route are
/// the only required fields on a line — the four per-time-of-day quantities and
/// DurationDays default to 0 in the DTO if omitted, which is a legitimate (if unusual) line
/// (e.g. a "stop this drug" entry), so they're bounded to non-negative rather than required.
/// </summary>
internal class DischargeMedicationRequestValidator : AbstractValidator<HMS.Modules.DischargeSummary.Contracts.DischargeMedicationRequest>
{
    public DischargeMedicationRequestValidator()
    {
        RuleFor(x => x.DrugName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Dose).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Route).NotEmpty().MaximumLength(100);
        RuleFor(x => x.MorningQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.NoonQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.EveningQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.NightQty).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DurationDays).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Frequency).MaximumLength(100);
        RuleFor(x => x.Quantity).MaximumLength(50);
    }
}
