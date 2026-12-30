using System.Security.Claims;
using FluentAssertions;
using HMS.Shared.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace HMS.UnitTests.Shared.Infrastructure;

// ADR-236: Activity Log and Backup are a Super Admin's sign-in or a role with the switch on.
public class SuperAdminOrPermissionAuthorizationHandlerTests
{
    private static async Task<AuthorizationHandlerContext> HandleAsync(string loginType, string[] callerPermissions, params string[] required)
    {
        var claims = callerPermissions.Select(p => new Claim("Permission", p)).Append(new Claim("LoginType", loginType));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
        var context = new AuthorizationHandlerContext([new SuperAdminOrPermissionRequirement(required)], user, resource: null);
        await new SuperAdminOrPermissionAuthorizationHandler().HandleAsync(context);
        return context;
    }

    [Theory]
    [InlineData("superAdmin")]
    [InlineData("SUPERADMIN")]
    public async Task Succeeds_ForASuperAdminSignIn_EvenWithoutTheKey(string loginType)
    {
        // A Super Admin session opened before the key existed carries no claim for it.
        var context = await HandleAsync(loginType, ["identity-administration.view"], "identity-administration.backup");

        context.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("staff")]
    [InlineData("receptionist")]
    public async Task Succeeds_ForAnotherSignInWhoseRoleHasTheSwitchOn(string loginType)
    {
        var context = await HandleAsync(loginType, ["identity-administration.activity-log"], "identity-administration.activity-log");

        context.HasSucceeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("staff")]
    [InlineData("doctor")]
    [InlineData("admin")]
    public async Task Fails_ForAnotherSignInWithoutTheSwitch_WhateverElseItHolds(string loginType)
    {
        var context = await HandleAsync(loginType, ["identity-administration.view", "identity-administration.edit", "finance-billing.view"], "identity-administration.backup");

        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public void Requirement_RejectsAnEmptyList()
    {
        var act = () => new SuperAdminOrPermissionRequirement([]);

        act.Should().Throw<ArgumentException>();
    }
}
