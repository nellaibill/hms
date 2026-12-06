using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Domain;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Laboratory.Infrastructure.Repositories;

internal class LabSettingsRepository : ILabSettingsRepository
{
    private readonly LaboratoryDbContext _dbContext;

    public LabSettingsRepository(LaboratoryDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // Oldest first, in case two first-ever saves raced and both inserted a row: every reader
    // then agrees on the same one.
    public Task<LabSettings?> GetAsync(CancellationToken cancellationToken)
        => _dbContext.LabSettings.OrderBy(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(LabSettings settings, CancellationToken cancellationToken)
        => await _dbContext.LabSettings.AddAsync(settings, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _dbContext.SaveChangesAsync(cancellationToken);
}
