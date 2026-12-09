using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Contracts;
using HMS.Modules.Platform.Application.Abstractions;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Backups.Endpoints;

/// <summary>
/// Platform Admin surface for every backup this instance produces — masters plus every active
/// tenant. Gated behind PlatformSuperAdmin specifically, not the weaker Platform policy:
/// downloading a raw multi-tenant database dump is the single most sensitive read in the app.
/// </summary>
[ApiController]
[Route("api/platform/backups")]
[Authorize(Policy = "PlatformSuperAdmin")]
public class PlatformBackupsController : ControllerBase
{
    private const string MastersKey = "masters";

    /// <summary>A restore upload's cap (ADR-227) — hospital backups are ~10 MB today, so this
    /// only stops an obvious mistake, not a real backup.</summary>
    internal const long MaxRestoreUploadBytes = 2L * 1024 * 1024 * 1024;

    private readonly IBackupStorage _storage;
    private readonly ITenantDirectory _tenantDirectory;
    private readonly IDatabaseRestoreService _restoreService;
    private readonly ILogger<PlatformBackupsController> _logger;

    public PlatformBackupsController(
        IBackupStorage storage,
        ITenantDirectory tenantDirectory,
        IDatabaseRestoreService restoreService,
        ILogger<PlatformBackupsController> logger)
    {
        _storage = storage;
        _tenantDirectory = tenantDirectory;
        _restoreService = restoreService;
        _logger = logger;
    }

    /// <summary>Lists the latest available backup for masters plus every active tenant.</summary>
    /// <response code="200">The list, one entry per masters/active tenant.</response>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var results = new List<BackupSummaryResponse>
        {
            await ToResponseAsync(MastersKey, "Masters", restoreEnabled: false, cancellationToken),
        };

        var tenants = await _tenantDirectory.GetAllActiveTenantsAsync(cancellationToken);
        foreach (var tenant in tenants)
        {
            results.Add(await ToResponseAsync(tenant.Id.ToString(), tenant.HospitalCode, tenant.EnabledFeatures.Contains(DatabaseRestoreFeature.Key), cancellationToken));
        }

