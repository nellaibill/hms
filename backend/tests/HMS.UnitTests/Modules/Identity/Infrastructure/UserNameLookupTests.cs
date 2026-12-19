using FluentAssertions;
using HMS.Modules.Identity.Domain;
using HMS.Modules.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HMS.UnitTests.Modules.Identity.Infrastructure;

/// <summary>ADR-264: staff names by id, run through EF Core with Identity's real model, so the
/// filter that hides deleted users is in play.</summary>
public class UserNameLookupTests
{
    private readonly DbContextOptions<IdentityDbContext> _options = new DbContextOptionsBuilder<IdentityDbContext>()
        .UseInMemoryDatabase($"identity-{Guid.NewGuid():N}")
        .Options;

    private static User Staff(string username, string firstName, string lastName) =>
        User.Create(username, firstName, lastName, $"{username}@hospital.test", null, Guid.NewGuid(), createdBy: null);

    [Fact]
    public async Task GetNamesAsync_GivesTheNamesAskedFor_WithDeactivatedAndDeletedStaff()
    {
        var active = Staff("ponmalar", "Ponmalar", "Sudalai");
        var deactivated = Staff("esakki", "Esakki", "Muthu");
        deactivated.Deactivate(null);
        var deleted = Staff("valli", "Valli", "Nayagam");
        deleted.SoftDelete(null);
        var notAskedFor = Staff("kavitha", "Kavitha", "Perumal");
        await using (var db = new IdentityDbContext(_options))
        {
            db.Users.AddRange(active, deactivated, deleted, notAskedFor);
            await db.SaveChangesAsync();
        }

        await using var read = new IdentityDbContext(_options);
        var names = await new UserNameLookup(read).GetNamesAsync([active.Id, deactivated.Id, deleted.Id, Guid.NewGuid()], CancellationToken.None);

        names.Should().BeEquivalentTo(new Dictionary<Guid, string>
        {
            [active.Id] = "Ponmalar Sudalai",
            [deactivated.Id] = "Esakki Muthu",
            [deleted.Id] = "Valli Nayagam",
        });
    }
}
