namespace HMS.Modules.Backups.Application.Abstractions;

/// <summary>
/// Takes one backup of one database now — used by the 1:00 AM daily run for masters and every
/// hospital, and by a Super Admin's "Back up now" for their own hospital (ADR-198). Only one
/// backup of a given key runs at a time.
/// </summary>
public interface IBackupRunner
{
    /// <summary>Backs up <paramref name="key"/>'s database. With <paramref name="waitIfBusy"/> true
    /// (the daily run) it waits for a backup of the same key that is already running to finish,
    /// then takes its own; false ("Back up now") returns <see cref="BackupRunStatus.Busy"/>
    /// straight away instead.</summary>
    Task<BackupRunResult> RunAsync(string key, string connectionString, BackupKind kind, bool waitIfBusy, CancellationToken cancellationToken);
}

public enum BackupRunStatus
{
    Succeeded,
    Failed,
    Busy,
}

/// <summary><see cref="Backup"/> is set when the run succeeded; <see cref="ErrorOutput"/> holds
/// pg_dump's own error text when it failed (for the server log, not for the caller's screen).</summary>
public sealed record BackupRunResult(BackupRunStatus Status, BackupFileInfo? Backup, string? ErrorOutput)
{
    public static BackupRunResult Busy { get; } = new(BackupRunStatus.Busy, null, null);
}
