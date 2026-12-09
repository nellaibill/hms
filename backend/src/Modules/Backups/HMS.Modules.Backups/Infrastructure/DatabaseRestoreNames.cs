using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HMS.Shared.Kernel;

namespace HMS.Modules.Backups.Infrastructure;

/// <summary>
/// The pure parts of a restore (ADR-227): the names of the databases it creates, which
/// databases count as a hospital's previous copies, and which backup entries pg_restore skips.
/// Times in names are India Standard Time by the server clock (ADR-147), so
/// "hms_lhs_old_20261209_1530" reads as 3:30 PM on 9 Dec in the hospital.
/// </summary>
internal static partial class DatabaseRestoreNames
{
    /// <summary>Postgres truncates identifiers past 63 bytes, which would quietly rename
    /// the wrong thing, so longer names are refused instead.</summary>
    public const int MaxIdentifierLength = 63;

    private const string PreviousCopyMarker = "_old_";

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex SafeIdentifierPattern();

    // "; 2; 3079 26316 EXTENSION - vector " / "7051; 0 0 COMMENT - EXTENSION vector "
    [GeneratedRegex(@"^\d+;\s+\d+\s+\d+\s+(?:EXTENSION\s+-\s+(?<name>\S+)|COMMENT\s+-\s+EXTENSION\s+(?<name>\S+))")]
    private static partial Regex ExtensionEntryPattern();

    /// <summary>The same rule hospital provisioning uses for database names, plus the length cap.</summary>
    public static bool IsSafeIdentifier(string name)
        => name.Length <= MaxIdentifierLength && SafeIdentifierPattern().IsMatch(name);

    /// <summary>The database a backup is restored into before it replaces the live one:
    /// "hms_lhs_restoring_20261209153012".</summary>
    public static string Replacement(string databaseName, DateTimeOffset utcNow)
        => $"{databaseName}_restoring_{ToIndia(utcNow):yyyyMMddHHmmss}";

    /// <summary>The name the replaced data is kept under, "hms_lhs_old_20261209_1530" — the
    /// same pattern as the copies made by hand before this feature — with "_2", "_3"… for a
    /// second restore in the same minute.</summary>
    public static string PreviousCopy(string databaseName, DateTimeOffset utcNow, int attempt = 1)
    {
        var name = $"{databaseName}{PreviousCopyMarker}{ToIndia(utcNow):yyyyMMdd_HHmm}";
        return attempt <= 1 ? name : $"{name}_{attempt}";
    }

    /// <summary>The prefix every previous copy of <paramref name="databaseName"/> starts with.</summary>
    public static string PreviousCopyPrefix(string databaseName) => databaseName + PreviousCopyMarker;

    /// <summary>Whether <paramref name="candidate"/> is a previous copy of <paramref name="databaseName"/>
    /// — the only databases the page lists and lets anyone delete.</summary>
    public static bool IsPreviousCopyOf(string candidate, string databaseName)
        => TryGetCopiedAt(candidate, databaseName, out _);

    /// <summary>When the copy was made, as a UTC instant, read from its name.</summary>
    public static bool TryGetCopiedAt(string candidate, string databaseName, out DateTime copiedAtUtc)
    {
        copiedAtUtc = default;
        var prefix = PreviousCopyPrefix(databaseName);
        if (!candidate.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = candidate[prefix.Length..];
        var match = Regex.Match(suffix, @"^(?<stamp>\d{8}_\d{4})(?:_\d+)?$");
        if (!match.Success
            || !DateTime.TryParseExact(match.Groups["stamp"].Value, "yyyyMMdd_HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var india))
        {
            return false;
        }

        copiedAtUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(india, DateTimeKind.Unspecified), HospitalTimeZone.India);
        return true;
    }

    /// <summary>
    /// The "pg_restore -L" list: the backup's table of contents minus every extension the new
    /// database already has (and that extension's comment). A new database starts with
    /// template1's extensions, and the app's Postgres user can neither re-create an untrusted
    /// one like pgvector nor comment on one it doesn't own, so both entries would stop the
    /// restore. An extension the new database lacks stays in, and fails loudly if it can't be made.
    /// </summary>
    public static string BuildRestoreList(string tableOfContents, IReadOnlySet<string> existingExtensions)
    {
        var builder = new StringBuilder();
        foreach (var line in tableOfContents.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.TrimEnd('\r');
            var match = ExtensionEntryPattern().Match(trimmed);
            if (match.Success && existingExtensions.Contains(match.Groups["name"].Value))
            {
                continue;
            }

            builder.Append(trimmed).Append('\n');
        }

        return builder.ToString();
    }

    private static DateTime ToIndia(DateTimeOffset utcNow) => TimeZoneInfo.ConvertTimeFromUtc(utcNow.UtcDateTime, HospitalTimeZone.India);
}