        return Ok(new ApiResponse<IReadOnlyList<BackupSummaryResponse>> { Data = results });
    }

    /// <summary>Streams the latest backup for the given key ("masters" or a tenant id).</summary>
    /// <response code="200">The backup file.</response>
    /// <response code="404">No backup is available yet for this key.</response>
    [HttpGet("{key}/download")]
    public async Task<IActionResult> Download(string key, CancellationToken cancellationToken)
    {
        var latest = await _storage.GetLatestAsync(key, cancellationToken);
        if (latest is null)
        {
            return NotFound(BuildNotFoundError());
        }

        var downloadName = $"{key}-{latest.Date:yyyy-MM-dd}.dump";
        return PhysicalFile(latest.FilePath, "application/octet-stream", downloadName, enableRangeProcessing: true);
    }

    /// <summary>
    /// Replaces a hospital's database with an uploaded backup (ADR-227). The file is restored
    /// into a new database first and swapped in only if that worked; the replaced data is kept
    /// as a previous copy. Then the database is migrated, as the hospital row's Migrate does.
    /// </summary>
    /// <param name="tenantId">The hospital to restore.</param>
    /// <param name="file">A .dump file from a Backup page (pg_dump custom format).</param>
    /// <param name="confirmHospitalCode">Must be the hospital's code (server-enforced "type to confirm").</param>
    /// <response code="200">Restored; the response names the previous copy and the migration result.</response>
    /// <response code="400">No file, wrong confirmation, not a backup file, or the restore failed (data unchanged).</response>
    /// <response code="403">Restore from backup is switched off in the hospital's Features.</response>
    /// <response code="404">No hospital was found for the given id.</response>
    /// <response code="409">Another restore is running, or someone else is connected to the database.</response>
    [HttpPost("{tenantId:guid}/restore")]
    [RequestSizeLimit(MaxRestoreUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRestoreUploadBytes)]
    public async Task<IActionResult> Restore(Guid tenantId, IFormFile? file, [FromForm] string? confirmHospitalCode, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(Error("BACKUPS.NO_FILE", "Choose the backup (.dump) file to restore."));
        }

        var uploadPath = Path.Combine(Path.GetTempPath(), $"hms-restore-{Guid.NewGuid():N}.dump");
        try
        {
            await using (var upload = System.IO.File.Create(uploadPath))
            {
                await file.CopyToAsync(upload, cancellationToken);
            }

            _logger.LogInformation(
                "Platform user {PlatformUserId} started a restore of hospital {TenantId} from '{FileName}' ({Bytes} bytes)",
                User.GetPlatformUserId(),
                tenantId,
                file.FileName,
                file.Length);

            // Not cancelled if the browser goes away: stopping halfway would leave pg_restore
            // running and a spare database behind, for nothing — the restore is quick.
            var result = await _restoreService.RestoreAsync(tenantId, uploadPath, confirmHospitalCode ?? string.Empty, CancellationToken.None);
            return result.IsSuccess
                ? Ok(new ApiResponse<DatabaseRestoreResponse> { Data = result.Value })
                : MapFailure(result.ErrorCode!, result.Error!);
        }
        finally
        {
            // The upload is a whole hospital's patient data: never leave it in the temp folder.
            if (System.IO.File.Exists(uploadPath))
            {
                System.IO.File.Delete(uploadPath);
            }
        }
    }

    /// <summary>Every active hospital's previous copies — the data earlier restores replaced (ADR-227).</summary>
    /// <response code="200">The copies, newest first.</response>
    [HttpGet("previous-copies")]
    public async Task<IActionResult> GetPreviousCopies(CancellationToken cancellationToken)
    {
        var copies = await _restoreService.GetPreviousCopiesAsync(cancellationToken);
        return Ok(new ApiResponse<IReadOnlyList<PreviousDatabaseCopyResponse>> { Data = copies });
    }

    /// <summary>Deletes one previous copy for good (ADR-227).</summary>
    /// <param name="name">The copy's database name, e.g. "hms_lhs_old_20261209_1530".</param>
    /// <param name="confirmName">Must equal <paramref name="name"/> (server-enforced "type to confirm").</param>
    /// <response code="204">Deleted.</response>
    /// <response code="400">The confirmation did not match.</response>
    /// <response code="404">No such previous copy.</response>
    /// <response code="409">Another Postgres user owns it, so it can't be deleted from here.</response>
    [HttpDelete("previous-copies/{name}")]
    public async Task<IActionResult> DeletePreviousCopy(string name, [FromQuery] string? confirmName, CancellationToken cancellationToken)
    {
        var result = await _restoreService.DeletePreviousCopyAsync(name, confirmName ?? string.Empty, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapFailure(result.ErrorCode!, result.Error!);
        }

        _logger.LogInformation("Platform user {PlatformUserId} deleted previous copy '{Name}'", User.GetPlatformUserId(), name);
        return NoContent();
    }

    private IActionResult MapFailure(string errorCode, string message) => errorCode switch
    {
        DatabaseRestoreErrorCodes.HospitalNotFound or DatabaseRestoreErrorCodes.CopyNotFound => NotFound(Error(errorCode, message)),
        DatabaseRestoreErrorCodes.RestoreInProgress or DatabaseRestoreErrorCodes.DatabaseInUse or DatabaseRestoreErrorCodes.CopyNotOwned
            => Conflict(Error(errorCode, message)),
        DatabaseRestoreErrorCodes.PgRestoreMissing => StatusCode(StatusCodes.Status500InternalServerError, Error(errorCode, message)),
        DatabaseRestoreErrorCodes.RestoreNotEnabled => StatusCode(StatusCodes.Status403Forbidden, Error(errorCode, message)),
        _ => BadRequest(Error(errorCode, message)),
    };

    private ApiErrorResponse Error(string errorCode, string message) => new()
    {
        ErrorCode = errorCode,
        Message = message,
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };

    private async Task<BackupSummaryResponse> ToResponseAsync(string key, string label, bool restoreEnabled, CancellationToken cancellationToken)
    {
        var latest = await _storage.GetLatestAsync(key, cancellationToken);
        return new BackupSummaryResponse
        {
            Key = key,
            Label = label,
            LastBackupDate = latest?.Date,
            LastBackupAt = latest?.TakenAt,
            SizeBytes = latest?.SizeBytes,
            IsAvailable = latest is not null,
            RestoreEnabled = restoreEnabled,
        };
    }

    private ApiErrorResponse BuildNotFoundError() => new()
    {
        ErrorCode = "BACKUPS.NOT_FOUND",
        Message = "No backup is available yet for this key.",
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };
}
