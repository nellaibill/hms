using HMS.Shared.Kernel;

namespace HMS.Modules.Masters.Contracts;

public enum DiagnosticTestServiceType
{
    Laboratory = 0,
    Radiology = 1,
    /// <summary>Minor procedures/bedside interventions (e.g. wound dressing, suturing) — a
    /// billable service priced the same way as a lab/radiology test, not literally a
    /// "diagnostic test," but reuses this entity rather than standing up a near-identical
    /// third master for one more service category.</summary>
    Procedure = 2,

    /// <summary>Injections administered during a visit (IM/SC/ID, Direct IV, IV Drip, Blood
    /// Transfusion…) — priced the same way, reuses this entity rather than a new master.</summary>
    Injection = 3,

    /// <summary>File/documentation charges (General Blue File, ANC File, Neonatal File…) —
    /// priced the same way, reuses this entity rather than a new master.</summary>
    File = 4,
}

public record CreateDiagnosticTestRequest
{
    public string Name { get; init; } = string.Empty;
    public DiagnosticTestServiceType ServiceType { get; init; }
    public string? Category { get; init; }
    public decimal Price { get; init; }
    /// <summary>What it costs the hospital to run this test once (reagents, consumables,
    /// allocated overhead) — distinct from <see cref="Price"/>, the patient-facing charge.
    /// Defaults to 0 (not yet costed).</summary>
    public decimal CostPrice { get; init; }
    public bool IsOutsourced { get; init; }
    /// <summary>Reference lab the sample is routed to (e.g. "Q-LAB") — only meaningful when <see cref="IsOutsourced"/> is true.</summary>
    public string? ReferenceLab { get; init; }
    public bool IsActive { get; init; } = true;
    /// <summary>Where it sits in the Price List — lower comes first; null when not placed yet
    /// (ADR-154).</summary>
    public int? SortOrder { get; init; }
    /// <summary>Procedures only (ADR-161): a doctor's charge is entered when billing it, on top
    /// of <see cref="Price"/>. Ignored (saved as false) for any other service type.</summary>
    public bool DoctorChargeAtBilling { get; init; }
    /// <summary>Procedures (ADR-169) and injections (ADR-172): the doctor's share of
    /// <see cref="Price"/>; the rest, less <see cref="CostPrice"/> (the running cost), is the
    /// hospital's profit. Saved as 0 for any other service type and for a procedure with
    /// <see cref="DoctorChargeAtBilling"/>. Left out, it is 0.</summary>
    public decimal? DoctorCharge { get; init; }
}

public record UpdateDiagnosticTestRequest
{
    public string Name { get; init; } = string.Empty;
    public DiagnosticTestServiceType ServiceType { get; init; }
    public string? Category { get; init; }
    public decimal Price { get; init; }
    public decimal CostPrice { get; init; }
    public bool IsOutsourced { get; init; }
    public string? ReferenceLab { get; init; }
    public bool IsActive { get; init; } = true;
    /// <summary>Where it sits in the Price List — lower comes first; null when not placed yet
    /// (ADR-154).</summary>
    public int? SortOrder { get; init; }
    /// <summary>See <see cref="CreateDiagnosticTestRequest.DoctorChargeAtBilling"/> (ADR-161).</summary>
    public bool DoctorChargeAtBilling { get; init; }
    /// <summary>See <see cref="CreateDiagnosticTestRequest.DoctorCharge"/> (ADR-169/172). Left out, the
    /// saved share is kept.</summary>
    public decimal? DoctorCharge { get; init; }
}

public record DiagnosticTestResponse
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DiagnosticTestServiceType ServiceType { get; init; }
    public string? Category { get; init; }
    public decimal Price { get; init; }
    public decimal CostPrice { get; init; }
    public bool IsOutsourced { get; init; }
    public string? ReferenceLab { get; init; }
    public bool IsActive { get; init; }
    public int? SortOrder { get; init; }
    /// <summary>Procedures only (ADR-161): the counter enters a doctor's charge when billing it.</summary>
    public bool DoctorChargeAtBilling { get; init; }
    /// <summary>Procedures (ADR-169) and injections (ADR-172): the doctor's share of the price; 0
    /// otherwise.</summary>
    public decimal DoctorCharge { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public class DiagnosticTestListQuery : PagedRequest
{
    public DiagnosticTestServiceType? ServiceType { get; set; }
    public bool? IsOutsourced { get; set; }
    public bool? IsActive { get; set; }
}
