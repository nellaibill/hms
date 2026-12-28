using System.Text.RegularExpressions;
using HMS.Modules.DischargeSummary.Application.Mapping;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.DischargeSummary.Domain;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.OpdConsultation.Application;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>
/// Gathers what the hospital already has on record for a new discharge summary on a department's
/// own form (ADR-283, ADR-284): the admission itself, its vitals and completed procedures, the OPD
/// consultation that led to it, and who referred the patient. Everything is a starting point the
/// doctor edits, so nothing is guessed: what isn't on record stays blank. Inpatient medication
/// orders are never taken for discharge medications — they are not discharge prescriptions.
/// </summary>
internal interface IDischargeSummaryPrefillService
{
    Task<DischargeSummaryPrefill> BuildOrthopaedicAsync(AdmissionResponse admission, CancellationToken cancellationToken);

    /// <summary>The same for the Obstetrics and the Gynaecology form, plus the admission's
    /// medication orders (their "Treatment Given") and verified lab tests.</summary>
    Task<DischargeSummaryPrefill> BuildObstetricsGynaecologyAsync(AdmissionResponse admission, CancellationToken cancellationToken);
}

internal partial class DischargeSummaryPrefillService : IDischargeSummaryPrefillService
{
    /// <summary>How far before the admission an OPD consultation can be and still be taken as the
    /// one that led to it — long enough for a planned surgery, short enough to leave out an old
    /// problem.</summary>
    internal const int OpdConsultationMaxAgeDays = 90;

    private readonly IVitalsReadingService _vitalsReadingService;
    private readonly IDoctorOrderService _doctorOrderService;
    private readonly IOpdConsultationService _opdConsultationService;
    private readonly IPatientVisitService _patientVisitService;
    private readonly IMedicationOrderService _medicationOrderService;
    private readonly IIPDLabOrderService _labOrderService;

    public DischargeSummaryPrefillService(
        IVitalsReadingService vitalsReadingService,
        IDoctorOrderService doctorOrderService,
        IOpdConsultationService opdConsultationService,
        IPatientVisitService patientVisitService,
        IMedicationOrderService medicationOrderService,
        IIPDLabOrderService labOrderService)
    {
        _vitalsReadingService = vitalsReadingService;
        _doctorOrderService = doctorOrderService;
        _opdConsultationService = opdConsultationService;
        _patientVisitService = patientVisitService;
        _medicationOrderService = medicationOrderService;
        _labOrderService = labOrderService;
    }

