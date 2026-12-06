using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HMS.Modules.Backups.Endpoints;

/// <summary>
/// Each hospital's own view of its own backup — never any other tenant's, and never masters.
/// "Which tenant" comes entirely from the caller's own Hospital JWT via ITenantContext, the
/// same tenant-resolution seam every other per-tenant module already relies on — there is no
/// request parameter naming a tenant, so there is nothing here for a caller to manipulate to
/// reach another hospital's data. Needs the identity-administration.view permission (it gates
/// the whole Settings area) AND a Super Admin's sign-in (ADR-148): a backup holds every
/// patient's record, so a role that was given Settings access for another reason (a Doctor role
/// given it for the consultant picker, as on one hospital) still can't download it. Also serves the
/// hospital's uploaded documents &amp; images as a zip (see ITenantFilesArchive) — the files a
/// database dump only holds the paths of. A Super Admin can also take a backup at any time
/// ("Back up now") and see and download every backup the server still keeps (ADR-198).
/// </summary>
[ApiController]
[Authorize]
[RequireFeature("settings.backup")]
[Route("api/v1/backups")]
public class TenantBackupsController : ControllerBase
{
    private readonly IBackupStorage _storage;
    private readonly IBackupRunner _runner;
    private readonly ITenantFilesArchive _filesArchive;
    private readonly ITenantContext _tenantContext;
    private readonly BackupOptions _options;

    public TenantBackupsController(
        IBackupStorage storage,
        IBackupRunner runner,
        ITenantFilesArchive filesArchive,
        ITenantContext tenantContext,
        IOptions<BackupOptions> options)
    {
        _storage = storage;
        _runner = runner;
        _filesArchive = filesArchive;
        _tenantContext = tenantContext;
        _options = options.Value;
    }

