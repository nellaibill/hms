using System.Security.Claims;
using FluentAssertions;
using HMS.Modules.IPD.Endpoints;
using Xunit;

namespace HMS.UnitTests.Modules.IPD.Endpoints;

public class AdvanceClaimsTests
{
    [Theory]
    [InlineData("staff", "", false, false)]
    [InlineData("staff", "finance-billing.create", false, false)]
    [InlineData("staff", "finance-billing.bill-edit", false, false)]
    [InlineData("staff", "finance-billing.create,finance-billing.bill-edit", true, false)]
    [InlineData("staff", "finance-billing.create,finance-billing.bill-edit-any-day", true, true)]
    [InlineData("superAdmin", "finance-billing.create", true, true)]
    public void AdvancesFollowTheEditBillSwitches(string loginType, string permissions, bool canEdit, bool canEditAnyDay)
    {
        var claims = permissions.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(key => new Claim("Permission", key)).Append(new Claim("LoginType", loginType));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims));

        user.CanEditAdvances().Should().Be(canEdit);
        user.CanEditAdvancesAnyDay().Should().Be(canEditAnyDay);
    }
}
