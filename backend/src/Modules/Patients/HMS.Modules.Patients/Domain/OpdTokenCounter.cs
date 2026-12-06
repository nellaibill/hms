using HMS.Modules.Patients.Contracts;

namespace HMS.Modules.Patients.Domain;

/// <summary>
/// The last OPD token number handed out for one hospital day, consultant and queue (ADR-199) —
/// patients.opd_token_counters. Never loaded as an entity: PatientVisitRepository.NextTokenNumberAsync
/// takes the next number with one INSERT … ON CONFLICT DO UPDATE … RETURNING, so two desks
/// paying at the same moment always get different numbers. Mapped only so EF's migrations own
/// the table.
/// </summary>
internal class OpdTokenCounter
{
    public DateOnly TokenDate { get; private set; }
    public Guid ConsultantId { get; private set; }
    public OpdTokenQueue Queue { get; private set; }
    public int LastNumber { get; private set; }

    // Required by EF Core materialization.
    private OpdTokenCounter()
    {
    }
}
