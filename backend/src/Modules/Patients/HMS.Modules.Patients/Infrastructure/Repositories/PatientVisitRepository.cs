using HMS.Modules.Patients.Application.Abstractions;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using HMS.Shared.Kernel;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Patients.Infrastructure.Repositories;

internal class PatientVisitRepository : IPatientVisitRepository
{
    private readonly PatientsDbContext _dbContext;

    public PatientVisitRepository(PatientsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(PatientVisit visit, CancellationToken cancellationToken)
        => await _dbContext.PatientVisits.AddAsync(visit, cancellationToken);

    public Task<PatientVisit?> GetByIdAsync(Guid visitId, CancellationToken cancellationToken)
        => _dbContext.PatientVisits
            .Include(v => v.Consultations)
            .FirstOrDefaultAsync(v => v.Id == visitId, cancellationToken);

    public async Task<PatientVisit?> LockAndUpdateAsync(Guid visitId, Func<PatientVisit, Task> update, CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Lock first, then load: the row stays locked until CommitAsync below, so a concurrent
        // caller blocks here rather than reading the visit before this one's change is saved.
        // Table and key column as PatientVisitConfiguration maps them (the key is visit_id).
        await _dbContext.Database.ExecuteSqlRawAsync(
            "SELECT 1 FROM " + PatientsDbContext.SchemaName + ".patient_visits WHERE visit_id = {0} FOR UPDATE",
            [visitId],
            cancellationToken);

        // Already tracked (read earlier in this same request) means its values may predate the
        // lock — reload so `update` sees what is actually committed now.
        var alreadyTracked = _dbContext.PatientVisits.Local.Any(v => v.Id == visitId);
        var visit = await GetByIdAsync(visitId, cancellationToken);
        if (visit is null)
        {
            return null;
        }

        if (alreadyTracked)
        {
            await _dbContext.Entry(visit).ReloadAsync(cancellationToken);
        }

        await update(visit);
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return visit;
    }

    public async Task<IReadOnlyList<PatientVisit>> GetByPatientIdAsync(Guid patientId, CancellationToken cancellationToken)
        => await _dbContext.PatientVisits
            .Include(v => v.Consultations)
            .Where(v => v.PatientId == patientId)
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateTime>> GetCreatedAtSinceAsync(VisitType visitType, DateTime fromUtc, CancellationToken cancellationToken)
        => await _dbContext.PatientVisits
            .AsNoTracking()
            .Where(v => v.VisitType == visitType && v.CreatedAt >= fromUtc)
            .Select(v => v.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, VisitType>> GetVisitTypesAsync(IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken)
    {
        if (visitIds.Count == 0)
        {
            return new Dictionary<Guid, VisitType>();
        }

        return await _dbContext.PatientVisits
            .AsNoTracking()
            .Where(v => visitIds.Contains(v.Id))
            .Select(v => new { v.Id, v.VisitType })
            .ToDictionaryAsync(v => v.Id, v => v.VisitType, cancellationToken);
    }

    public async Task<IReadOnlyList<PatientVisit>> GetOpVisitsWithOpenConsultationsBeforeAsync(DateTime beforeUtc, int take, CancellationToken cancellationToken)
        => await _dbContext.PatientVisits
            .Include(v => v.Consultations)
            // OP and Emergency visits (ADR-146): both are in the OPD queue, so both are closed.
            .Where(v => (v.VisitType == VisitType.OP || v.VisitType == VisitType.Emergency) && v.Consultations.Any(c =>
                (c.Status == OpdConsultationStatus.Waiting || c.Status == OpdConsultationStatus.CheckedIn || c.Status == OpdConsultationStatus.InConsultation)
                && c.AppointmentTime < beforeUtc))
            .OrderBy(v => v.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<PatientVisit> Items, int TotalCount)> GetPagedAsync(PatientVisitListQuery query, CancellationToken cancellationToken)
    {
        var visits = _dbContext.PatientVisits.Include(v => v.Consultations).AsQueryable();

        // Model binding produces DateTime.Kind = Unspecified for a plain query-string date —
        // Npgsql rejects that against a `timestamp with time zone` column ("only UTC is
        // supported"), so it must be normalized before use, not passed through as-is.
        if (query.From.HasValue)
        {
            var from = HospitalTimeZone.ToUtc(query.From.Value);
            visits = visits.Where(v => v.CreatedAt >= from);
        }

        if (query.To.HasValue)
        {
            var to = HospitalTimeZone.ToUtc(query.To.Value);
            visits = visits.Where(v => v.CreatedAt <= to);
        }

        var totalCount = await visits.CountAsync(cancellationToken);
        var items = await visits
            .OrderByDescending(v => v.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<PatientVisit?> GetByConsultationIdAsync(Guid consultationId, CancellationToken cancellationToken)
        => _dbContext.PatientVisits
            .Include(v => v.Consultations)
            .FirstOrDefaultAsync(v => v.Consultations.Any(c => c.Id == consultationId), cancellationToken);

    public async Task<(IReadOnlyList<OpdPatientListRow> Items, int TotalCount)> GetOpdPatientListPagedAsync(OpdPatientListQuery query, CancellationToken cancellationToken)
    {
        // Deliberately not factored through a shared helper returning IQueryable<TSomeRecord>:
        // EF Core can't translate a Where/OrderBy applied *after* a Select that already
        // projected into a user-defined record/class — it inlines the constructor call at the
        // point of member access instead of pushing the predicate down to the underlying
        // columns, producing "could not be translated" (confirmed live against a real query).
        // Anonymous types don't have this problem, so every filter below stays on the plain
        // `select new { consultation, visit, patient }` shape all the way through to the single
        // final Select into OpdPatientListRow — which, as the terminal projection, is never
        // followed by more query composition and is therefore safe. This duplicates the
        // From/To/Department/Search filters against GetOpdConsultationSummaryRowsAsync below
        // rather than sharing a helper, since a helper can't return/re-accept this anonymous
        // type across a method boundary without reintroducing the same problem.
        // OP and Emergency visits only (ADR-121, ADR-146): IP, Day Care and Observation visits
        // carry consultations too, but they aren't the OPD's patients. Casualty patients are
        // seen by the OPD doctors, so Emergency visits are.
        var rows =
            from visit in _dbContext.PatientVisits
            where visit.VisitType == VisitType.OP || visit.VisitType == VisitType.Emergency
            from consultation in visit.Consultations
            join patient in _dbContext.Patients on visit.PatientId equals patient.Id
            select new { consultation, visit, patient };

        // Model binding produces DateTime.Kind = Unspecified for a plain query-string date —
        // Npgsql rejects that against a `timestamp with time zone` column ("only UTC is
        // supported"), so it must be normalized before use — same fix as GetPagedAsync above.
        if (query.From.HasValue)
        {
            var fromUtc = HospitalTimeZone.ToUtc(query.From.Value);
            rows = rows.Where(r => r.consultation.AppointmentTime >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toUtc = HospitalTimeZone.ToUtc(query.To.Value);
            rows = rows.Where(r => r.consultation.AppointmentTime <= toUtc);
        }

        if (query.DepartmentId.HasValue)
        {
            rows = rows.Where(r => r.consultation.DepartmentId == query.DepartmentId.Value);
        }

        if (query.ConsultantId.HasValue)
        {
            rows = rows.Where(r => r.consultation.ConsultantId == query.ConsultantId.Value);
        }

        if (query.Status.HasValue)
        {
            rows = rows.Where(r => r.consultation.Status == query.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";
            rows = rows.Where(r =>
                EF.Functions.ILike(r.patient.FirstName, term) ||
                EF.Functions.ILike(r.patient.LastName, term) ||
                EF.Functions.ILike(r.patient.Uhid, term) ||
                EF.Functions.ILike(r.patient.PrimaryPhone, term));
        }

        var totalCount = await rows.CountAsync(cancellationToken);

        // Newest appointment first, or oldest first when the list asks (OpdPatientListSort). The
        // id breaks ties between lines booked at the same moment, so no row shows on two pages.
        var ordered = OpdPatientListSort.IsOldestFirst(query.Sort)
            ? rows.OrderBy(r => r.consultation.AppointmentTime)
            : rows.OrderByDescending(r => r.consultation.AppointmentTime);

        var items = await ordered
            .ThenBy(r => r.consultation.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(r => new OpdPatientListRow(
                r.consultation.Id,
                r.visit.Id,
                r.patient.Id,
                r.patient.Uhid,
                r.patient.PrimaryPhone,
                r.patient.FirstName,
                r.patient.LastName,
                r.patient.DateOfBirth,
                r.patient.Gender,
                r.consultation.AppointmentTime,
                r.visit.AppointmentTypeId,
                r.consultation.DepartmentId,
                r.consultation.ConsultantId,
                r.consultation.Status,
                r.consultation.AutoCompletedFrom,
                r.consultation.ConsultationTypeId))
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IReadOnlyList<OpdPatientListRow>> GetOpdConsultationSummaryRowsAsync(OpdConsultationSummaryQuery query, CancellationToken cancellationToken)
    {
        // See GetOpdPatientListPagedAsync's own comment for why this duplicates the filter
        // logic instead of sharing a helper — an EF Core translation constraint, not a
        // stylistic choice. OP and Emergency visits only, same as the Patient List (ADR-146).
        var rows =
            from visit in _dbContext.PatientVisits
            where visit.VisitType == VisitType.OP || visit.VisitType == VisitType.Emergency
            from consultation in visit.Consultations
            join patient in _dbContext.Patients on visit.PatientId equals patient.Id
            select new { consultation, visit, patient };

        if (query.From.HasValue)
        {
            var fromUtc = HospitalTimeZone.ToUtc(query.From.Value);
            rows = rows.Where(r => r.consultation.AppointmentTime >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toUtc = HospitalTimeZone.ToUtc(query.To.Value);
            rows = rows.Where(r => r.consultation.AppointmentTime <= toUtc);
        }

        if (query.DepartmentId.HasValue)
        {
            rows = rows.Where(r => r.consultation.DepartmentId == query.DepartmentId.Value);
        }

        if (query.ConsultantId.HasValue)
        {
            rows = rows.Where(r => r.consultation.ConsultantId == query.ConsultantId.Value);
        }

        return await rows
            .Select(r => new OpdPatientListRow(
                r.consultation.Id,
                r.visit.Id,
                r.patient.Id,
                r.patient.Uhid,
                r.patient.PrimaryPhone,
                r.patient.FirstName,
                r.patient.LastName,
                r.patient.DateOfBirth,
                r.patient.Gender,
                r.consultation.AppointmentTime,
                r.visit.AppointmentTypeId,
                r.consultation.DepartmentId,
                r.consultation.ConsultantId,
                r.consultation.Status,
                r.consultation.AutoCompletedFrom,
                r.consultation.ConsultationTypeId))
            .ToListAsync(cancellationToken);
    }

    public async Task<OpdPatientListRow?> GetOpdConsultationDetailAsync(Guid consultationId, CancellationToken cancellationToken)
    {
        // See GetOpdPatientListPagedAsync's own comment for why this duplicates the join/
        // projection instead of sharing a helper — an EF Core translation constraint, not a
        // stylistic choice.
        var rows =
            from visit in _dbContext.PatientVisits
            from consultation in visit.Consultations
            join patient in _dbContext.Patients on visit.PatientId equals patient.Id
            where consultation.Id == consultationId
            select new { consultation, visit, patient };

        return await rows
            .Select(r => new OpdPatientListRow(
                r.consultation.Id,
                r.visit.Id,
                r.patient.Id,
                r.patient.Uhid,
                r.patient.PrimaryPhone,
                r.patient.FirstName,
                r.patient.LastName,
                r.patient.DateOfBirth,
                r.patient.Gender,
                r.consultation.AppointmentTime,
                r.visit.AppointmentTypeId,
                r.consultation.DepartmentId,
                r.consultation.ConsultantId,
                r.consultation.Status,
                r.consultation.AutoCompletedFrom,
                r.consultation.ConsultationTypeId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _dbContext.SaveChangesAsync(cancellationToken);
}
