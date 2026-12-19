using HMS.Modules.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Identity.Infrastructure;

internal class UserNameLookup : IUserNameLookup
{
    private readonly IdentityDbContext _dbContext;

    public UserNameLookup(IdentityDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        // IgnoreQueryFilters: the filter hides deleted users.
        var users = await _dbContext.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.LastName })
            .ToListAsync(cancellationToken);

        return users.ToDictionary(u => u.Id, u => $"{u.FirstName} {u.LastName}".Trim());
    }
}
