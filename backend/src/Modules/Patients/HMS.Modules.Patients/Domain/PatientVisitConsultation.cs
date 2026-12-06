using HMS.Modules.Patients.Contracts;

namespace HMS.Modules.Patients.Domain;

/// <summary>
/// One consultant line on a <see cref="PatientVisit"/> — a patient can see several
/// consultants in the same visit ("Add another Consultant" on the frontend), so this is a
/// genuine 1:many child, not a flattened field. DepartmentId/ConsultantId/ConsultationTypeId
/// are app-level references into HMS.Modules.Masters' reference data (Department, Consultant,
/// ConsultationType) — validated by PatientVisitService before this is created, not enforced
/// by a database foreign key (cross-module references stay app-level-only per
/// docs/Architecture.md §4). AppointmentTime/Status turn this line into the OPD queue's unit of
/// work: AppointmentTime defaults to "now" for today's walk-in-registration callers (Create's
/// appointmentTime parameter is optional), and Status walks the front-desk -> consultant-room ->
/// out lifecycle via the transition methods below — see Contracts/OpdContracts.cs for the read
/// side of this queue.
/// </summary>
internal class PatientVisitConsultation
{
    public Guid Id { get; private set; }
    public Guid VisitId { get; private set; }

    public Guid DepartmentId { get; private set; }
    public Guid ConsultantId { get; private set; }
    public Guid? ConsultationTypeId { get; private set; }

    public DateTime AppointmentTime { get; private set; }
    public OpdConsultationStatus Status { get; private set; }

    /// <summary>The status this line was in when the nightly day-close job auto-completed it
    /// (ADR-110) — Waiting/CheckedIn means the patient was never seen, InConsultation means the
    /// doctor started but never pressed Complete. Kept after a later Complete as history; null
    /// on a line the job never touched.</summary>
    public OpdConsultationStatus? AutoCompletedFrom { get; private set; }
    public DateTime? AutoCompletedAt { get; private set; }

    /// <summary>The line's OPD token (ADR-199): its hospital day, queue and number in that
    /// consultant's queue for the day. All three are set together, when the consultation fee is
    /// paid, and all three are null on a line that has none (fee not paid yet, or a visit from
    /// before tokens).</summary>
    public DateOnly? TokenDate { get; private set; }
    public OpdTokenQueue? TokenQueue { get; private set; }
    public int? TokenNumber { get; private set; }

    // Required by EF Core materialization.
    private PatientVisitConsultation()
    {
    }

    private PatientVisitConsultation(Guid id, Guid visitId, Guid departmentId, Guid consultantId, Guid? consultationTypeId, DateTime appointmentTime)
    {
        Id = id;
        VisitId = visitId;
        DepartmentId = departmentId;
        ConsultantId = consultantId;
        ConsultationTypeId = consultationTypeId;
        AppointmentTime = appointmentTime;
        Status = OpdConsultationStatus.Waiting;
    }

    public static PatientVisitConsultation Create(Guid visitId, Guid departmentId, Guid consultantId, Guid? consultationTypeId, DateTime? appointmentTime = null)
        => new(Guid.CreateVersion7(), visitId, departmentId, consultantId, consultationTypeId, appointmentTime ?? DateTime.UtcNow);

    /// <summary>Whether this line already holds a token for <paramref name="date"/> in
    /// <paramref name="queue"/> — then paying again, or editing the bill, keeps it.</summary>
    public bool HasToken(DateOnly date, OpdTokenQueue queue)
        => TokenNumber is not null && TokenDate == date && TokenQueue == queue;

    /// <summary>Gives the line its token (ADR-199). A line moved to another queue gets a new
    /// number there; the old one is simply not used again.</summary>
    public void AssignToken(DateOnly date, OpdTokenQueue queue, int number)
    {
        if (number < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(number), "A token number starts at 1.");
        }

