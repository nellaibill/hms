namespace HMS.Modules.Backups.Configuration;

/// <summary>
/// Bound from the "Backups" configuration section. <see cref="PgDumpExecutablePath"/> is a
/// real deployment prerequisite this module cannot verify on its own — it must point at a
/// pg_dump matching the target Postgres server's major version, installed on whatever host
/// actually runs the API process; there is no repo-wide evidence pg_dump is present there
/// today, so this needs to be confirmed (or installed) as part of standing this feature up.
/// </summary>
public sealed class BackupOptions
{
    public const string SectionName = "Backups";

    /// <summary>Full path to pg_dump(.exe). Defaults to "pg_dump", i.e. "resolve it from PATH" —
    /// override with an absolute path if it isn't on PATH for the service account running the API.</summary>
    public string PgDumpExecutablePath { get; set; } = "pg_dump";

    /// <summary>Full path to pg_restore(.exe), used by Platform Admin → Restore (ADR-227). Left
    /// empty it is taken from the folder <see cref="PgDumpExecutablePath"/> points at, since
    /// both tools ship side by side in Postgres's bin folder, so an existing install needs no
    /// new setting.</summary>
    public string PgRestoreExecutablePath { get; set; } = string.Empty;

    /// <summary><see cref="PgRestoreExecutablePath"/> when set, else pg_restore next to pg_dump
    /// (same extension, so "pg_dump.exe" → "pg_restore.exe"). When pg_dump is a bare name
    /// ("resolve from PATH", the dev default) and Windows has no pg_restore on PATH, the newest
    /// standard install, "C:\Program Files\PostgreSQL\&lt;version&gt;\bin", is used — Postgres's
    /// Windows installer doesn't add its bin folder to PATH.</summary>
    public string ResolvePgRestoreExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(PgRestoreExecutablePath))
        {
            return PgRestoreExecutablePath;
        }

        var directory = Path.GetDirectoryName(PgDumpExecutablePath);
        var fileName = "pg_restore" + Path.GetExtension(PgDumpExecutablePath);
        if (!string.IsNullOrEmpty(directory))
        {
            return Path.Combine(directory, fileName);
        }

        if (OperatingSystem.IsWindows() && !IsOnPath("pg_restore.exe"))
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var installed = FindNewestPostgresTool(Path.Combine(programFiles, "PostgreSQL"), "pg_restore.exe");
            if (installed is not null)
            {
                return installed;
            }
        }

        return fileName;
    }

    /// <summary>The tool in the highest-numbered "&lt;version&gt;\bin" folder under
    /// <paramref name="postgresRoot"/> ("…\PostgreSQL\18\bin\pg_restore.exe"), or null.</summary>
    internal static string? FindNewestPostgresTool(string postgresRoot, string toolFileName)
    {
        if (!Directory.Exists(postgresRoot))
        {
            return null;
        }

        return Directory.GetDirectories(postgresRoot)
            .Select(versionDirectory => (Version: ParseMajorVersion(Path.GetFileName(versionDirectory)), Tool: Path.Combine(versionDirectory, "bin", toolFileName)))
            .Where(candidate => candidate.Version is not null && File.Exists(candidate.Tool))
            .OrderByDescending(candidate => candidate.Version)
            .Select(candidate => candidate.Tool)
            .FirstOrDefault();
    }

    private static double? ParseMajorVersion(string folderName)
        => double.TryParse(folderName, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var version) ? version : null;

    private static bool IsOnPath(string fileName)
        => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(directory => File.Exists(Path.Combine(directory, fileName)));

    /// <summary>Root directory backups are written under — one "yyyy-MM-dd" subfolder per day,
    /// one "&lt;key&gt;.dump" file per masters/tenant inside it. Must be writable by the API's
    /// service account and, ideally, on a different physical disk/volume than the database
    /// itself (a backup that lives only on the same disk as what it backs up protects against
    /// far fewer failure modes).</summary>
    public string BackupRootDirectory { get; set; } = string.Empty;

    /// <summary>How many days of dated folders the daily job keeps before deleting older ones.</summary>
    public int RetentionDays { get; set; } = 14;
}
