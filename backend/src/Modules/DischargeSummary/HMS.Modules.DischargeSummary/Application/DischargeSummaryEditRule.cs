using HMS.Modules.DischargeSummary.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.DischargeSummary.Application;

/// <summary>
/// Until when a discharge summary can still be changed (ADR-285), whichever form it is on. A draft
/// always can. Once finalized, it stays open until the end of that day, and after it only to an
/// Admin or Super Admin.
/// </summary>
internal static class DischargeSummaryEditRule
{
    /// <param name="today">The hospital's date (HospitalTimeZone.Today).</param>
    public static bool CanEdit(DischargeSummaryStatus status, DateTime? finalizedAt, bool canEditAnyDay, DateOnly today)
        => status == DischargeSummaryStatus.Draft
            || canEditAnyDay
            || (finalizedAt is { } at && HospitalTimeZone.DateAt(at) == today);
}