        TokenDate = date;
        TokenQueue = queue;
        TokenNumber = number;
    }

    /// <summary>Only a patient who hasn't been seen yet can be moved to another consultant.</summary>
    public bool CanChangeConsultant => Status is OpdConsultationStatus.Waiting or OpdConsultationStatus.CheckedIn;

    /// <summary>Moves the line to another consultant when the bill's consultant is corrected in
    /// Edit Bill (ADR-199). Its token belonged to the old consultant's queue, so it is cleared;
    /// the token hook then gives one in the new consultant's queue.</summary>
    public void ChangeConsultant(Guid departmentId, Guid consultantId)
    {
        if (!CanChangeConsultant)
        {
            throw new InvalidOperationException($"Cannot move a consultation in status '{Status}' to another consultant.");
        }

        DepartmentId = departmentId;
        ConsultantId = consultantId;
        TokenDate = null;
        TokenQueue = null;
        TokenNumber = null;
    }

    /// <summary>Front desk marks the patient as physically present. Legal only from Waiting —
    /// once a consultation is underway or over, "checking in" no longer means anything.</summary>
    public void CheckIn()
    {
        if (Status != OpdConsultationStatus.Waiting)
        {
            throw new InvalidOperationException($"Cannot check in a consultation in status '{Status}'.");
        }

        Status = OpdConsultationStatus.CheckedIn;
    }

    /// <summary>The "Consult" action — a patient can be pulled straight from Waiting (front
    /// desk never checked them in) or from CheckedIn.</summary>
    public void StartConsultation()
    {
        if (Status != OpdConsultationStatus.Waiting && Status != OpdConsultationStatus.CheckedIn)
        {
            throw new InvalidOperationException($"Cannot start consultation for a consultation in status '{Status}'.");
        }

        Status = OpdConsultationStatus.InConsultation;
    }

    /// <summary>Also legal from AutoCompleted when the line was auto-completed mid-consultation
    /// — the doctor's draft note can still be finished the next day (ADR-110). A line
    /// auto-completed from Waiting/CheckedIn was never seen, so it has no note to finish.</summary>
    public void Complete()
    {
        var finishingAutoCompletedDraft = Status == OpdConsultationStatus.AutoCompleted
            && AutoCompletedFrom == OpdConsultationStatus.InConsultation;
        if (Status != OpdConsultationStatus.InConsultation && !finishingAutoCompletedDraft)
        {
            throw new InvalidOperationException($"Cannot complete a consultation in status '{Status}'.");
        }

        Status = OpdConsultationStatus.Completed;
    }

    /// <summary>The nightly day-close job (ADR-110) — closes a line left Waiting/CheckedIn/
    /// InConsultation after its appointment day ended, remembering which of those it was.</summary>
    public void AutoComplete(DateTime atUtc)
    {
        if (Status is not (OpdConsultationStatus.Waiting or OpdConsultationStatus.CheckedIn or OpdConsultationStatus.InConsultation))
        {
            throw new InvalidOperationException($"Cannot auto-complete a consultation in status '{Status}'.");
        }

        AutoCompletedFrom = Status;
        AutoCompletedAt = atUtc;
        Status = OpdConsultationStatus.AutoCompleted;
    }

    /// <summary>The inverse of Complete — used when a completed consultation's clinical note is
    /// reopened for editing (HMS.Modules.OpdConsultation's ReopenAsync), so the queue's own
    /// status stays in sync with the note's Draft/Completed state the same way Complete already
    /// keeps them in sync going the other direction. Legal only from Completed.</summary>
    public void Reopen()
    {
        if (Status != OpdConsultationStatus.Completed)
        {
            throw new InvalidOperationException($"Cannot reopen a consultation in status '{Status}'.");
        }

        Status = OpdConsultationStatus.InConsultation;
    }

    /// <summary>Legal from any non-terminal state — a patient can be pulled off the queue at
    /// any point before their consultation is actually finished.</summary>
    public void Cancel()
    {
        if (Status is OpdConsultationStatus.Completed or OpdConsultationStatus.Cancelled or OpdConsultationStatus.NoShow or OpdConsultationStatus.AutoCompleted)
        {
            throw new InvalidOperationException($"Cannot cancel a consultation in status '{Status}'.");
        }

        Status = OpdConsultationStatus.Cancelled;
    }

    /// <summary>The patient never arrived — only meaningful before a consultation actually
    /// started.</summary>
    public void MarkNoShow()
    {
        if (Status != OpdConsultationStatus.Waiting && Status != OpdConsultationStatus.CheckedIn)
        {
            throw new InvalidOperationException($"Cannot mark a consultation in status '{Status}' as a no-show.");
        }

        Status = OpdConsultationStatus.NoShow;
    }
}
