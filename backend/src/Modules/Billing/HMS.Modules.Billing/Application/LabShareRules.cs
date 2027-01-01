using HMS.Modules.Masters.Contracts;

namespace HMS.Modules.Billing.Application;

/// <summary>A lab line's fixed split (ADR-286): the hospital's percentage, and the outside lab that
/// gets the rest — null when it is our own lab.</summary>
internal readonly record struct LabShare(decimal HospitalSharePercent, Guid? OutsideLabId);

/// <summary>
/// ADR-286: the fixed split entered in Masters for a lab test or package, copied onto the bill line
/// when it is billed so a later Masters change can't move past months' money between the hospital
/// and the labs — as LineCostRules does for the cost (ADR-153). Null when Masters has no percentage
/// for it: the line then stores neither part, and the Lab Collection report reads Masters for it.
/// </summary>
internal static class LabShareRules
{
    public static LabShare? LabTest(DiagnosticServiceResponse? service)
        => service?.HospitalSharePercent is decimal percent ? new LabShare(percent, service.IsOutsourced ? service.ProviderId : null) : null;

    public static LabShare? LabPackage(DiagnosticPackageResponse? package)
        => package?.HospitalSharePercent is decimal percent ? new LabShare(percent, package.ProviderId) : null;
}
