using System.Security.Claims;
using FluentAssertions;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Xunit;

namespace HMS.UnitTests.Shared.Infrastructure;

public class ClaimsPrincipalExtensionsTests
{
    private static ClaimsPrincipal PrincipalWith(Guid? consultantId, string? roleName)
    {
        var claims = new List<Claim>();
        if (consultantId is not null)
        {
            claims.Add(new Claim("ConsultantId", consultantId.Value.ToString()));
        }
        if (roleName is not null)
        {
            claims.Add(new Claim("RoleName", roleName));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims));
    }

    [Fact]
    public void GetScopedConsultantId_ReturnsNull_WhenNoConsultantIdClaim()
    {
        var user = PrincipalWith(consultantId: null, roleName: "Doctor / Consultant");

        user.GetScopedConsultantId().Should().BeNull();
    }

    [Fact]
    public void GetScopedConsultantId_ReturnsNull_WhenLinkedButRoleIsNotConsultant()
    {
        // Mirrors a Super Admin or Admin who happens to also be linked to a consultant
        // record — the link is independent of role (User.ConsultantId), so it must not
        // restrict an administrative role's visibility.
        var consultantId = Guid.NewGuid();
        var user = PrincipalWith(consultantId, roleName: "Hospital Administrator");

        user.GetScopedConsultantId().Should().BeNull();
    }

    [Fact]
    public void GetScopedConsultantId_ReturnsConsultantId_WhenLinkedAndRoleContainsConsultant()
    {
        var consultantId = Guid.NewGuid();
        var user = PrincipalWith(consultantId, roleName: "Doctor / Consultant");

        user.GetScopedConsultantId().Should().Be(consultantId);
    }

    [Fact]
    public void GetScopedConsultantId_MatchesRoleNameCaseInsensitively()
    {
        var consultantId = Guid.NewGuid();
        var user = PrincipalWith(consultantId, roleName: "CONSULTANT");

        user.GetScopedConsultantId().Should().Be(consultantId);
    }

    // ADR-280: only a Super Admin and an Admin — by login type, or a role named "Admin", which
    // signs in as "staff" — see any day in Accounts and Finance. ADR-281: the others start yesterday.
    [Theory]
    [InlineData("superAdmin", "Super Admin", true)]
    [InlineData("admin", "Hospital Administrator", true)]
    [InlineData("staff", "Admin", true)]
    [InlineData("staff", " admin ", true)]
    [InlineData("receptionist", "Receptionist", false)]
    [InlineData("accounts", "Accountant", false)]
    [InlineData("doctor", "Doctor / Consultant", false)]
    [InlineData("staff", "OP Staff", false)]
    [InlineData("staff", "Administration Clerk", false)]
    [InlineData(null, null, false)]
    public void GetEarliestVisible_IsTheStartOfYesterdayInIndia_ExceptForAnAdminOrSuperAdmin(string? loginType, string? roleName, bool anyDay)
    {
        var claims = new List<Claim>();
        if (loginType is not null) claims.Add(new Claim("LoginType", loginType));
        if (roleName is not null) claims.Add(new Claim("RoleName", roleName));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims));

        user.CanViewPastDays().Should().Be(anyDay);
        user.GetEarliestVisibleDay().Should().Be(anyDay ? null : HospitalTimeZone.Today.AddDays(-1));
        user.GetEarliestVisible().Should().Be(anyDay ? null : new DateTimeOffset(HospitalTimeZone.TodayStartUtc.AddDays(-1), TimeSpan.Zero));
    }

    [Fact]
    public void GetConsultantId_ReturnsNull_WhenClaimIsMissing()
    {
        var user = PrincipalWith(consultantId: null, roleName: null);

        user.GetConsultantId().Should().BeNull();
    }
}
