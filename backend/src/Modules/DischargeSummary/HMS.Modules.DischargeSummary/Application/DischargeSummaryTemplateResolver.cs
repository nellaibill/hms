using System.Text.RegularExpressions;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.IPD.Application;
using HMS.Modules.Masters.Application;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>Decides which form a discharge summary uses from the admission's department (ADR-283).
/// Read each time rather than stored on the summary, so correcting an admission's department
/// brings the right form with it.</summary>
internal interface IDischargeSummaryTemplateResolver
{
    Task<DischargeSummaryTemplate> ResolveForDepartmentAsync(Guid departmentId, CancellationToken cancellationToken);

    /// <summary>Standard when the admission can't be read.</summary>
    Task<DischargeSummaryTemplate> ResolveForAdmissionAsync(Guid admissionId, CancellationToken cancellationToken);
}

internal partial class DischargeSummaryTemplateResolver : IDischargeSummaryTemplateResolver
{
    private readonly IAdmissionService _admissionService;
    private readonly IDepartmentService _departmentService;

    public DischargeSummaryTemplateResolver(IAdmissionService admissionService, IDepartmentService departmentService)
    {
        _admissionService = admissionService;
        _departmentService = departmentService;
    }

    public async Task<DischargeSummaryTemplate> ResolveForDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var result = await _departmentService.GetByIdAsync(departmentId, cancellationToken);
        return result.IsSuccess && (IsOrthopaedic(result.Value!.Name) || IsOrthopaedic(result.Value.Code))
            ? DischargeSummaryTemplate.Orthopaedic
            : DischargeSummaryTemplate.Standard;
    }

    public async Task<DischargeSummaryTemplate> ResolveForAdmissionAsync(Guid admissionId, CancellationToken cancellationToken)
    {
        var result = await _admissionService.GetByIdAsync(admissionId, cancellationToken);
        return result.IsSuccess
            ? await ResolveForDepartmentAsync(result.Value!.DepartmentId, cancellationToken)
            : DischargeSummaryTemplate.Standard;
    }

    /// <summary>Departments are named by each hospital, so this goes by the word: "Ortho",
    /// "Orthopaedics", "Orthopedic Surgery", "Paediatric Orthopaedics" — but not
    /// "Orthodontics".</summary>
    internal static bool IsOrthopaedic(string departmentName) => OrthopaedicWord().IsMatch(departmentName);

    [GeneratedRegex(@"\bortho(p|\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrthopaedicWord();
}
