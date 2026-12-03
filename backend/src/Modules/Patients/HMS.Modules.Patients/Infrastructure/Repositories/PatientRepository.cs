using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Application.Abstractions;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using HMS.Shared.Kernel;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Patients.Infrastructure.Repositories;

internal class PatientRepository : IPatientRepository
{
    private readonly PatientsDbContext _dbContext;

    public PatientRepository(PatientsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Patient patient, CancellationToken cancellationToken)
        => await _dbContext.Patients.AddAsync(patient, cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.Patients.AnyAsync(p => p.Id == id, cancellationToken);

    public Task<bool> RequiresDataVerificationAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.Patients.AnyAsync(p => p.Id == id && p.RequiresDataVerification, cancellationToken);

    public Task<Patient?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.Patients
            .Include(p => p.Address)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<Patient> Items, int TotalCount)> GetPagedAsync(PatientListQuery query, CancellationToken cancellationToken)
    {
        var patients = BuildFilteredQuery(query)
            .Include(p => p.Address)
            .Include(p => p.Allergies)
            .Include(p => p.EmergencyContacts)
            .AsQueryable();

        patients = ApplySort(patients, query.Sort);

        var totalCount = await patients.CountAsync(cancellationToken);

        var items = await patients
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    /// <summary>Total/new/returning/visit counts for Patient Reports' summary cards — reuses
    /// the exact same filters GetPagedAsync applies (via BuildFilteredQuery), so the numbers
    /// always agree with what the table below them actually shows. "New" is the subset of the
    /// activity-scoped population (see PatientListQuery.From's own doc comment) whose
    /// registration itself falls in range; "Returning" is simply Total minus New.</summary>
    public async Task<(int TotalPatients, int NewPatients, int TotalVisits)> GetReportSummaryAsync(PatientListQuery query, CancellationToken cancellationToken)
    {
        var patients = BuildFilteredQuery(query);
        var totalPatients = await patients.CountAsync(cancellationToken);

        var newPatients = 0;
        var totalVisits = 0;
        if (query.From.HasValue && query.To.HasValue)
        {
            var from = HospitalTimeZone.ToUtc(query.From.Value);
            var to = HospitalTimeZone.ToUtc(query.To.Value);
            newPatients = await patients.CountAsync(p => p.CreatedAt >= from && p.CreatedAt <= to, cancellationToken);

            // Visits by patients matching every other filter, within range — reuses the same
            // patient-level filtered set (minus its own From/To clause, which is patient-level
            // activity, not a visit-level date filter) as the scope for "whose visits count".
            var patientIds = patients.Select(p => p.Id);
            totalVisits = await _dbContext.PatientVisits
                .Where(v => patientIds.Contains(v.PatientId) && v.CreatedAt >= from && v.CreatedAt <= to)
                .CountAsync(cancellationToken);
        }

        return (totalPatients, newPatients, totalVisits);
    }

    /// <summary>The most recent visit (with its Consultations, for the report table's
    /// Department column) for each of the given patients — deliberately fetched as a second,
    /// bounded query against just this page's ids (≤ PagedRequest.MaxPageSize) rather than a
    /// correlated subquery per row in GetPagedAsync's main query, so that query stays a plain
    /// indexable filter/sort/page. In-memory grouping (not EF GroupBy+Include, which doesn't
    /// compose cleanly) — bounded by how many visits this small id set can have, not by the
    /// tenant's total visit count.</summary>
    public async Task<IReadOnlyDictionary<Guid, PatientVisit>> GetLastVisitsAsync(IReadOnlyCollection<Guid> patientIds, CancellationToken cancellationToken)
    {
        if (patientIds.Count == 0) return new Dictionary<Guid, PatientVisit>();

        var visits = await _dbContext.PatientVisits
            .Include(v => v.Consultations)
            .Where(v => patientIds.Contains(v.PatientId))
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);

        return visits
            .GroupBy(v => v.PatientId)
            .ToDictionary(g => g.Key, g => g.First());
    }

    public async Task<IReadOnlyList<Patient>> GetExportRowsAsync(PatientListQuery query, int maxRows, CancellationToken cancellationToken)
    {
        var patients = ApplySort(
            BuildFilteredQuery(query).Include(p => p.Address).Include(p => p.Allergies).Include(p => p.EmergencyContacts).AsQueryable(),
            query.Sort);
        return await patients.Take(maxRows).ToListAsync(cancellationToken);
    }

