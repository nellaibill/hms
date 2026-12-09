namespace HMS.Modules.Backups.Application.Abstractions;

/// <summary>Runs pg_restore against a custom-format (-Fc) backup — the format
/// <see cref="IPgDumpRunner"/> writes (ADR-227).</summary>
public interface IPgRestoreRunner
{
    /// <summary>"pg_restore -l": the backup's table of contents. Fails when the file is not a
    /// pg_dump custom-format backup, which makes it the check that an upload is a real backup.</summary>
    Task<PgRestoreResult> ListAsync(string backupFilePath, CancellationToken cancellationToken);

    /// <summary>Restores the entries named in <paramref name="listFilePath"/> into the (empty)
    /// database <paramref name="connectionString"/> points at, as one transaction that stops at
    /// the first error.</summary>
    Task<PgRestoreResult> RestoreAsync(string connectionString, string backupFilePath, string listFilePath, CancellationToken cancellationToken);
}

/// <param name="Output">pg_restore's standard output (the table of contents for ListAsync).</param>
/// <param name="ErrorOutput">pg_restore's error output when it failed.</param>
/// <param name="CouldNotStart">pg_restore itself wasn't found or wouldn't start — a server setup
/// problem, not a problem with the backup file.</param>
public sealed record PgRestoreResult(bool Succeeded, string Output, string? ErrorOutput, bool CouldNotStart = false);
