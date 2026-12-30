using FluentAssertions;
using HMS.Modules.Identity.Infrastructure.Seed;
using HMS.Shared.Kernel;
using Xunit;

namespace HMS.UnitTests.Modules.Identity.Infrastructure.Seed;

public class PermissionSeedDataTests
{
    private static string Read(object permission, string property) =>
        (string)permission.GetType().GetProperty(property)!.GetValue(permission)!;

    /// <summary>ADR-217: login strips every permission whose module isn't in the hospital's
    /// enabled modules, which default to ModuleCatalog.All. A permission module missing from the
    /// catalog is stripped at every hospital, as laboratory.create/edit were until it was added.</summary>
    [Fact]
    public void EveryPermissionModule_IsInTheModuleCatalog()
    {
        var modules = PermissionSeedData.GetPermissions().Select(permission => Read(permission, "Module")).Distinct();

        modules.Should().BeSubsetOf(ModuleCatalog.All, "a module missing from ModuleCatalog is stripped from every sign-in (add it, plus a Platform migration that backfills platform.tenants.enabled_modules)");
    }

    [Fact]
    public void EveryCatalogModule_HasPermissions()
    {
        var modules = PermissionSeedData.GetPermissions().Select(permission => Read(permission, "Module")).ToHashSet();

        ModuleCatalog.All.Should().OnlyContain(module => modules.Contains(module));
    }
}