    private IQueryable<Patient> BuildFilteredQuery(PatientListQuery query)
    {
        var patients = _dbContext.Patients.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";
            // The full name too, so "Kala Devi" finds a patient saved as Kala + Devi — first and
            // last name on their own each miss a search typed as the whole name.
            patients = patients.Where(p =>
                EF.Functions.ILike(p.FirstName, term) ||
                EF.Functions.ILike(p.LastName, term) ||
                EF.Functions.ILike(p.FirstName + " " + p.LastName, term) ||
                EF.Functions.ILike(p.Uhid, term) ||
                EF.Functions.ILike(p.PrimaryPhone, term));
        }

        // The dedicated filters below are independent and AND together — a receptionist
        // filling in more than one search box narrows the result further.
        if (!string.IsNullOrWhiteSpace(query.Name))
        {
            var term = $"%{query.Name.Trim()}%";
            patients = patients.Where(p =>
                EF.Functions.ILike(p.FirstName, term) || EF.Functions.ILike(p.LastName, term) || EF.Functions.ILike(p.FirstName + " " + p.LastName, term));
        }

        if (!string.IsNullOrWhiteSpace(query.Uhid))
        {
            var term = $"%{query.Uhid.Trim()}%";
            patients = patients.Where(p => EF.Functions.ILike(p.Uhid, term));
        }

        if (!string.IsNullOrWhiteSpace(query.Phone))
        {
            var term = $"%{query.Phone.Trim()}%";
            patients = patients.Where(p => EF.Functions.ILike(p.PrimaryPhone, term) || (p.SecondaryPhone != null && EF.Functions.ILike(p.SecondaryPhone, term)));
        }

        if (query.RequiresDataVerification.HasValue)
        {
            patients = patients.Where(p => p.RequiresDataVerification == query.RequiresDataVerification.Value);
        }

        if (query.RegisteredToday == true)
        {
            // Driven by patient_visits, not the patient record's own timestamps — OPD Billing
            // wants "who has a visit to bill today", which for a returning patient (registered
            // long ago) is about today's visit, not their original registration date.
            var todayStart = HospitalTimeZone.TodayStartUtc;
            var tomorrowStart = todayStart.AddDays(1);
            patients = patients.Where(p => _dbContext.PatientVisits.Any(v => v.PatientId == p.Id
                && ((v.CreatedAt >= todayStart && v.CreatedAt < tomorrowStart)
                    || (v.UpdatedAt.HasValue && v.UpdatedAt.Value >= todayStart && v.UpdatedAt.Value < tomorrowStart))));
        }

        if (query.Age.HasValue && query.Age.Value >= 0)
        {
            // Age isn't a stored column (Patient.Age is always derived from DateOfBirth), so
            // "age equals N" is expressed as the DateOfBirth range that produces age N today.
            var today = HospitalTimeZone.Today;
            var maxDateOfBirth = today.AddYears(-query.Age.Value);
            var minDateOfBirthExclusive = today.AddYears(-(query.Age.Value + 1));
            patients = patients.Where(p => p.DateOfBirth <= maxDateOfBirth && p.DateOfBirth > minDateOfBirthExclusive);
        }

        if (query.Gender.HasValue)
        {
            patients = patients.Where(p => p.Gender == query.Gender.Value);
        }

        if (query.BloodGroup.HasValue)
        {
            patients = patients.Where(p => p.BloodGroup == query.BloodGroup.Value);
        }

        if (query.DepartmentId.HasValue)
        {
            // Department lives on PatientVisitConsultation, not Patient — same EXISTS-via-
            // visits shape RegisteredToday above already uses.
            var departmentId = query.DepartmentId.Value;
            patients = patients.Where(p => _dbContext.PatientVisits.Any(v => v.PatientId == p.Id
                && v.Consultations.Any(c => c.DepartmentId == departmentId)));
        }

        // Model binding produces DateTime.Kind = Unspecified for a plain query-string date —
        // Npgsql rejects that against a `timestamp with time zone` column ("only UTC is
        // supported"), so it must be normalized before use (same fix as
        // PatientVisitRepository.GetPagedAsync). From/To are an "activity" scope — registered
        // OR visited in range, not registration-date alone — see PatientListQuery.From's own
        // doc comment for why.
        if (query.From.HasValue && query.To.HasValue)
        {
            var from = HospitalTimeZone.ToUtc(query.From.Value);
            var to = HospitalTimeZone.ToUtc(query.To.Value);
            patients = patients.Where(p =>
                (p.CreatedAt >= from && p.CreatedAt <= to) ||
                _dbContext.PatientVisits.Any(v => v.PatientId == p.Id && v.CreatedAt >= from && v.CreatedAt <= to));
        }

