using System.Reflection;
using FluentAssertions;
using HMS.Modules.Identity.Endpoints;
using HMS.Shared.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace HMS.UnitTests.Modules.Identity.Endpoints;

// ADR-236: roles and logins are changed by the hospital's Super Admin alone. Every other
// Super-Admin-only screen became a role switch, so every save on Roles and Users needs the Super
// Admin sign-in whatever permissions a role is given; reading stays permission-based.
public class RolesAndUsersSuperAdminOnlyTests
{
    public static TheoryData<Type> Controllers => new() { typeof(RolesController), typeof(UsersController) };

    private static List<MethodInfo> Actions(Type controller, Func<HttpMethodAttribute, bool> verb) => controller
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any(verb))
        .ToList();

    [Theory]
    [MemberData(nameof(Controllers))]
    public void EverySave_NeedsTheSuperAdminSignIn(Type controller)
    {
        var saves = Actions(controller, attribute => attribute is not HttpGetAttribute);

        saves.Should().NotBeEmpty();
        saves.Should().AllSatisfy(action =>
            action.GetCustomAttributes<AuthorizeAttribute>().Should().Contain(a => a.Policy == HospitalPolicies.SuperAdmin, action.Name));
    }

    [Theory]
    [MemberData(nameof(Controllers))]
    public void Reading_StaysPermissionBased(Type controller)
    {
        var reads = Actions(controller, attribute => attribute is HttpGetAttribute);

        reads.Should().NotBeEmpty();
        reads.Should().AllSatisfy(action =>
            action.GetCustomAttributes<AuthorizeAttribute>().Should().NotContain(a => a.Policy == HospitalPolicies.SuperAdmin, action.Name));
    }
}
