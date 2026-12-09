using HMS.Modules.Backups.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Backups.Application.Abstractions;

/// <summary>
/// Platform Admin → Restore (ADR-227): replaces a hospital's database with an uploaded backup.
/// The backup is restored into a new database first and swapped in only once that worked, so
/// a bad file never touches the live data; the replaced data is kept as a previous copy, which
/// stays until someone deletes it here.
/// </summary>
public interface IDatabaseRestoreService
{
    /// <summary>Restores <paramref name="backupFilePath"/> (a pg_dump custom-format file) over
    /// the hospital's database, then migrates it. <paramref name="confirmHospitalCode"/> must
    /// be the hospital's code. One restore runs at a time on the server.</summary>
    Task<Result<DatabaseRestoreResponse>> RestoreAsync(Guid tenantId, string backupFilePath, string confirmHospitalCode, CancellationToken cancellationToken);

    /// <summary>Every active hospital's previous copies, newest first.</summary>
    Task<IReadOnlyList<PreviousDatabaseCopyResponse>> GetPreviousCopiesAsync(CancellationToken cancellationToken);

    /// <summary>Drops one previous copy, for good. <paramref name="confirmName"/> must be its name.</summary>
    Task<Result> DeletePreviousCopyAsync(string name, string confirmName, CancellationToken cancellationToken);
}

/// <summary>The hospital's Features switch for Restore (Settings → Backup → Restore from backup).
/// On unless a Platform Admin switches it off, like every sub-feature (FeatureCatalog.SubFeatures).</summary>
public static class DatabaseRestoreFeature
{
    public const string Key = "settings.backup.restore";
}

/// <summary>The ErrorCode values <see cref="IDatabaseRestoreService"/> fails with.</summary>
public static class DatabaseRestoreErrorCodes
{
    public const string HospitalNotFound = "BACKUPS.HOSPITAL_NOT_FOUND";
    public const string RestoreNotEnabled = "BACKUPS.RESTORE_NOT_ENABLED";
    public const string ConfirmationMismatch = "BACKUPS.CONFIRMATION_MISMATCH";
    public const string InvalidBackupFile = "BACKUPS.INVALID_BACKUP_FILE";
    public const string PgRestoreMissing = "BACKUPS.PG_RESTORE_MISSING";
    public const string RestoreFailed = "BACKUPS.RESTORE_FAILED";
    public const string RestoreInProgress = "BACKUPS.RESTORE_IN_PROGRESS";
    public const string DatabaseInUse = "BACKUPS.DATABASE_IN_USE";
    public const string CopyNotFound = "BACKUPS.COPY_NOT_FOUND";
    public const string CopyNotOwned = "BACKUPS.COPY_NOT_OWNED";
}
