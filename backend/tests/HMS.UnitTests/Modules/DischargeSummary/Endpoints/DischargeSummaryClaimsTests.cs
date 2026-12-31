using System.Security.Claims;
using FluentAssertions;
using HMS.Modules.DischargeSummary.Endpoints;
using Xunit;

namespace HMS.UnitTests.Modules.DischargeSummary.Endpoints;

public class DischargeSummaryClaimsTests
{
    [Theory]
    [InlineData("superAdmin", "Super Admin", true)]
    [InlineData("admin", "Hospital Administrator", true)]
    [InlineData("staff", "Admin", true)] // LHS's own Admin role
    [InlineData("staff", " admin ", true)]
    [InlineData("doctor", "Doctor / Consultant", false)]
    [InlineData("staff", "OP Staff", false)]
    [InlineData("staff", "Administration Clerk", false)]
    [InlineData("nurse", "Nurse", false)]
    public void IsAdminOrSuperAdmin_GoesByLoginTypeOrTheRoleNamedAdmin(string loginType, string roleName, bool expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("LoginType", loginType), new Claim("RoleName", roleName)]));

        user.IsAdminOrSuperAdmin().Should().Be(expected);
    }

    [Fact]
    public void IsAdminOrSuperAdmin_WithoutClaims_IsFalse()
        => new ClaimsPrincipal(new ClaimsIdentity()).IsAdminOrSuperAdmin().Should().BeFalse();
}
