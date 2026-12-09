using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Contracts;
using HMS.Modules.Platform.Application.Abstractions;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HMS.Modules.Backups.Infrastructure;

/// <summary>
/// Platform Admin → Restore (ADR-227), the steps done by hand on 9 Dec 2026 to load an LHS
/// client backup into a dev machine:
/// <list type="number">
/// <item>check the upload is a pg_dump custom-format backup (pg_restore -l);</item>
/// <item>restore it into a new database, "&lt;db&gt;_restoring_&lt;time&gt;", made from template1
/// so it already has pgvector, skipping the backup's own extension entries;</item>
/// <item>swap names in one transaction: live → "&lt;db&gt;_old_&lt;time&gt;", new → live;</item>
/// <item>migrate it, as the Migrate button does, so an older backup gets this version's tables.</item>
/// </list>
/// Until step 3 the live database is untouched, and a failure drops the new one again.
/// </summary>
internal sealed class DatabaseRestoreService : IDatabaseRestoreService
{
    private const int MaxPreviousCopyAttempts = 20;

    // Scoped service, so the one-at-a-time rule lives in a static: two restores at once would
    // fight over the same connections and names, and each is quick enough to wait for.
    private static readonly SemaphoreSlim RestoreGate = new(1, 1);

    private readonly ITenantDirectory _tenantDirectory;
    private readonly IPlatformDashboardService _platformDashboard;
    private readonly IPostgresDatabaseAdmin _databaseAdmin;
    private readonly IPgRestoreRunner _pgRestore;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DatabaseRestoreService> _logger;

