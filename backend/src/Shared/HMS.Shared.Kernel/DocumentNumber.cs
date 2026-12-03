namespace HMS.Shared.Kernel;

/// <summary>
/// The business numbers staff read and print — UHID ("P-2026-40123"), OP No/IP No, Adm No,
/// invoice, lab order and pharmacy document numbers — all "{prefix}-{yyyy}-{sequence}". The
/// sequence never restarts, so it alone keeps a number unique; the year is a label for the year
/// the number was issued. That year is the hospital's year (India Standard Time, ADR-147), never
/// the UTC year, which still says the old year until 5:30 AM IST on 1 January. The sequence has
/// no leading zeros and no fixed width: 51, 40051, 100000, 1234567 (ADR-173).
/// </summary>
public static class DocumentNumber
{
    /// <summary>The number for a sequence value issued now, by the server's clock.</summary>
    public static string Format(string prefix, long sequence) => Format(prefix, sequence, DateTime.UtcNow);

    /// <summary>The number for a sequence value issued at a given UTC instant.</summary>
    public static string Format(string prefix, long sequence, DateTime utcNow)
        => $"{prefix}-{HospitalTimeZone.DateAt(utcNow).Year:D4}-{sequence}";
}
