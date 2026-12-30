namespace HMS.Modules.Laboratory.Endpoints;

/// <summary>
/// The permission keys the lab endpoints check (ADR-215). Reading needs diagnostics.view.
/// Entering results and the steps before them need diagnostics.create or laboratory.create;
/// verifying, reports and saving reference ranges need diagnostics.edit or laboratory.edit.
/// The laboratory.* pair is the lab's own: a role such as Lab Technician can work the whole
/// Laboratory Workflow with it, without diagnostics.create/edit, which also add and edit lab
/// and radiology tests, packages, prices and doctor shares in Masters.
/// </summary>
internal static class LabPermissions
{
    public const string View = "diagnostics.view";
    public const string DiagnosticsCreate = "diagnostics.create";
    public const string DiagnosticsEdit = "diagnostics.edit";
    public const string LabCreate = "laboratory.create";
    public const string LabEdit = "laboratory.edit";
}