    public DatabaseRestoreService(
        ITenantDirectory tenantDirectory,
        IPlatformDashboardService platformDashboard,
        IPostgresDatabaseAdmin databaseAdmin,
        IPgRestoreRunner pgRestore,
        TimeProvider timeProvider,
        ILogger<DatabaseRestoreService> logger)
    {
        _tenantDirectory = tenantDirectory;
        _platformDashboard = platformDashboard;
        _databaseAdmin = databaseAdmin;
        _pgRestore = pgRestore;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<DatabaseRestoreResponse>> RestoreAsync(Guid tenantId, string backupFilePath, string confirmHospitalCode, CancellationToken cancellationToken)
    {
        var tenant = await _tenantDirectory.FindByIdAsync(tenantId, cancellationToken);
        if (tenant is null)
        {
            return Result<DatabaseRestoreResponse>.Failure(DatabaseRestoreErrorCodes.HospitalNotFound, "No hospital was found for the given id.");
        }

        if (!tenant.EnabledFeatures.Contains(DatabaseRestoreFeature.Key))
        {
            return Result<DatabaseRestoreResponse>.Failure(
                DatabaseRestoreErrorCodes.RestoreNotEnabled,
                $"Restore from backup is switched off for {tenant.HospitalCode}. Turn it on in the hospital's Features, under Settings → Backup.");
        }

        if (!string.Equals(confirmHospitalCode.Trim(), tenant.HospitalCode, StringComparison.OrdinalIgnoreCase))
        {
            return Result<DatabaseRestoreResponse>.Failure(
                DatabaseRestoreErrorCodes.ConfirmationMismatch,
                $"Type the hospital code \"{tenant.HospitalCode}\" to confirm the restore.");
        }

        if (!await RestoreGate.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return Result<DatabaseRestoreResponse>.Failure(DatabaseRestoreErrorCodes.RestoreInProgress, "Another restore is running on this server. Try again when it has finished.");
        }

        try
        {
            return await RestoreLockedAsync(tenant, backupFilePath, cancellationToken);
        }
        finally
        {
            RestoreGate.Release();
        }
    }

    private async Task<Result<DatabaseRestoreResponse>> RestoreLockedAsync(TenantInfo tenant, string backupFilePath, CancellationToken cancellationToken)
    {
        var tableOfContents = await _pgRestore.ListAsync(backupFilePath, cancellationToken);
        if (tableOfContents.CouldNotStart)
        {
            return Result<DatabaseRestoreResponse>.Failure(
                DatabaseRestoreErrorCodes.PgRestoreMissing,
                "pg_restore was not found on the server, so nothing was restored. Point Backups:PgDumpExecutablePath (or Backups:PgRestoreExecutablePath) at Postgres's bin folder.");
        }

        if (!tableOfContents.Succeeded)
        {
            return Result<DatabaseRestoreResponse>.Failure(
                DatabaseRestoreErrorCodes.InvalidBackupFile,
                "This file is not an HMS database backup. Choose a .dump file downloaded from a Backup page.");
        }

        var now = _timeProvider.GetUtcNow();
        var replacement = DatabaseRestoreNames.Replacement(tenant.DatabaseName, now);
        var previousCopy = await PickPreviousCopyNameAsync(tenant.DatabaseName, now, cancellationToken);
        if (previousCopy is null || !DatabaseRestoreNames.IsSafeIdentifier(replacement))
        {
            return Result<DatabaseRestoreResponse>.Failure(
                DatabaseRestoreErrorCodes.RestoreFailed,
                $"Could not name the databases for a restore of '{tenant.DatabaseName}'. The hospital's data was not changed.");
        }

        _logger.LogInformation("Restoring a backup for hospital '{HospitalCode}' into '{Replacement}'", tenant.HospitalCode, replacement);
        await _databaseAdmin.CreateAsync(replacement, cancellationToken);

        var swapped = false;
        try
        {
            var restored = await RestoreIntoAsync(replacement, backupFilePath, tableOfContents.Output, cancellationToken);
            if (!restored.Succeeded)
            {
                _logger.LogWarning("Restore for hospital '{HospitalCode}' failed: {Error}", tenant.HospitalCode, restored.ErrorOutput);
                return Result<DatabaseRestoreResponse>.Failure(
                    DatabaseRestoreErrorCodes.RestoreFailed,
                    $"The backup could not be restored, so the hospital's data was not changed. {FirstErrorLine(restored.ErrorOutput)}".TrimEnd());
            }

            swapped = await _databaseAdmin.SwapAsync(tenant.DatabaseName, replacement, previousCopy, cancellationToken);
            if (!swapped)
            {
                return Result<DatabaseRestoreResponse>.Failure(
                    DatabaseRestoreErrorCodes.DatabaseInUse,
                    $"Someone else is connected to '{tenant.DatabaseName}' (pgAdmin or psql?). Close that connection and restore again. The hospital's data was not changed.");
            }
        }
        finally
        {
            if (!swapped)
            {
                await DropQuietlyAsync(replacement);
            }
        }

        _logger.LogInformation(
            "Restored a backup for hospital '{HospitalCode}'; the replaced data is kept as '{PreviousCopy}'",
            tenant.HospitalCode,
            previousCopy);

        var migration = await _platformDashboard.MigrateAsync(tenant.Id, cancellationToken);

        return Result<DatabaseRestoreResponse>.Success(new DatabaseRestoreResponse
        {
            TenantId = tenant.Id,
            HospitalCode = tenant.HospitalCode,
            DatabaseName = tenant.DatabaseName,
            PreviousCopyName = previousCopy,
            RestoredAt = now.UtcDateTime,
            MigrationSucceeded = migration.IsSuccess,
            MigrationError = migration.IsSuccess ? null : migration.Error,
        });
    }

    public async Task<IReadOnlyList<PreviousDatabaseCopyResponse>> GetPreviousCopiesAsync(CancellationToken cancellationToken)
    {
        var copies = new List<PreviousDatabaseCopyResponse>();
        foreach (var tenant in await _tenantDirectory.GetAllActiveTenantsAsync(cancellationToken))
        {
            var listings = await _databaseAdmin.ListAsync(DatabaseRestoreNames.PreviousCopyPrefix(tenant.DatabaseName), cancellationToken);
            foreach (var listing in listings)
            {
                if (!DatabaseRestoreNames.TryGetCopiedAt(listing.Name, tenant.DatabaseName, out var copiedAt))
                {
                    continue;
                }

                copies.Add(new PreviousDatabaseCopyResponse
                {
                    Name = listing.Name,
                    TenantId = tenant.Id,
                    HospitalCode = tenant.HospitalCode,
                    SizeBytes = listing.SizeBytes,
                    CopiedAt = copiedAt,
                    CanDelete = listing.OwnedByAppUser,
                });
            }
        }

        return copies.OrderByDescending(copy => copy.CopiedAt).ThenBy(copy => copy.Name, StringComparer.Ordinal).ToList();
    }

    public async Task<Result> DeletePreviousCopyAsync(string name, string confirmName, CancellationToken cancellationToken)
    {
        if (!string.Equals(name, confirmName.Trim(), StringComparison.Ordinal))
        {
            return Result.Failure(DatabaseRestoreErrorCodes.ConfirmationMismatch, $"Type \"{name}\" to confirm the delete.");
        }

        // Only a name that is a previous copy of an active hospital's database can be dropped
        // here — never a live database, and never anything else on the server.
        var tenants = await _tenantDirectory.GetAllActiveTenantsAsync(cancellationToken);
        var owner = tenants.FirstOrDefault(tenant => DatabaseRestoreNames.IsPreviousCopyOf(name, tenant.DatabaseName));
        if (owner is null || !DatabaseRestoreNames.IsSafeIdentifier(name) || !await _databaseAdmin.ExistsAsync(name, cancellationToken))
        {
            return Result.Failure(DatabaseRestoreErrorCodes.CopyNotFound, "That previous copy no longer exists.");
        }

        try
        {
            await _databaseAdmin.DropAsync(name, cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            return Result.Failure(
                DatabaseRestoreErrorCodes.CopyNotOwned,
                $"'{name}' belongs to another Postgres user, so it can't be deleted from here. Delete it in pgAdmin as that user.");
        }

        _logger.LogInformation("Deleted previous copy '{Name}' of hospital '{HospitalCode}'", name, owner.HospitalCode);
        return Result.Success();
    }

    private async Task<PgRestoreResult> RestoreIntoAsync(string databaseName, string backupFilePath, string tableOfContents, CancellationToken cancellationToken)
    {
        var extensions = await _databaseAdmin.GetExtensionNamesAsync(databaseName, cancellationToken);
        var listFilePath = Path.Combine(Path.GetTempPath(), $"hms-restore-{Guid.NewGuid():N}.list");
        try
        {
            await File.WriteAllTextAsync(listFilePath, DatabaseRestoreNames.BuildRestoreList(tableOfContents, extensions), cancellationToken);
            return await _pgRestore.RestoreAsync(_databaseAdmin.ConnectionStringFor(databaseName), backupFilePath, listFilePath, cancellationToken);
        }
        finally
        {
            File.Delete(listFilePath);
        }
    }

    private async Task<string?> PickPreviousCopyNameAsync(string databaseName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxPreviousCopyAttempts; attempt++)
        {
            var candidate = DatabaseRestoreNames.PreviousCopy(databaseName, now, attempt);
            if (!DatabaseRestoreNames.IsSafeIdentifier(candidate))
            {
                return null;
            }

            if (!await _databaseAdmin.ExistsAsync(candidate, cancellationToken))
            {
                return candidate;
            }
        }

        return null;
    }

    private async Task DropQuietlyAsync(string databaseName)
    {
        try
        {
            await _databaseAdmin.DropAsync(databaseName, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not drop the unused restore database '{Database}'; drop it by hand", databaseName);
        }
    }

    /// <summary>pg_restore's first "error:" line, enough for the screen; the full text is in the server log.</summary>
    private static string FirstErrorLine(string? errorOutput)
    {
        var line = errorOutput?
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(l => l.Contains("error", StringComparison.OrdinalIgnoreCase));
        return line is null ? string.Empty : $"({line})";
    }
}
