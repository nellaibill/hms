using System.Reflection;
using FluentAssertions;
using HMS.Modules.Identity.Infrastructure.Seed;
using HMS.Modules.Laboratory.Endpoints;
using HMS.Shared.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Endpoints;

/// <summary>ADR-215: the Laboratory Workflow's working steps open with the Diagnostics
/// create/edit permissions or the lab's own laboratory.create/edit, so a Lab Technician can
/// work the lab without the Diagnostics permissions that also edit Masters' tests and prices.
/// Reading stays on diagnostics.view.</summary>
public class LabPermissionsTests
{
    private static readonly string[] EnterResults = ["diagnostics.create", "laboratory.create"];
    private static readonly string[] Verify = ["diagnostics.edit", "laboratory.edit"];

    private static IEnumerable<MethodInfo> Actions(Type controller) =>
        controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any());

    private static string[] SinglePermission(MethodInfo action) =>
        action.GetCustomAttributes<RequirePermissionAttribute>()
            .SelectMany(attribute => attribute.GetRequirements().OfType<PermissionRequirement>())
            .Select(requirement => requirement.PermissionKey)
            .ToArray();

    private static string[] AnyOf(MethodInfo action) =>
        action.GetCustomAttributes<RequireAnyPermissionAttribute>().SelectMany(attribute => attribute.PermissionKeys).ToArray();

    [Theory]
    [InlineData(typeof(LabOrdersController))]
    [InlineData(typeof(LabReferenceRangesController))]
    public void EveryAction_ReadsWithDiagnosticsView_OrWorksWithDiagnosticsOrLaboratory(Type controller)
    {
        foreach (var action in Actions(controller))
        {
            var single = SinglePermission(action);
            var anyOf = AnyOf(action);

            if (single.Length > 0)
            {
                single.Should().Equal(["diagnostics.view"], $"{action.Name} only reads");
                anyOf.Should().BeEmpty();
            }
            else
            {
                var opensWithLabCreate = anyOf.OrderBy(key => key).SequenceEqual(EnterResults.OrderBy(key => key));
                var opensWithLabEdit = anyOf.OrderBy(key => key).SequenceEqual(Verify.OrderBy(key => key));
                (opensWithLabCreate || opensWithLabEdit).Should().BeTrue(
                    $"{action.Name} must open with diagnostics.create or laboratory.create, or diagnostics.edit or laboratory.edit; it has [{string.Join(", ", anyOf)}]");
            }
        }
    }

    [Theory]
    [InlineData(nameof(LabOrdersController.CollectSample))]
    [InlineData(nameof(LabOrdersController.RejectSample))]
    [InlineData(nameof(LabOrdersController.RequestRecollection))]
    [InlineData(nameof(LabOrdersController.ReceiveSample))]
    [InlineData(nameof(LabOrdersController.StartProcessing))]
    [InlineData(nameof(LabOrdersController.SaveResultDraft))]
    [InlineData(nameof(LabOrdersController.SaveOrderResults))]
    [InlineData(nameof(LabOrdersController.SubmitForVerification))]
    public void ResultEntrySteps_OpenWithDiagnosticsOrLaboratoryCreate(string actionName)
    {
        AnyOf(typeof(LabOrdersController).GetMethod(actionName)!).Should().BeEquivalentTo(EnterResults);
    }

    [Theory]
    [InlineData(nameof(LabOrdersController.Verify))]
    [InlineData(nameof(LabOrdersController.RejectForCorrection))]
    [InlineData(nameof(LabOrdersController.GenerateReport))]
    [InlineData(nameof(LabOrdersController.ReleaseReport))]
    public void VerifyAndReportSteps_OpenWithDiagnosticsOrLaboratoryEdit(string actionName)
    {
        AnyOf(typeof(LabOrdersController).GetMethod(actionName)!).Should().BeEquivalentTo(Verify);
    }

    [Fact]
    public void SavingReferenceRanges_OpensWithDiagnosticsOrLaboratoryEdit()
    {
        AnyOf(typeof(LabReferenceRangesController).GetMethod(nameof(LabReferenceRangesController.Update))!).Should().BeEquivalentTo(Verify);
    }

    [Fact]
    public void TheLaboratoryPermissions_AreInTheSeededCatalog()
    {
        var keys = PermissionSeedData.GetPermissions()
            .Select(permission => (string)permission.GetType().GetProperty("Key")!.GetValue(permission)!)
            .ToList();

        keys.Should().Contain(["laboratory.create", "laboratory.edit"]);
        keys.Should().NotContain(["laboratory.view", "laboratory.delete"], "the Roles screen shows only Create and Edit for Laboratory Workflow");
    }
}
