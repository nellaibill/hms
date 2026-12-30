using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;

namespace HMS.Modules.Patients.Application.Abstractions;

/// <summary>
/// Defined here (Application) and implemented in Infrastructure, per the dependency
/// inversion rule — Application never references EF Core types.
/// </summary>
internal interface IPatientVisitRepository
{
    Task AddAsync(PatientVisit visit, CancellationToken cancellationToken);

    /// <summary>Loads one visit with its Consultations included.</summary>
    Task<PatientVisit?> GetByIdAsync(Guid visitId, CancellationToken cancellationToken);

    /// <summary>Loads one visit with its row locked (SELECT … FOR UPDATE) inside its own
    /// transaction, runs <paramref name="update"/> on it, then saves and commits. A second
    /// caller for the same visit waits for the first to commit and then sees its change — how
    /// PatientVisitService.AssignOpNumberAsync stops two payments arriving together from each
    /// drawing an OP No. Null (and <paramref name="update"/> not run) if the visit doesn't exist.</summary>
    Task<PatientVisit?> LockAndUpdateAsync(Guid visitId, Func<PatientVisit, Task> update, CancellationToken cancellationToken);

    /// <summary>The next OPD token number for <paramref name="consultantId"/>'s
    /// <paramref name="queue"/> on <paramref name="tokenDate"/> (ADR-199), starting at 1 — taken
    /// in one atomic statement, so two desks asking at once get different numbers. Call it inside
    /// <see cref="LockAndUpdateAsync"/>'s update: it joins that transaction, so a number is only
    /// used up if the token is saved.</summary>
    Task<int> NextTokenNumberAsync(DateOnly tokenDate, Guid consultantId, OpdTokenQueue queue, CancellationToken cancellationToken);

    /// <summary>Every visit for a patient, newest first, each with its Consultations included.</summary>
    Task<IReadOnlyList<PatientVisit>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>Cross-patient, paged, optionally date-range-filtered on CreatedAt — backs the
    /// Patient Reports "visits" breakdown, unlike GetByPatientIdAsync above which is scoped to
    /// one patient.</summary>
    Task<(IReadOnlyList<PatientVisit> Items, int TotalCount)> GetPagedAsync(PatientVisitListQuery query, CancellationToken cancellationToken);

    /// <summary>Loads the owning visit (with its Consultations included) for one consultation
    /// line — used by OpdQueryService.TransitionAsync, which needs the aggregate root to call
    /// a domain transition method on one of its children.</summary>
    Task<PatientVisit?> GetByConsultationIdAsync(Guid consultationId, CancellationToken cancellationToken);

    /// <summary>The OPD Patient List's backing query — one row per PatientVisitConsultation,
    /// joined with its owning PatientVisit and Patient, paged/filtered per OpdPatientListQuery.
    /// Returns a plain projection (OpdPatientListRow), not domain entities, since callers only
    /// ever read this data. See OpdQueryService.GetPatientListAsync.</summary>
    Task<(IReadOnlyList<OpdPatientListRow> Items, int TotalCount)> GetOpdPatientListPagedAsync(OpdPatientListQuery query, CancellationToken cancellationToken);

    /// <summary>The same joined rows GetOpdPatientListPagedAsync produces, unpaged and without
    /// the Status filter — backs the Consultation List tab's per-consultant summary counts.</summary>
    Task<IReadOnlyList<OpdPatientListRow>> GetOpdConsultationSummaryRowsAsync(OpdConsultationSummaryQuery query, CancellationToken cancellationToken);

    /// <summary>The same joined row shape GetOpdPatientListPagedAsync produces, for exactly one
    /// consultation — backs the OPD Consultation form's read-only header (patient/appointment/
    /// consultant/department), which needs the same denormalized fields the list already
    /// resolves but for a single id rather than a page. Null if the consultation doesn't
    /// exist.</summary>
    Task<OpdPatientListRow?> GetOpdConsultationDetailAsync(Guid consultationId, CancellationToken cancellationToken);

    /// <summary>CreatedAt of every visit of one type since a UTC instant — the Executive
    /// Dashboard's monthly census (DASH-01). Timestamps only, bucketed by the caller.</summary>
    Task<IReadOnlyList<DateTime>> GetCreatedAtSinceAsync(VisitType visitType, DateTime fromUtc, CancellationToken cancellationToken);

    /// <summary>Each visit's type, in one query. Ids that match no visit are left out.</summary>
    Task<IReadOnlyDictionary<Guid, VisitType>> GetVisitTypesAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);

    /// <summary>The consultation lines of these visits that hold an OPD token (ADR-199), in one
    /// query, untracked. Lines without a token are left out.</summary>
    Task<IReadOnlyList<PatientVisitConsultation>> GetTokenedConsultationsAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="take"/> OP visits (Consultations included) that still have
    /// a Waiting/CheckedIn/InConsultation line whose AppointmentTime is before
    /// <paramref name="beforeUtc"/> — one batch for the nightly day-close job (ADR-110). Never
    /// IP/Emergency/Day Care/Observation visits.</summary>
    Task<IReadOnlyList<PatientVisit>> GetOpVisitsWithOpenConsultationsBeforeAsync(DateTime beforeUtc, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
