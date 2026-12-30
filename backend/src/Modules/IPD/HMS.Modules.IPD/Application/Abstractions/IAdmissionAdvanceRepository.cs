using HMS.Modules.IPD.Domain;

namespace HMS.Modules.IPD.Application.Abstractions;

/// <summary>
/// Defined here (Application) and implemented in Infrastructure, per the dependency
/// inversion rule in docs/DeveloperHandbook.md — Application never references EF Core types.
/// </summary>
internal interface IAdmissionAdvanceRepository
{
    Task AddAsync(AdmissionAdvance advance, CancellationToken cancellationToken);

    Task<IReadOnlyList<AdmissionAdvance>> GetByAdmissionIdAsync(Guid admissionId, CancellationToken cancellationToken);

    /// <summary>Advances taken in [<paramref name="fromUtc"/>, <paramref name="toUtc"/>), oldest
    /// first, each with its admission's number and patient — collections (ADR-257).</summary>
    Task<IReadOnlyList<(AdmissionAdvance Advance, string AdmissionNumber, Guid PatientId)>> GetTakenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
