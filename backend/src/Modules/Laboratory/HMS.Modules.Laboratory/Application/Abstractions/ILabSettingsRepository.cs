using HMS.Modules.Laboratory.Domain;

namespace HMS.Modules.Laboratory.Application.Abstractions;

/// <summary>The hospital's single lab-settings row (ADR-208). Null until it is first saved.</summary>
internal interface ILabSettingsRepository
{
    Task<LabSettings?> GetAsync(CancellationToken cancellationToken);

    Task AddAsync(LabSettings settings, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
