using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.IPD.Contracts;

public record CreateAdmissionRequest
{
    public Guid PatientId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid ConsultantId { get; init; }
    public Guid WardId { get; init; }
    public Guid BedId { get; init; }
    public DateTime? AdmissionDateTime { get; init; }
    public AdmissionType AdmissionType { get; init; }
    public string ReasonForAdmission { get; init; } = string.Empty;

    /// <summary>The patient's IP/Day Care/Observation/Emergency visit this admission is for —
    /// optional (a direct IPD admission has none). Its IP No is issued once an advance is paid
    /// on this admission (ADR-104). Must be this patient's, not an OP visit, and not already
    /// linked to another admission.</summary>
    public Guid? VisitId { get; init; }
}

// PatientId/WardId/BedId are intentionally absent — the patient can't be changed after
// admission, and ward/bed moves go through the dedicated transfer-bed workflow instead.
public record UpdateAdmissionRequest
{
    public Guid DepartmentId { get; init; }
    public Guid ConsultantId { get; init; }
    public AdmissionType AdmissionType { get; init; }
    public string ReasonForAdmission { get; init; } = string.Empty;
}

public record TransferBedRequest
{
    public Guid NewWardId { get; init; }
    public Guid NewBedId { get; init; }
    public string? TransferReason { get; init; }
}

/// <summary>Raises a Requested admission — no ward/bed chosen yet (see Admission.CreateRequest).
/// Typically filed from OPD once a consultant decides a patient needs to be admitted.</summary>
public record RequestAdmissionRequest
{
    public Guid PatientId { get; init; }
    public Guid DepartmentId { get; init; }
    public Guid ConsultantId { get; init; }
    public AdmissionType AdmissionType { get; init; }
    public string ReasonForAdmission { get; init; } = string.Empty;
    public DateTime? RequestedDateTime { get; init; }
}

/// <summary>Fulfils a Requested admission once IPD has picked a ward/bed for the patient — see
/// Admission.AssignBed.</summary>
public record AssignBedRequest
{
    public Guid WardId { get; init; }
    public Guid BedId { get; init; }
    public DateTime? AdmissionDateTime { get; init; }
}

public record DischargeAdmissionRequest
{
    public DateTime DischargeDateTime { get; init; }
    public DischargeType DischargeType { get; init; }
    public string? FinalDiagnosis { get; init; }
    public string? DischargeNotes { get; init; }
    public string? FollowUpAdvice { get; init; }
}

/// <summary>
/// Denormalizes a handful of Patients/Masters/Ward/Bed display fields (Uhid, PatientName,
/// Age, Gender, WardName, BedNumber, ConsultantName) so admission-list/dashboard consumers
/// don't need N extra round-trips per row — resolved once per request in AdmissionService,
/// not stored.
/// </summary>
public record AdmissionResponse
{
    public Guid Id { get; init; }
    public string AdmissionNumber { get; init; } = string.Empty;

    public Guid PatientId { get; init; }
    public string Uhid { get; init; } = string.Empty;
    public string PatientName { get; init; } = string.Empty;
    public int Age { get; init; }
    public string Gender { get; init; } = string.Empty;
    /// <summary>The patient's address, printed on the IP label (ADR-273); null when the patient's
    /// record can't be read.</summary>
    public AddressResponse? PatientAddress { get; init; }

    public Guid DepartmentId { get; init; }
    public Guid ConsultantId { get; init; }
    public string ConsultantName { get; init; } = string.Empty;

    /// <summary>Null while Status is Requested — no ward/bed has been chosen yet.
    /// WardName/BedNumber stay empty strings (not null) in that case, matching every other
    /// "resolved display name" field in this response.</summary>
    public Guid? WardId { get; init; }
    public string WardName { get; init; } = string.Empty;
    public Guid? BedId { get; init; }
    public string BedNumber { get; init; } = string.Empty;

    public DateTime AdmissionDateTime { get; init; }
    public AdmissionType AdmissionType { get; init; }
    public string ReasonForAdmission { get; init; } = string.Empty;
    public AdmissionStatus Status { get; init; }

    public DateTime? DischargeDateTime { get; init; }
    public DischargeType? DischargeType { get; init; }
    public string? FinalDiagnosis { get; init; }
    public string? DischargeNotes { get; init; }
    public string? FollowUpAdvice { get; init; }

    /// <summary>Set once IPDBillingService.GenerateFinalBillAsync has generated a real
    /// HMS.Modules.Billing Invoice for this admission — the frontend uses this to decide
    /// whether to show "Generate Final Bill" or "View Final Bill". See ADR-066.</summary>
    public Guid? FinalInvoiceId { get; init; }

    /// <summary>The linked visit (ADR-104), null on an admission with none.</summary>
    public Guid? VisitId { get; init; }

    /// <summary>The linked visit's IP No — null until it is issued (the first advance paid, or
    /// "Issue IP No without advance"), and always null without a linked visit.</summary>
    public string? IpNumber { get; init; }

    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public class AdmissionListQuery : PagedRequest
{
    /// <summary>One patient's admissions only — backs Patient Details' "IP Admissions" count.</summary>
    public Guid? PatientId { get; set; }
    public AdmissionStatus? Status { get; set; }
    public Guid? WardId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid? ConsultantId { get; set; }
}
