using System.Collections.Concurrent;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Backups.Infrastructure;

/// <summary>
/// The one place a backup file is written (ADR-198). pg_dump writes to "&lt;final name&gt;.partial"
/// and the file is renamed only once pg_dump has succeeded, so a failed dump (or one still
/// running) is never listed or downloaded as if it were a good backup — before, a failed
/// pg_dump could leave a half-written "&lt;key&gt;.dump" that counted as the latest backup.
/// A singleton holding one gate per key, so a "Back up now" never runs alongside another backup
/// of the same database (the daily run waits for it instead).
/// </summary>
internal sealed class BackupRunner : IBackupRunner
{
    private const string PartialSuffix = ".partial";

    private readonly IPgDumpRunner _pgDump;
    private readonly IBackupStorage _storage;
    private readonly TimeProvider _clock;
    private readonly ILogger<BackupRunner> _logger;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public BackupRunner(IPgDumpRunner pgDump, IBackupStorage storage, TimeProvider clock, ILogger<BackupRunner> logger)
    {
        _pgDump = pgDump;
        _storage = storage;
        _clock = clock;
        _logger = logger;
    }

    public async Task<BackupRunResult> RunAsync(string key, string connectionString, BackupKind kind, bool waitIfBusy, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        if (waitIfBusy)
        {
            await gate.WaitAsync(cancellationToken);
        }
        else if (!await gate.WaitAsync(TimeSpan.Zero, cancellationToken))
        {
            return BackupRunResult.Busy;
        }

        try
        {
            var finalPath = NextFreePath(key, kind);
            var partialPath = finalPath + PartialSuffix;

            PgDumpResult result;
            try
            {
                result = await _pgDump.RunAsync(connectionString, partialPath, cancellationToken);
            }
            catch
            {
                TryDelete(partialPath);
                throw;
            }

            if (!result.Succeeded)
            {
                TryDelete(partialPath);
                return new BackupRunResult(BackupRunStatus.Failed, null, result.ErrorOutput);
            }

            File.Move(partialPath, finalPath);
            var backups = await _storage.ListAsync(key, cancellationToken);
            var backup = backups.FirstOrDefault(candidate => string.Equals(candidate.FilePath, finalPath, StringComparison.OrdinalIgnoreCase));
            return new BackupRunResult(BackupRunStatus.Succeeded, backup, null);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The file name for a backup starting now (India time, to the second). Two backups
    /// of one key can't run at once (the gate), but two quick ones can start in the same second:
    /// the later one then takes the next free second rather than overwriting the first.</summary>
    private string NextFreePath(string key, BackupKind kind)
    {
        var nowIst = TimeZoneInfo.ConvertTimeFromUtc(_clock.GetUtcNow().UtcDateTime, HospitalTimeZone.India);
        var takenAtIst = new DateTime(nowIst.Ticks - (nowIst.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Unspecified);

        var path = _storage.ResolveOutputPath(key, takenAtIst, kind);
        while (File.Exists(path) || File.Exists(path + PartialSuffix))
        {
            takenAtIst = takenAtIst.AddSeconds(1);
            path = _storage.ResolveOutputPath(key, takenAtIst, kind);
        }

        return path;
    }

    private void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            // A leftover ".partial" is never listed as a backup, and the retention clean-up
            // removes its date folder in time — so this is worth a warning, not a failure.
            _logger.LogWarning(ex, "Could not delete the unfinished backup file {Path}", path);
        }
    }
}
