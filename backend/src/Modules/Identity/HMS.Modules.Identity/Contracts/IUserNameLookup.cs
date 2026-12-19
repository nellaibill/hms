namespace HMS.Modules.Identity.Contracts;

/// <summary>
/// Staff members' names by user id (ADR-264), for another module to show who did something it
/// recorded — Billing prints who made a bill. In Contracts because other modules may use only
/// Identity's Contracts, and it gives out nothing but the name.
/// </summary>
public interface IUserNameLookup
{
    /// <summary>"First Last" of each user found, by id; a user not found is left out. Includes
    /// deactivated and deleted users, since what they did stays theirs.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
