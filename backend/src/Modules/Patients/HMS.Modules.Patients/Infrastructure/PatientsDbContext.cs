using HMS.Modules.Patients.Domain;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Patients.Infrastructure;

/// <summary>
/// Owns the "patients" PostgreSQL schema. Only this module's own code constructs/migrates
/// this context — no other module references it.
/// </summary>
public class PatientsDbContext : DbContext
{
    public const string SchemaName = "patients";
    public const string UhidSequenceName = "uhid_seq";

    /// <summary>ADR-187: the UHID number new registrations start at (P-2026-41000) — or right
    /// after the imported-patient range, if a hospital reserves more than that (see
    /// TenantProvisioningService). The numbers between the imported range (1-40000 by default)
    /// and this are left unused.</summary>
    public const long FirstRegisteredUhidNumber = 41000;

    /// <summary>ADR-187: where a new hospital's registrations start, given how many UHIDs it
    /// reserves for imported patients: 41000, or right after the imported range when that
    /// range reaches 41000 or beyond.</summary>
    public static long FirstRegisteredUhidFor(int importedPatientCapacity)
        => Math.Max(FirstRegisteredUhidNumber, importedPatientCapacity + 1L);

    /// <summary>Reserved exclusively for bulk-imported patients (1-40000) — see
    /// PatientImportCommitBackgroundService and IPatientIdentifierGenerator.NextImportedUhidAsync.
    /// Never overlaps with UhidSequenceName's 41000+ range.</summary>
    public const string ImportedUhidSequenceName = "imported_uhid_seq";

    /// <summary>The OP No series (OP visits) and the IP No series (IP, Emergency, Day Care and
    /// Observation visits) — see IPatientIdentifierGenerator.NextVisitNumberAsync.</summary>
    public const string OpNumberSequenceName = "op_number_seq";
    public const string IpNumberSequenceName = "ip_number_seq";

    public PatientsDbContext(DbContextOptions<PatientsDbContext> options) : base(options)
    {
    }

    // Internal (not public): Patient is an internal domain type, so a public DbSet<T>
    // property would be a CS0053 accessibility violation. The context itself stays public
    // (HMS.Api's Program.cs / TenantMigrationService resolve it by type), but this DbSet is
    // only ever queried from within this module. Address/Allergy/EmergencyContact are
    // reachable only through Patient's navigation — no DbSet of their own.
    internal DbSet<Patient> Patients => Set<Patient>();

    // PatientVisit is its own aggregate root (not reached through Patient's navigation) —
    // Consultations, its 1:many child, has no DbSet of its own, reachable only via
    // PatientVisit.Consultations, same as Address/Allergy/EmergencyContact off Patient.
    internal DbSet<PatientVisit> PatientVisits => Set<PatientVisit>();

    // Bulk Excel import (see Application/PatientImportService.cs). Both queried directly by
    // id/BatchId rather than through an aggregate navigation — a batch can have tens of
    // thousands of rows, so the review UI pages PatientImportRows on its own rather than
    // loading them all through PatientImportBatch.
    internal DbSet<PatientImportBatch> PatientImportBatches => Set<PatientImportBatch>();
    internal DbSet<PatientImportRow> PatientImportRows => Set<PatientImportRow>();

    // Which registration fields the hospital makes mandatory (ADR-135) — at most one row.
    internal DbSet<PatientFieldSettings> PatientFieldSettings => Set<PatientFieldSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PatientsDbContext).Assembly);

        // Backs the UHID business identifier with a real Postgres sequence —
        // coordination-free and gap-tolerant, unlike a MAX(...)+1 query. Starts at 41000 (not
        // 1) per a deliberate business decision (ADR-187; 40001 before it) — see the
        // StartRegisteredUhidAt41000 migration, which also moves this sequence forward on every
        // already-provisioned tenant still below 41000, never backwards.
        modelBuilder.HasSequence<long>(UhidSequenceName, SchemaName).StartsAt(FirstRegisteredUhidNumber);

        // Reserved exclusively for bulk-imported patients — MaxValue(40000) is the actual
        // enforcement of the imported-patient cap: Postgres itself refuses nextval() once
        // exhausted (SQLSTATE 2200H), not an application-level count a bug could bypass. Every
        // tenant gets this same 1-40000 default from the migration; TenantProvisioningService
        // resizes both this and UhidSequenceName once, at provisioning time, per the Platform
        // Admin's chosen "Imported Patient Capacity" (see CreateHospitalRequest).
        modelBuilder.HasSequence<long>(ImportedUhidSequenceName, SchemaName).StartsAt(1).HasMax(40000);

        // One sequence per visit-number series, both from 1 — same coordination-free reasoning
        // as the UHID sequence above.
        modelBuilder.HasSequence<long>(OpNumberSequenceName, SchemaName);
        modelBuilder.HasSequence<long>(IpNumberSequenceName, SchemaName);
    }
}
