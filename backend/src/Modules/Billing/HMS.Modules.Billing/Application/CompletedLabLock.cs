using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Application;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// ADR-250: once the lab has completed a test on a bill (its results saved on the lab's result
/// page), the bill records a test already done, so a receptionist can't edit or cancel it any
/// more. Whoever can edit and cancel bills of any day (Admin and Super Admin, ADR-228/232) still
/// can, on today's bills and older ones. Checked after the bill's own rules and the completed-scan
/// lock (ADR-212), so a bill those already stop behaves as before, and a bill with no completed
/// lab test isn't touched.
/// </summary>
internal static class CompletedLabLock
{
    /// <summary>When the lab last completed a test on the bill, or null when none is or the bill
    /// has no lab test. Best-effort, like the lab's started-test check: if the Laboratory module
    /// can't be asked, no test counts as completed.</summary>
    public static async Task<DateTime?> CompletedAtAsync(Invoice invoice, ILabOrderService labOrders, ILogger logger, CancellationToken cancellationToken)
    {
        if (!invoice.Items.Any(i => i.BillingType == BillingType.Laboratory))
        {
            return null;
        }

        try
        {
            return await labOrders.GetTestsCompletedAtAsync(invoice.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Laboratory: could not check whether the lab has completed tests on invoice '{InvoiceId}' — treated as none.", invoice.Id);
            return null;
        }
    }

    public static string? EditReason(DateTime? completedAt, bool canChangeAnyDay) => Reason(completedAt, canChangeAnyDay, "edited", "edit");

    public static string? CancelReason(DateTime? completedAt, bool canChangeAnyDay) => Reason(completedAt, canChangeAnyDay, "cancelled", "cancel");

    /// <summary>Why this caller can't edit or cancel the bill, or null when no lab test on it is
    /// completed or the caller can change bills of any day.</summary>
    private static string? Reason(DateTime? completedAt, bool canChangeAnyDay, string done, string verb)
    {
        if (canChangeAnyDay || completedAt is not { } doneAt)
        {
            return null;
        }

        return $"The lab has already completed the lab tests on this bill ({CompletedScanLock.FormatIndiaTime(doneAt)}), so this bill can't be {done}. Only an Admin or a Super Admin can {verb} it now.";
    }
}
