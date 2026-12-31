namespace HMS.Modules.DischargeSummary.Application;

/// <summary>
/// Stable, machine-readable error codes for expected DischargeSummary-module failures, per
/// docs/ApiStandards.md §5 — the UI branches on these, not on the message text.
/// </summary>
internal static class DischargeSummaryErrorCodes
{
    public const string NotFound = "DISCHARGE_SUMMARY.NOT_FOUND";

    /// <summary>The referenced Admission does not exist (IAdmissionService.GetByIdAsync
    /// returned a failure).</summary>
    public const string InvalidAdmission = "DISCHARGE_SUMMARY.INVALID_ADMISSION";

    /// <summary>Create was attempted for an Admission whose Status isn't Discharged yet —
    /// see docs/DecisionLog.md's creation-gate decision.</summary>
    public const string AdmissionNotDischarged = "DISCHARGE_SUMMARY.ADMISSION_NOT_DISCHARGED";

    /// <summary>A DischargeSummary already exists for this AdmissionId — one per admission,
    /// enforced here (check-then-create) with a unique index as a backstop.</summary>
    public const string AlreadyExists = "DISCHARGE_SUMMARY.ALREADY_EXISTS";

    /// <summary>The Admission's own PatientId does not resolve via IPatientService —
    /// defense-in-depth (the patient could theoretically be soft-deleted after admission).</summary>
    public const string InvalidPatient = "DISCHARGE_SUMMARY.INVALID_PATIENT";

    /// <summary>Update was attempted on a Finalized summary the caller can no longer change — see
    /// DischargeSummaryEditRule.</summary>
    public const string NotDraft = "DISCHARGE_SUMMARY.NOT_DRAFT";

    /// <summary>Finalize was attempted while Status is already Finalized.</summary>
    public const string AlreadyFinalized = "DISCHARGE_SUMMARY.ALREADY_FINALIZED";

    /// <summary>Finalize was attempted on a summary whose department has both an Obstetrics and a
    /// Gynaecology form, before one was chosen — see ADR-284.</summary>
    public const string FormNotChosen = "DISCHARGE_SUMMARY.FORM_NOT_CHOSEN";

    /// <summary>AI drafting was attempted but no API key is configured for the selected
    /// Ai:Provider — surfaced as a real error (the clinician is waiting), never a silent no-op.</summary>
    public const string AiNotConfigured = "DISCHARGE_SUMMARY.AI_NOT_CONFIGURED";

    /// <summary>The AI provider call failed (network, non-success status, or unparseable reply).</summary>
    public const string AiRequestFailed = "DISCHARGE_SUMMARY.AI_REQUEST_FAILED";
}
