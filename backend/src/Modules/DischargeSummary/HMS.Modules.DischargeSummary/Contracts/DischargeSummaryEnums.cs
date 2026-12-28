namespace HMS.Modules.DischargeSummary.Contracts;

/// <summary>
/// Two states only, per the approved plan — the richer Prepared/Checked/Approved sign-off
/// pipeline is captured as a set of optional Guid fields stamped once at Finalize, not as a
/// multi-step workflow with its own states (see DischargeSummaryResponse's sign-off fields).
/// </summary>
public enum DischargeSummaryStatus
{
    Draft,
    Finalized,
}

/// <summary>Which of the hospital's discharge summary forms an admission uses, decided by its
/// department (ADR-283, ADR-284). Every department without a form of its own uses Standard.</summary>
public enum DischargeSummaryTemplate
{
    Standard,
    Orthopaedic,
    Obstetrics,
    Gynaecology,
}

/// <summary>Whether a discharge medication line is taken before or after food.</summary>
public enum FoodInstruction
{
    BeforeFood,
    AfterFood,
}
