using HMS.Shared.Kernel;

namespace HMS.Modules.IPD.Application;

/// <summary>
/// Until when a recorded advance can be corrected (ADR-290): on the day it was taken, or on any
/// later day by someone who may edit bills from any day — and never once the final bill is made,
/// because its lines are already paid by the advance's amount and mode (ADR-257).
/// </summary>
internal static class AdvanceEditRule
{
    /// <summary>Why it can't be changed now, or null when it can.</summary>
    /// <param name="takenAtUtc">When the advance was recorded.</param>
    /// <param name="isFinalBillMade">The admission already has its final bill.</param>
    /// <param name="canEditAnyDay">The caller may edit bills from any day (ADR-232).</param>
    /// <param name="today">The hospital's day now.</param>
    public static string? BlockReason(DateTime takenAtUtc, bool isFinalBillMade, bool canEditAnyDay, DateOnly today)
    {
        if (isFinalBillMade)
        {
            return "The final bill has already been made, so this admission's advances can't be changed.";
        }

        return canEditAnyDay || HospitalTimeZone.DateAt(takenAtUtc) == today
            ? null
            : "This advance was recorded on an earlier day. Your role can change only today's advances.";
    }
}
