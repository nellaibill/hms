using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Patients.Application;

/// <summary>
/// Public (not internal): PatientVisitsController — which ASP.NET Core requires to be public,
/// with a public constructor, for controller discovery and DI activation — takes this as a
/// constructor dependency. A public constructor cannot have an internal parameter type
/// (CS0051), so this interface is the module's deliberate, narrow seam between its public
/// HTTP boundary and its otherwise-internal Application/Domain/Infrastructure layers.
/// </summary>
public interface IPatientVisitService
{
    /// <summary>Records one registration/encounter event for an existing patient. All
    /// consultation lines supplied together share the returned VisitId.</summary>
    Task<Result<PatientVisitResponse>> CreateAsync(Guid patientId, CreatePatientVisitRequest request, Guid? actorId, CancellationToken cancellationToken);

    Task<Result<PatientVisitResponse>> GetByIdAsync(Guid patientId, Guid visitId, CancellationToken cancellationToken);

    /// <summary>Gives an OP visit its OP No once its consultation fee is paid (ADR-103) — called
    /// by Billing after a consultation line is paid. Safe to call more than once: a visit that
    /// already has a number, or isn't an OP visit, comes back unchanged.</summary>
    Task<Result<PatientVisitResponse>> AssignOpNumberAsync(Guid patientId, Guid visitId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Gives an IP/Day Care/Observation visit its IP No once the advance on its
    /// admission is paid, or when a supervisor issues it without one (ADR-104) — called by IPD.
    /// Safe to call more than once: a visit that already has a number (an Emergency visit always
    /// does), or is an OP visit, comes back unchanged.</summary>
    Task<Result<PatientVisitResponse>> AssignIpNumberAsync(Guid patientId, Guid visitId, IpNumberTrigger trigger, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Gives an OP visit's consultation lines their OPD tokens once their fees are paid
    /// (ADR-199) — called by Billing with the bill's paid consultations, right after the OP No.
    /// Each line whose consultant is among them gets the next number of that consultant's day in
    /// the queue its billed consultation type joins (Regular or Priority). Safe to call more than
    /// once: a line that already holds a token of that day and queue keeps it. Returns the tokens
    /// of every line that matched, kept and new.</summary>
    Task<Result<IReadOnlyList<OpdTokenResponse>>> AssignOpTokensAsync(Guid patientId, Guid visitId, IReadOnlyList<PaidConsultation> paidConsultations, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>ADR-204: makes sure each consultation billed at the counter is on an OP visit for
    /// its doctor, so its fee, once paid, gets the visit's OP No and the doctor's OPD token, and
    /// the patient shows in that doctor's OPD list, as when the visit was recorded first.
    /// <list type="bullet">
    /// <item>A current visit (recorded today, or booked for today or later) with the doctor on
    /// it: nothing changes.</item>
    /// <item>A current visit without the doctor: the doctor's line is added to it.</item>
    /// <item>No visit (<paramref name="visitId"/> null), or an OP visit from an earlier day, even
    /// one with the same doctor (a returning patient): today's OP visit that already has one of
    /// these doctors takes the bill, with any other doctor added to it (ADR-229) — a billing
    /// screen opened before that visit was added or billed. With no such visit, a new OP visit is
    /// recorded for today with every consultation, as Add Visit records one.</item>
    /// <item>A visit that isn't OP (Emergency, IP…) is left as it is.</item>
    /// </list>
    /// Returns the visit the bill belongs on.</summary>
    Task<Result<Guid>> EnsureCounterConsultationsAsync(Guid patientId, Guid? visitId, IReadOnlyList<VisitConsultationRequest> consultations, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>ADR-229: the visit EnsureCounterConsultationsAsync would put these counter
    /// consultations on, when that visit already exists — null when it would record a new one.
    /// Changes nothing, so Billing can refuse a consultation already billed on that visit before
    /// anything is saved.</summary>
    Task<Result<Guid?>> FindCounterVisitAsync(Guid patientId, Guid? visitId, IReadOnlyList<VisitConsultationRequest> consultations, CancellationToken cancellationToken);

    /// <summary>Moves a visit's consultation line from one consultant to another when the bill's
    /// consultant is corrected in Edit Bill (ADR-199), so the patient waits in the right doctor's
    /// queue. Only a line not seen yet (Waiting/Checked in) moves, and not when the visit already
    /// has a line for the new consultant. The move clears the line's token; the next
    /// AssignOpTokensAsync gives one in the new consultant's queue. Nothing to move is a success.</summary>
    Task<Result> MoveConsultationAsync(Guid patientId, Guid visitId, Guid fromConsultantId, Guid toConsultantId, Guid toDepartmentId, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Every visit for the patient, newest first.</summary>
    Task<Result<IReadOnlyList<PatientVisitResponse>>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken);

    /// <summary>Cross-patient, paged, optionally date-range-filtered — backs Patient Reports.</summary>
    Task<PagedResult<PatientVisitResponse>> GetAllAsync(PatientVisitListQuery query, CancellationToken cancellationToken);

    /// <summary>Visits of one type per calendar month (hospital local time) for the last
    /// <paramref name="months"/> months, oldest first, zero-filled — the Executive Dashboard's
    /// OP census (DASH-01).</summary>
    Task<IReadOnlyList<MonthlyTotal>> GetMonthlyCountsAsync(VisitType visitType, int months, CancellationToken cancellationToken);

    /// <summary>Each visit's encounter type (OP/IP/Emergency/Day Care/Observation) in one
    /// lookup — lets Billing tag a page of invoices without one call per bill (ADR-121). Ids
    /// that match no visit are left out.</summary>
    Task<IReadOnlyDictionary<Guid, VisitType>> GetVisitTypesAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);

    /// <summary>The OPD tokens (ADR-199) on these visits' consultation lines, by visit, in one
    /// lookup — lets Billing show each consultation line's token on a page of bills (the OP
    /// Report). Visits with no token are left out.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<OpdTokenResponse>>> GetOpdTokensAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);
}