        // Registration date alone (ADR-129) — half-open, so back-to-back days never count a
        // patient twice.
        if (query.RegisteredFrom.HasValue)
        {
            var registeredFrom = HospitalTimeZone.ToUtc(query.RegisteredFrom.Value);
            patients = patients.Where(p => p.CreatedAt >= registeredFrom);
        }

        if (query.RegisteredTo.HasValue)
        {
            var registeredTo = HospitalTimeZone.ToUtc(query.RegisteredTo.Value);
            patients = patients.Where(p => p.CreatedAt < registeredTo);
        }

        return patients;
    }

    public async Task<Patient?> FindDuplicateAsync(string primaryPhone, string firstName, string lastName, string? idProofNumber, CancellationToken cancellationToken)
    {
        // Only the phone is matched in SQL (indexed, and a number is shared by a handful of
        // family members at most); the name and ID rule runs in memory, where
        // PatientDuplicateMatching can compare full names regardless of how they were split
        // between first and last name — see its doc comment for why that matters.
        var samePhone = await _dbContext.Patients
            .Where(p => p.PrimaryPhone == primaryPhone.Trim())
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

        return samePhone.FirstOrDefault(p =>
            PatientDuplicateMatching.IsSamePatient(p.FirstName, p.LastName, p.IdProofNumber, firstName, lastName, idProofNumber));
    }

    public string GetRowVersion(Patient patient)
        => _dbContext.Entry(patient).Property<uint>("xmin").CurrentValue.ToString();

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _dbContext.SaveChangesAsync(cancellationToken);

    private IQueryable<Patient> ApplySort(IQueryable<Patient> patients, string? sort)
    {
        if (string.IsNullOrWhiteSpace(sort))
        {
            return patients.OrderByDescending(p => p.CreatedAt);
        }

        var descending = sort.StartsWith('-');
        var field = descending ? sort[1..] : sort;

        return field.ToLowerInvariant() switch
        {
            "firstname" => descending ? patients.OrderByDescending(p => p.FirstName) : patients.OrderBy(p => p.FirstName),
            "lastname" => descending ? patients.OrderByDescending(p => p.LastName) : patients.OrderBy(p => p.LastName),
            // Shorter first, then as text: the number part has no leading zeros (ADR-173), so
            // plain text order would put P-2026-100000 before P-2026-40001.
            "uhid" => descending
                ? patients.OrderByDescending(p => p.Uhid.Length).ThenByDescending(p => p.Uhid)
                : patients.OrderBy(p => p.Uhid.Length).ThenBy(p => p.Uhid),
            "createdat" => descending ? patients.OrderByDescending(p => p.CreatedAt) : patients.OrderBy(p => p.CreatedAt),
            "lastvisitat" => ApplyLastVisitSort(patients, descending),
            _ => patients.OrderByDescending(p => p.CreatedAt),
        };
    }

    /// <summary>Orders by each patient's most recent visit (a correlated MAX subquery — an
    /// intentional exception to GetLastVisitsAsync's "no correlated subquery" note above, which
    /// is about avoiding one that fetches a full row-with-Includes per patient; this is a single
    /// scalar per row, the ordinary shape for "sort by last activity" and index-friendly given
    /// patient_visits(patient_id, created_at)). Falls back to the patient's own registration
    /// timestamp when they have zero visits yet, so a patient registered moments ago still sorts
    /// sensibly near the top of "recently active" rather than dropping to the very end on a null
    /// last-visit date — used by Billing's patient picker (see PatientPicker.tsx) to default to
    /// the most recently active patients instead of an empty "today only" list overnight.</summary>
    private IQueryable<Patient> ApplyLastVisitSort(IQueryable<Patient> patients, bool descending)
    {
        var withLastVisit = patients.Select(p => new
        {
            Patient = p,
            LastActivity = (DateTime?)_dbContext.PatientVisits.Where(v => v.PatientId == p.Id).Max(v => (DateTime?)v.CreatedAt) ?? p.CreatedAt,
        });

        return (descending ? withLastVisit.OrderByDescending(x => x.LastActivity) : withLastVisit.OrderBy(x => x.LastActivity))
            .Select(x => x.Patient);
    }
}
