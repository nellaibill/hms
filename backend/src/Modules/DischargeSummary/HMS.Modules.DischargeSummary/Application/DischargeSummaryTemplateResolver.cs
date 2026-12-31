using System.Text.RegularExpressions;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.IPD.Application;
using HMS.Modules.Masters.Application;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>Decides which form a discharge summary uses from the admission's department (ADR-283,
/// ADR-284). Read each time rather than stored on the summary, so correcting an admission's
/// department brings the right form with it.</summary>
internal interface IDischargeSummaryTemplateResolver
{
    /// <summary>The department's own form — or both the Obstetrics and the Gynaecology one, for a
    /// department that covers both.</summary>
    Task<IReadOnlyList<DischargeSummaryTemplate>> GetFormsForDepartmentAsync(Guid departmentId, CancellationToken cancellationToken);

    /// <summary>Standard when the admission can't be read.</summary>
    Task<IReadOnlyList<DischargeSummaryTemplate>> GetFormsForAdmissionAsync(Guid admissionId, CancellationToken cancellationToken);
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

    public async Task<IReadOnlyList<DischargeSummaryTemplate>> GetFormsForDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var result = await _departmentService.GetByIdAsync(departmentId, cancellationToken);
        if (!result.IsSuccess) return [DischargeSummaryTemplate.Standard];

        // The code only counts when the name says nothing: "Gynaecology" with the code "OBGYN" is
        // still Gynaecology.
        var forms = FormsFor(result.Value!.Name);
        if (forms.Count == 0) forms = FormsFor(result.Value.Code);
        return forms.Count == 0 ? [DischargeSummaryTemplate.Standard] : forms;
    }

    public async Task<IReadOnlyList<DischargeSummaryTemplate>> GetFormsForAdmissionAsync(Guid admissionId, CancellationToken cancellationToken)
    {
        var result = await _admissionService.GetByIdAsync(admissionId, cancellationToken);
        return result.IsSuccess
            ? await GetFormsForDepartmentAsync(result.Value!.DepartmentId, cancellationToken)
            : [DischargeSummaryTemplate.Standard];
    }

    /// <summary>The form to use out of <paramref name="forms"/>. Where the department leaves a
    /// choice, Standard until somebody has made it.</summary>
    internal static DischargeSummaryTemplate Pick(IReadOnlyList<DischargeSummaryTemplate> forms, DischargeSummaryTemplate? chosen)
        => forms.Count == 1 ? forms[0]
            : chosen is { } choice && forms.Contains(choice) ? choice
            : DischargeSummaryTemplate.Standard;

    /// <summary>Departments are named by each hospital, so this goes by the words in the name.</summary>
    private static List<DischargeSummaryTemplate> FormsFor(string departmentName)
    {
        if (OrthopaedicWord().IsMatch(departmentName)) return [DischargeSummaryTemplate.Orthopaedic];

        var forms = new List<DischargeSummaryTemplate>();
        if (ObstetricWord().IsMatch(departmentName)) forms.Add(DischargeSummaryTemplate.Obstetrics);
        if (GynaecologyWord().IsMatch(departmentName)) forms.Add(DischargeSummaryTemplate.Gynaecology);
        return forms;
    }

    /// <summary>"Ortho", "Orthopaedics", "Orthopedic Surgery", "Paediatric Orthopaedics" — but not
    /// "Orthodontics".</summary>
    [GeneratedRegex(@"\bortho(p|\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OrthopaedicWord();

    /// <summary>"Obstetrics", "Obs &amp; Gyn", "OB/GYN", "OBGYN", "OBG", "O&amp;G" — but not a bare
    /// "Obs", which can be an observation ward.</summary>
    [GeneratedRegex(@"\bobst|\bobs?\W*(and\W*)?gyn|\bobg\b|\bo\s*&\s*g\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ObstetricWord();

    /// <summary>"Gynaecology", "Gynecology", "Gynae Oncology", and the joint names above.</summary>
    [GeneratedRegex(@"gyn(a?ec|ae|\b)|\bobg\b|\bo\s*&\s*g\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GynaecologyWord();
}