    public async Task<DischargeSummaryPrefill> BuildOrthopaedicAsync(AdmissionResponse admission, CancellationToken cancellationToken)
    {
        // Sequential on purpose: services of one module share one scoped DbContext.
        var vitals = ValueOrEmpty(await _vitalsReadingService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var orders = ValueOrEmpty(await _doctorOrderService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var opdNote = await FindOpdNoteAsync(admission, cancellationToken);
        var referralDoctor = await FindReferralDoctorAsync(admission, cancellationToken);

        var newestFirst = vitals.OrderByDescending(v => v.RecordedAt).ToList();
        // One reading, not a mix: a pulse from one day beside a blood pressure from another would
        // read as a single set of observations.
        var reading = newestFirst.FirstOrDefault(HasObservation);
        // Height and weight are usually taken once, at admission, so they come from any reading.
        var prefill = new DischargeSummaryPrefill
        {
            ReportHeaderJson = ReportHeaderSerializer.Serialize(new DischargeSummaryReportHeader { ReferralDoctor = referralDoctor }),
            ProceduresDone = Fit(CompletedProcedures(orders), 2000),
            ChiefComplaints = Fit(FirstFilled(opdNote?.PresentingComplaints, admission.ReasonForAdmission), 2000),
            HistoryOfPresentingIllness = Fit(opdNote?.ClinicalHistory, 8000),
            GeneralExamination = Fit(opdNote?.ExaminationFindings, 2000),
            HeightCm = newestFirst.FirstOrDefault(v => v.HeightCm is not null)?.HeightCm ?? opdNote?.HeightCm,
            WeightKg = newestFirst.FirstOrDefault(v => v.WeightKg is not null)?.WeightKg ?? opdNote?.WeightKg,
            CourseInHospital = Fit(admission.DischargeNotes, 8000),
            ReviewInstructions = Fit(admission.FollowUpAdvice, 2000),
        };

        return reading is not null
            ? prefill with
            {
                PulseRate = reading.PulseRate,
                RespiratoryRate = reading.RespiratoryRate,
                TemperatureF = reading.TemperatureF,
                SpO2Percent = reading.SpO2Percent,
                BloodPressure = BloodPressureOf(reading),
            }
            : prefill with
            {
                PulseRate = opdNote?.PulseRate,
                TemperatureF = opdNote?.TemperatureF,
                SpO2Percent = opdNote?.SpO2Percent,
                BloodPressure = opdNote?.BloodPressure,
            };
    }

    public async Task<DischargeSummaryPrefill> BuildObstetricsGynaecologyAsync(AdmissionResponse admission, CancellationToken cancellationToken)
    {
        var vitals = ValueOrEmpty(await _vitalsReadingService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var orders = ValueOrEmpty(await _doctorOrderService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var medications = ValueOrEmpty(await _medicationOrderService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var labOrders = ValueOrEmpty(await _labOrderService.GetByAdmissionIdAsync(admission.Id, cancellationToken));
        var opdNote = await FindOpdNoteAsync(admission, cancellationToken);

        // These forms have two sets of vitals: Clinical Examination is the patient as she came in,
        // Condition at Discharge as she left. A single reading is the first, never both.
        var readings = vitals.OrderBy(v => v.RecordedAt).ToList();
        var onAdmission = readings.FirstOrDefault(v => v.PulseRate is not null || BloodPressureOf(v) is not null);
        var atDischarge = readings.LastOrDefault(v => v != onAdmission && BloodPressureOf(v) is not null);
        var verifiedTests = labOrders.SelectMany(o => o.Items).Where(i => i.Status == LabOrderItemStatus.Verified).ToList();

        return new DischargeSummaryPrefill
        {
            ProceduresDone = Fit(CompletedProcedures(orders), 2000),
            // One "history" box on these forms holds what others split into complaints and history.
            HistoryOfPresentingIllness = Fit(
                JoinFilled(FirstFilled(opdNote?.PresentingComplaints, admission.ReasonForAdmission), opdNote?.ClinicalHistory), 8000),
            GeneralExamination = Fit(opdNote?.ExaminationFindings, 2000),
            PulseRate = onAdmission is null ? opdNote?.PulseRate : onAdmission.PulseRate,
            BloodPressure = onAdmission is null ? opdNote?.BloodPressure : BloodPressureOf(onAdmission),
            CourseInHospital = Fit(admission.DischargeNotes, 8000),
            ReviewInstructions = Fit(admission.FollowUpAdvice, 2000),
            ObstetricsGynaecologyJson = ObstetricsGynaecologySerializer.Serialize(new ObstetricsGynaecologyDetails
            {
                Investigations = Fit(
                    string.Join(", ", verifiedTests.Select(t => t.TestName.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)), 4000),
                TreatmentGiven = Fit(TreatmentGiven(medications, admission), 4000),
                HbAtDischarge = Fit(LatestHaemoglobin(verifiedTests), 50),
                BpAtDischarge = atDischarge is null ? null : BloodPressureOf(atDischarge),
            }),
        };
    }

    /// <summary>"1. Inj. Cefoperazone 1g IV 1-0-1 x 5 days", one line per order as on the form.
    /// The days are left off an order with no end on record.</summary>
    private static string TreatmentGiven(IReadOnlyList<MedicationOrderResponse> orders, AdmissionResponse admission)
        => string.Join('\n', orders
            .OrderBy(o => o.StartDate).ThenBy(o => o.OrderedAt)
            .Select((order, index) =>
            {
                var line = $"{index + 1}. {string.Join(' ', new[] { order.DrugName, order.Dose, order.Route, order.Frequency }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()))}";
                return DaysGiven(order, admission) is { } days ? $"{line} x {days} {(days == 1 ? "day" : "days")}" : line;
            }));

    private static int? DaysGiven(MedicationOrderResponse order, AdmissionResponse admission)
    {
        if ((order.DiscontinuedAt ?? order.EndDate) is not { } end) return null;

        // An order written to run past the discharge stopped being given then.
        if (admission.DischargeDateTime is { } left && left < end) end = left;
        var days = HospitalTimeZone.DateAt(end).DayNumber - HospitalTimeZone.DateAt(order.StartDate).DayNumber + 1;
        return days > 0 ? days : null;
    }

    private static string? LatestHaemoglobin(IEnumerable<LabOrderItemResponse> verifiedTests)
        => verifiedTests
            .OrderByDescending(t => t.VerifiedAt)
            .SelectMany(t => t.Parameters)
            .FirstOrDefault(p => HaemoglobinName().IsMatch(p.ParameterName) && !string.IsNullOrWhiteSpace(p.ResultValue))
            ?.ResultValue.Trim();

    /// <summary>The haemoglobin itself, not HbA1c, HBsAg or "Mean corpuscular haemoglobin".</summary>
    [GeneratedRegex(@"^\s*(ha?emoglobin|hb)\s*(\(\s*hb\s*\)|%)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HaemoglobinName();

    private static string? BloodPressureOf(VitalsReadingResponse reading)
        => reading is { BloodPressureSystolic: not null, BloodPressureDiastolic: not null }
            ? $"{reading.BloodPressureSystolic}/{reading.BloodPressureDiastolic}"
            : null;

    private static string JoinFilled(params string?[] values)
        => string.Join('\n', values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()));

    /// <summary>The latest consultation in the admission's own department, up to the day of
    /// admission. One in another department is about something else, and one after it is a
    /// follow-up.</summary>
    private async Task<OpdConsultationNoteResponse?> FindOpdNoteAsync(AdmissionResponse admission, CancellationToken cancellationToken)
    {
        var admittedOn = HospitalTimeZone.DateAt(admission.AdmissionDateTime);
        var earliest = admittedOn.AddDays(-OpdConsultationMaxAgeDays);

        return ValueOrEmpty(await _opdConsultationService.GetByPatientIdAsync(admission.PatientId, cancellationToken))
            .Where(c => c.Header.DepartmentId == admission.DepartmentId && HasContent(c.Note))
            .Where(c => HospitalTimeZone.DateAt(c.Header.AppointmentTime) is var day && day >= earliest && day <= admittedOn)
            .OrderByDescending(c => c.Header.AppointmentTime)
            .FirstOrDefault()?.Note;
    }

    private async Task<string?> FindReferralDoctorAsync(AdmissionResponse admission, CancellationToken cancellationToken)
    {
        if (admission.VisitId is not { } visitId) return null;

        var visit = await _patientVisitService.GetByIdAsync(admission.PatientId, visitId, cancellationToken);
        return visit.IsSuccess && visit.Value is { IsReferred: true, ReferredBy: ReferralSource.Doctor } referred
            && !string.IsNullOrWhiteSpace(referred.ReferralName)
                ? referred.ReferralName
                : null;
    }

    private static string? CompletedProcedures(IReadOnlyList<DoctorOrderResponse> orders)
        => string.Join('\n', orders
            .Where(o => o is { OrderType: DoctorOrderType.Procedure, Status: DoctorOrderStatus.Completed })
            .OrderBy(o => o.CompletedAt ?? o.OrderedAt)
            .Select(o => o.Description.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase));

    private static bool HasObservation(VitalsReadingResponse v)
        => v.PulseRate is not null || v.RespiratoryRate is not null || v.TemperatureF is not null || v.SpO2Percent is not null
            || v is { BloodPressureSystolic: not null, BloodPressureDiastolic: not null };

    private static bool HasContent(OpdConsultationNoteResponse note)
        => FirstFilled(note.PresentingComplaints, note.ClinicalHistory, note.ExaminationFindings, note.BloodPressure) is not null
            || note.HeightCm is not null || note.WeightKg is not null || note.PulseRate is not null
            || note.TemperatureF is not null || note.SpO2Percent is not null;

    private static string? FirstFilled(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>Text too long for its field is left out rather than cut: half a clinical sentence
    /// can read as a different finding.</summary>
    private static string? Fit(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value) || value.Trim().Length > maxLength ? null : value.Trim();

    private static IReadOnlyList<T> ValueOrEmpty<T>(Result<IReadOnlyList<T>> result) => result.IsSuccess ? result.Value! : [];
}
