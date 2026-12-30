namespace HMS.Modules.Backups.Application.Abstractions;

/// <summary>
/// Where backup files live and how they're found — a plain "&lt;root&gt;/yyyy-MM-dd/&lt;file&gt;.dump"
/// directory layout, deliberately with no database of its own recording backup metadata (see
/// BackupsModule's own doc comment for why). <c>key</c> is <c>"masters"</c> for the Platform
/// database or a tenant's <c>Guid</c> (as a string) for a hospital database.
/// </summary>
/// <remarks>
/// File names (ADR-198): <c>&lt;key&gt;_HHmmss.dump</c> for the daily run and
/// <c>&lt;key&gt;_HHmmss_manual.dump</c> for a Super Admin's "Back up now", HHmmss being the India
/// time the backup started — so a day can hold more than one backup per database. A file named
/// just <c>&lt;key&gt;.dump</c> is one written before that change: it counts as a daily backup and
/// takes its time from the file's last-write time.
/// </remarks>
public interface IBackupStorage
{
    /// <summary>The path a backup for <paramref name="key"/> started at <paramref name="takenAtIst"/>
    /// (India time) should be written to. Does not create the file or its parent directory — the
    /// caller (the pg_dump runner) does that as part of writing to it.</summary>
    string ResolveOutputPath(string key, DateTime takenAtIst, BackupKind kind);

    /// <summary>Every finished backup kept for <paramref name="key"/>, newest first. A failed or
    /// still-running dump is never listed (it is written under a ".partial" name until it
    /// succeeds — see BackupRunner).</summary>
    Task<IReadOnlyList<BackupFileInfo>> ListAsync(string key, CancellationToken cancellationToken);

    /// <summary>The most recent finished backup for <paramref name="key"/>, if any — the newest one
    /// <see cref="ListAsync"/> finds, so a day where only some databases dumped successfully
    /// still lets every other key fall back to its own most recent success.</summary>
    Task<BackupFileInfo?> GetLatestAsync(string key, CancellationToken cancellationToken);

    /// <summary>Deletes entire date folders older than the configured retention window.</summary>
    Task CleanupOldBackupsAsync(CancellationToken cancellationToken);
}

/// <summary>Who started a backup: the 1:00 AM daily run, or a Super Admin's "Back up now".</summary>
public enum BackupKind
{
    Daily,
    Manual,
}

/// <summary>One finished backup file. <see cref="Id"/> ("2026-12-06_130512", plus "_manual" for a
/// manual one; just "2026-12-06" for a file from before ADR-198) names it to the API — a download
/// looks the id up in <see cref="IBackupStorage.ListAsync"/>, never builds a path from it.
/// <see cref="TakenAt"/> is in India time (+05:30).</summary>
public sealed record BackupFileInfo(
    string Key,
    string Id,
    DateOnly Date,
    DateTimeOffset TakenAt,
    BackupKind Kind,
    string FilePath,
    long SizeBytes);
