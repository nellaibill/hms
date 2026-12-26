using HMS.Shared.Kernel;

namespace HMS.Modules.Masters.Contracts;

public record CreateConsultantRequest
{
    public string Name { get; init; } = string.Empty;
    /// <summary>Blank gives the default for the name, e.g. "SM" for "Dr. S. Meena" (ADR-277).</summary>
    public string? ShortName { get; init; }
    public Guid? DepartmentId { get; init; }
    public string? Specialization { get; init; }
    public bool IsActive { get; init; } = true;
    /// <summary>Manual sort weighting for consultant pickers — lower shows first, null sorts
    /// last. See Domain/Consultant.cs's own doc comment.</summary>
    public int? Priority { get; init; }
    /// <summary>Day names (e.g. "Monday") — see Domain/Consultant.cs's own doc comment.</summary>
    public IReadOnlyList<string> AvailableDays { get; init; } = [];
    public TimeOnly? VisitStartTime { get; init; }
    public TimeOnly? VisitEndTime { get; init; }
    /// <summary>Optional second visiting session on the same AvailableDays — both or neither.</summary>
    public TimeOnly? VisitStartTime2 { get; init; }
    public TimeOnly? VisitEndTime2 { get; init; }
    /// <summary>Which Masters ConsultationType records this consultant offers, and what the
    /// hospital pays them for each — see Domain/Consultant.cs's ConsultationTypes doc comment.</summary>
    public IReadOnlyList<ConsultationTypeChargeDto> ConsultationTypeCharges { get; init; } = [];
}

// Code is intentionally absent — a natural-key field, protected from change after creation.
public record UpdateConsultantRequest
{
    public string Name { get; init; } = string.Empty;
    public string? ShortName { get; init; }
    public Guid? DepartmentId { get; init; }
    public string? Specialization { get; init; }
    public bool IsActive { get; init; } = true;
    public int? Priority { get; init; }
    public IReadOnlyList<string> AvailableDays { get; init; } = [];
    public TimeOnly? VisitStartTime { get; init; }
    public TimeOnly? VisitEndTime { get; init; }
    public TimeOnly? VisitStartTime2 { get; init; }
    public TimeOnly? VisitEndTime2 { get; init; }
    public IReadOnlyList<ConsultationTypeChargeDto> ConsultationTypeCharges { get; init; } = [];
}

/// <summary>One consultation type a consultant offers, paired with what the hospital pays them
/// for it. ConsultantCharge is nullable — same "not yet decided" convention as
/// ConsultationType.Amount — and is entirely separate from that Amount (the patient-facing fee;
/// this is the doctor's payout, which can differ consultant to consultant). HospitalCharge
/// (ADR-201) is this consultant's own patient fee for the type; null means the type's Amount —
/// use <see cref="EffectiveFee"/> for what the patient is billed.</summary>
public record ConsultationTypeChargeDto(Guid ConsultationTypeId, decimal? ConsultantCharge, decimal? HospitalCharge = null)
{
    /// <summary>What this consultant's patient is billed for the type: their own hospital charge,
    /// otherwise the type's fee (null when neither is set — "Amount to be filled").</summary>
    public decimal? EffectiveFee(decimal? typeAmount) => HospitalCharge ?? typeAmount;
}

public record ConsultantResponse
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    /// <summary>The typed short name, otherwise the default for the name (ADR-277).</summary>
    public string? ShortName { get; init; }
    public Guid? DepartmentId { get; init; }
    public string? Specialization { get; init; }
    public bool IsActive { get; init; }
    public int? Priority { get; init; }
    /// <summary>Relative path — see Domain/Consultant.cs's own PhotoUrl doc comment. Resolve to
    /// a full URL the same way the frontend already does for User.profilePhotoUrl
    /// (`${apiBaseUrl}/${photoUrl}`).</summary>
    public string? PhotoUrl { get; init; }
    public IReadOnlyList<string> AvailableDays { get; init; } = [];
    public TimeOnly? VisitStartTime { get; init; }
    public TimeOnly? VisitEndTime { get; init; }
    public TimeOnly? VisitStartTime2 { get; init; }
    public TimeOnly? VisitEndTime2 { get; init; }
    public IReadOnlyList<ConsultationTypeChargeDto> ConsultationTypeCharges { get; init; } = [];
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public class ConsultantListQuery : PagedRequest
{
    public bool? IsActive { get; set; }
    public Guid? DepartmentId { get; set; }
}
