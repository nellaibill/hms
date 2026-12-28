using HMS.Modules.DischargeSummary.Application.Mapping;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.DischargeSummary.Domain;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.OpdConsultation.Application;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>
/// Gathers what the hospital already has on record for a new Orthopaedic discharge summary
/// (ADR-283): the admission itself, its vitals and completed procedures, the OPD consultation that
/// led to it, and who referred the patient. Everything is a starting point the doctor edits, so
/// nothing is guessed: what isn't on record stays blank. Inpatient medication orders are left out
/// on purpose — they are not discharge prescriptions.
/// </summary>
internal interface IOrthopaedicPrefillService
{
    Task<DischargeSummaryPrefill> BuildAsync(AdmissionResponse admission, CancellationToken cancellationToken);
}

internal class OrthopaedicPrefillService : IOrthopaedicPrefillService
{
    /// <summary>How far before the admission an OPD consultation can be and still be taken as the
    /// one that led to it — long enough for a planned surgery, short enough to leave out an old
    /// problem.</summary>
    internal const int OpdConsultationMaxAgeDays = 90;

    private readonly IVitalsReadingService _vitalsReadingService;
    private readonly IDoctorOrderService _doctorOrderService;
    private readonly IOpdConsultationService _opdConsultationService;
    private readonly IPatientVisitService _patientVisitService;

    public OrthopaedicPrefillService(
        IVitalsReadingService vitalsReadingService,
        IDoctorOrderService doctorOrderService,
        IOpdConsultationService opdConsultationService,
        IPatientVisitService patientVisitService)
    {
        _vitalsReadingService = vitalsReadingService;
        _doctorOrderService = doctorOrderService;
        _opdConsultationService = opdConsultationService;
        _patientVisitService = patientVisitService;
    }

    public async Task<DischargeSummaryPrefill> BuildAsync(AdmissionResponse admission, CancellationToken cancellationToken)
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
                BloodPressure = reading is { BloodPressureSystolic: not null, BloodPressureDiastolic: not null }
                    ? $"{reading.BloodPressureSystolic}/{reading.BloodPressureDiastolic}"
                    : null,
            }
            : prefill with
            {
                PulseRate = opdNote?.PulseRate,
                TemperatureF = opdNote?.TemperatureF,
                SpO2Percent = opdNote?.SpO2Percent,
                BloodPressure = opdNote?.BloodPressure,
            };
    }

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
