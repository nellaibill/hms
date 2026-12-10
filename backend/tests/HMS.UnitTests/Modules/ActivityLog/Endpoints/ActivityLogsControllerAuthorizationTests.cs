using System.Reflection;
using FluentAssertions;
using HMS.Modules.ActivityLog.Endpoints;
using HMS.Shared.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace HMS.UnitTests.Modules.ActivityLog.Endpoints;

// ADR-150, ADR-236: the Activity Log (every user's actions) is the hospital Super Admin's, or a role's
// whose Activity Log switch is on — a doctor's or receptionist's role holding
// identity-administration.view is not enough. SuperAdminOrPermissionAuthorizationHandlerTests covers
// the check itself.
public class ActivityLogsControllerAuthorizationTests
{
    [Fact]
    public void EveryActivityLogRead_NeedsASuperAdminSignInOrTheActivityLogSwitch()
    {
        var actions = typeof(ActivityLogsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpGetAttribute>().Any())
            .ToList();

        actions.Should().NotBeEmpty();
        actions.Should().AllSatisfy(action =>
        {
            action.GetCustomAttributes<RequireSuperAdminOrPermissionAttribute>().Should().ContainSingle()
                .Which.PermissionKeys.Should().Equal("identity-administration.activity-log");
            action.GetCustomAttributes<RequirePermissionAttribute>().Should().BeEmpty();
        });
    }
}
