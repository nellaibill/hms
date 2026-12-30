using System.Globalization;
using HMS.Modules.Billing.Domain;
using HMS.Shared.Kernel;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// ADR-212: once the scan room has completed a scan on a bill (ADR-211), the bill records a
/// service already given, so only an Admin or a Super Admin (ADR-228) can still edit or cancel
/// it. Edit Bill and cancellation check this after all their own rules, so a bill those rules
/// already stop behaves as before, and a bill with no completed scan isn't touched.
/// </summary>
internal static class CompletedScanLock
{
    /// <summary>When the bill's last scan was completed, or null when none is.</summary>
    public static DateTime? CompletedAt(Invoice invoice) => invoice.Items.Max(i => i.ScanCompletedAt);

    public static string? EditReason(Invoice invoice, bool isAdminOrSuperAdmin) => Reason(invoice, isAdminOrSuperAdmin, "edited", "edit");

    public static string? CancelReason(Invoice invoice, bool isAdminOrSuperAdmin) => Reason(invoice, isAdminOrSuperAdmin, "cancelled", "cancel");

    /// <summary>Why this caller can't edit or cancel the bill, or null when nothing on it is a
    /// completed scan or the caller is signed in as an Admin or a Super Admin.</summary>
    private static string? Reason(Invoice invoice, bool isAdminOrSuperAdmin, string done, string verb)
    {
        if (isAdminOrSuperAdmin || CompletedAt(invoice) is not { } doneAt)
        {
            return null;
        }

        return $"The patient has already completed the scan ({FormatIndiaTime(doneAt)}), so this bill can't be {done}. Only an Admin or a Super Admin can {verb} it now.";
    }

    /// <summary>"07/12/2026 7:21 AM" in India time (ADR-147).</summary>
    public static string FormatIndiaTime(DateTime utc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), HospitalTimeZone.India).ToString("dd/MM/yyyy h:mm tt", CultureInfo.InvariantCulture);
}