    /// <summary>The current tenant's own latest backup, if any.</summary>
    /// <response code="200">The backup's metadata (possibly unavailable).</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        var latest = await _storage.GetLatestAsync(CurrentTenantKey(), cancellationToken);
        return Ok(new ApiResponse<BackupSummaryResponse>
        {
            Data = new BackupSummaryResponse
            {
                Key = CurrentTenantKey(),
                Label = "This hospital",
                LastBackupDate = latest?.Date,
                LastBackupAt = latest?.TakenAt,
                SizeBytes = latest?.SizeBytes,
                IsAvailable = latest is not null,
            },
        });
    }

    /// <summary>Streams the current tenant's own latest backup.</summary>
    /// <response code="200">The backup file.</response>
    /// <response code="404">No backup is available yet for this hospital.</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine/download")]
    public async Task<IActionResult> DownloadMine(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        var latest = await _storage.GetLatestAsync(CurrentTenantKey(), cancellationToken);
        if (latest is null)
        {
            return NotFound(new ApiErrorResponse
            {
                ErrorCode = "BACKUPS.NOT_FOUND",
                Message = "No backup is available yet for this hospital.",
                CorrelationId = HttpContext.GetCorrelationId(),
                Timestamp = DateTime.UtcNow,
            });
        }

        return BackupFile(latest);
    }

    /// <summary>Every backup the server still keeps for the current tenant, newest first.</summary>
    /// <response code="200">The kept backups and how many days they are kept for.</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine/history")]
    public async Task<IActionResult> GetMyHistory(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        var backups = await _storage.ListAsync(CurrentTenantKey(), cancellationToken);
        return Ok(new ApiResponse<TenantBackupHistoryResponse>
        {
            Data = new TenantBackupHistoryResponse
            {
                RetentionDays = _options.RetentionDays,
                Backups = backups.Select(ToItem).ToList(),
            },
        });
    }

    /// <summary>Takes a backup of the current tenant's database now ("Back up now", ADR-198) and
    /// answers once it is written.</summary>
    /// <response code="200">The new backup.</response>
    /// <response code="409">A backup of this hospital is already being taken.</response>
    /// <response code="500">pg_dump failed; nothing was kept.</response>
    [RequirePermission("identity-administration.view")]
    [HttpPost("mine")]
    public async Task<IActionResult> BackUpNow()
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        var connectionString = _tenantContext.ConnectionString
            ?? throw new InvalidOperationException("TenantBackupsController reached without a resolved tenant connection.");

        // Not the request's cancellation token: once started, the backup should finish and be
        // kept even if the browser stops waiting (a closed tab, a dropped connection).
        var result = await _runner.RunAsync(CurrentTenantKey(), connectionString, BackupKind.Manual, waitIfBusy: false, CancellationToken.None);

        return result.Status switch
        {
            BackupRunStatus.Succeeded when result.Backup is not null
                => Ok(new ApiResponse<BackupItemResponse> { Data = ToItem(result.Backup) }),
            BackupRunStatus.Busy => Conflict(Error(
                "BACKUPS.IN_PROGRESS",
                "A backup of this hospital is being taken right now. Wait for it to finish, then refresh.")),
            // pg_dump's own error text goes to the server log (BackupRunner/PgDumpRunner), never
            // to the screen: it can name the database server and user.
            _ => StatusCode(StatusCodes.Status500InternalServerError, Error(
                "BACKUPS.FAILED",
                "The backup could not be taken. Please try again; if it keeps failing, contact support.")),
        };
    }

    /// <summary>Streams one kept backup of the current tenant, named by its id from
    /// <see cref="GetMyHistory"/>.</summary>
    /// <response code="200">The backup file.</response>
    /// <response code="404">No kept backup of this hospital has that id.</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine/history/{backupId}/download")]
    public async Task<IActionResult> DownloadMyBackup(string backupId, CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        // Looked up among this tenant's own listed backups — the id never becomes part of a path.
        var backups = await _storage.ListAsync(CurrentTenantKey(), cancellationToken);
        var backup = backups.FirstOrDefault(candidate => string.Equals(candidate.Id, backupId, StringComparison.Ordinal));
        if (backup is null)
        {
            return NotFound(Error("BACKUPS.NOT_FOUND", "That backup is no longer kept on the server."));
        }

        return BackupFile(backup);
    }

    private PhysicalFileResult BackupFile(BackupFileInfo backup)
        => PhysicalFile(backup.FilePath, "application/octet-stream", $"backup-{backup.Id}.dump", enableRangeProcessing: true);

    private static BackupItemResponse ToItem(BackupFileInfo backup) => new()
    {
        Id = backup.Id,
        TakenAt = backup.TakenAt,
        Kind = backup.Kind == BackupKind.Manual ? "manual" : "daily",
        SizeBytes = backup.SizeBytes,
    };

    private ApiErrorResponse Error(string errorCode, string message) => new()
    {
        ErrorCode = errorCode,
        Message = message,
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };

    /// <summary>What the current tenant's documents &amp; images zip would contain right now.</summary>
    /// <response code="200">File counts and sizes, per upload kind and in total.</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine/files")]
    public async Task<IActionResult> GetMyFiles(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        var summary = await _filesArchive.GetSummaryAsync(CurrentTenantId(), cancellationToken);
        return Ok(new ApiResponse<TenantFilesSummaryResponse>
        {
            Data = new TenantFilesSummaryResponse
            {
                FileCount = summary.FileCount,
                TotalSizeBytes = summary.TotalSizeBytes,
                Categories = summary.Categories
                    .Select(category => new TenantFileCategoryResponse
                    {
                        Key = category.Key,
                        Label = category.Label,
                        FileCount = category.FileCount,
                        SizeBytes = category.SizeBytes,
                    })
                    .ToList(),
            },
        });
    }

    /// <summary>Zips and streams every document and image the current tenant has uploaded.</summary>
    /// <response code="200">The zip file.</response>
    /// <response code="404">This hospital has no uploaded files yet.</response>
    [RequirePermission("identity-administration.view")]
    [HttpGet("mine/files/download")]
    public async Task<IActionResult> DownloadMyFiles(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin()) return SuperAdminOnly();

        // Built into a temp file first rather than straight into the response: the response
        // then gets a real Content-Length, and a failure part-way through is still a clean
        // error instead of a 200 with a truncated zip. DeleteOnClose removes the temp file as
        // soon as FileStreamResult disposes the stream after sending it (or below, on failure).
        var zipStream = new FileStream(
            Path.Combine(Path.GetTempPath(), $"hms-files-{Guid.NewGuid():N}.zip"),
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 81920,
            FileOptions.DeleteOnClose | FileOptions.Asynchronous);

        int fileCount;
        try
        {
            fileCount = await _filesArchive.WriteZipAsync(CurrentTenantId(), zipStream, cancellationToken);
        }
        catch
        {
            await zipStream.DisposeAsync();
            throw;
        }

        if (fileCount == 0)
        {
            await zipStream.DisposeAsync();
            return NotFound(new ApiErrorResponse
            {
                ErrorCode = "BACKUPS.NO_FILES",
                Message = "This hospital has no uploaded documents or images yet.",
                CorrelationId = HttpContext.GetCorrelationId(),
                Timestamp = DateTime.UtcNow,
            });
        }

        zipStream.Position = 0;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, MonthlySeries.HospitalTimeZone));
        return File(zipStream, "application/zip", $"documents-and-images-{today:yyyy-MM-dd}.zip");
    }

    private string CurrentTenantKey() => CurrentTenantId().ToString();

    private Guid CurrentTenantId()
        => _tenantContext.TenantId ?? throw new InvalidOperationException("TenantBackupsController reached without a resolved tenant.");

    /// <summary>A Super Admin's sign-in: the login type the login page allows only for the Super
    /// Admin role (HMS.Modules.Identity's LoginTypes), the claim Billing and OPD read too.</summary>
    private bool IsSuperAdmin()
        => string.Equals(User.FindFirst("LoginType")?.Value, "superAdmin", StringComparison.OrdinalIgnoreCase);

    private ObjectResult SuperAdminOnly() => StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
    {
        ErrorCode = "BACKUPS.SUPER_ADMIN_ONLY",
        Message = "Only a Super Admin can see or download this hospital's backups and files.",
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    });
}
