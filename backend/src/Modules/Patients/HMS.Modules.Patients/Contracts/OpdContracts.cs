using HMS.Shared.Kernel;

namespace HMS.Modules.Patients.Contracts;

/// <summary>
/// One row of the OPD Patient List — one per PatientVisitConsultation, denormalized with
/// Patient/Department/Consultant/AppointmentType display fields the same way
/// HMS.Modules.IPD.Contracts.AdmissionResponse denormalizes Patient/Ward/Bed, resolved once per
/// request in OpdQueryService, not stored.
/// </summary>
public record OpdPatientListItem
{
    public Guid ConsultationId { get; init; }
    public Guid VisitId { get; init; }
    public Guid PatientId { get; init; }
    public string Uhid { get; init; } = string.Empty;
    public string PatientName { get; init; } = string.Empty;
    public string PhoneNumber { get; init; } = string.Empty;
    public int Age { get; init; }
    public Gender Gender { get; init; }
    public DateTime AppointmentTime { get; init; }
    public Guid? AppointmentTypeId { get; init; }
    public string? AppointmentTypeName { get; init; }
    public Guid DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public Guid ConsultantId { get; init; }
    public string ConsultantName { get; init; } = string.Empty;

    /// <summary>The consultation type chosen for this line when the visit was recorded
    /// ("Doctor's Consultation (In-house) - Priority", "Review Consultation"), for the OPD
    /// Patient List's Consultation Type column (ADR-184). Null when none was chosen.</summary>
    public Guid? ConsultationTypeId { get; init; }
    public string? ConsultationTypeName { get; init; }

    /// <summary>The line's OPD token (ADR-199), given when its consultation fee is paid — null
    /// before then and on visits from before tokens. TokenLabel reads "R-3" / "P-1".</summary>
    public OpdTokenQueue? TokenQueue { get; init; }
    public int? TokenNumber { get; init; }
    public string? TokenLabel { get; init; }

    public OpdConsultationStatus Status { get; init; }

    /// <summary>Set once the nightly day close auto-completed this line (ADR-110): Waiting/
    /// CheckedIn means the patient was never seen, InConsultation means the doctor's note may
    /// still be a draft to finish.</summary>
    public OpdConsultationStatus? AutoCompletedFrom { get; init; }
}

public class OpdPatientListQuery : PagedRequest
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? ConsultantId { get; set; }
    public OpdConsultationStatus? Status { get; set; }
}

/// <summary>The OPD Patient List's order, set by OpdPatientListQuery.Sort (docs/ApiStandards.md:
/// a field name, "-" for descending). Newest appointment first unless the list asks for oldest
/// first; any other value keeps the newest-first default.</summary>
public static class OpdPatientListSort
{
    public const string AppointmentTimeOldestFirst = "appointmentTime";
    public const string AppointmentTimeNewestFirst = "-appointmentTime";

    /// <summary>By OPD token (ADR-199): Priority then Regular, each by number.</summary>
    public const string Token = "token";

    public static bool IsOldestFirst(string? sort) =>
        string.Equals(sort?.Trim(), AppointmentTimeOldestFirst, StringComparison.OrdinalIgnoreCase);

    public static bool IsByToken(string? sort) =>
        string.Equals(sort?.Trim(), Token, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One row per consultant, for the OPD Consultation List tab — counts across every
/// consultation of theirs matching the query's date range/department, broken down by queue
/// status.</summary>
public record OpdConsultationSummaryItem
{
    public Guid ConsultantId { get; init; }
    public string ConsultantName { get; init; } = string.Empty;
    public Guid DepartmentId { get; init; }
    public string DepartmentName { get; init; } = string.Empty;
    public int TotalPatients { get; init; }
    public int Waiting { get; init; }
    public int InConsultation { get; init; }
    public int Completed { get; init; }

    /// <summary>The last OPD token this consultant has given in the range (ADR-199), per queue:
    /// "R-12" / "P-3", or null when none yet. Read for one day (the Front Desk dashboard's
    /// today), it is how many patients of each kind the doctor has had.</summary>
    public string? LastRegularTokenLabel { get; init; }
    public string? LastPriorityTokenLabel { get; init; }

    /// <summary>Denormalized from Masters' Consultant.AvailableDays/VisitStartTime/VisitEndTime
    /// (see that entity's own doc comment) so the receptionist can see at a glance when this
    /// consultant is normally available, without a separate lookup. Empty/null when the
    /// consultant hasn't had this set yet.</summary>
    public IReadOnlyList<string> AvailableDays { get; init; } = [];
    public TimeOnly? VisitStartTime { get; init; }
    public TimeOnly? VisitEndTime { get; init; }
    public TimeOnly? VisitStartTime2 { get; init; }
    public TimeOnly? VisitEndTime2 { get; init; }
}

public record OpdConsultationSummaryQuery
{
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? ConsultantId { get; init; }
}
