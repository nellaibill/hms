using System.Globalization;
using System.Text.RegularExpressions;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HMS.Modules.Backups.Infrastructure;

internal sealed partial class FileSystemBackupStorage : IBackupStorage
{
    private const string DateFolderFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HHmmss";
    private const string ManualSuffix = "_manual";
    private const string DumpExtension = ".dump";

    private readonly BackupOptions _options;
    private readonly ILogger<FileSystemBackupStorage> _logger;

    public FileSystemBackupStorage(IOptions<BackupOptions> options, ILogger<FileSystemBackupStorage> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public string ResolveOutputPath(string key, DateTime takenAtIst, BackupKind kind)
    {
        var fileName = $"{key}_{takenAtIst.ToString(TimeFormat, CultureInfo.InvariantCulture)}"
            + (kind == BackupKind.Manual ? ManualSuffix : string.Empty)
            + DumpExtension;
        return Path.Combine(_options.BackupRootDirectory, takenAtIst.ToString(DateFolderFormat, CultureInfo.InvariantCulture), fileName);
    }

    public Task<IReadOnlyList<BackupFileInfo>> ListAsync(string key, CancellationToken cancellationToken)
    {
        var backups = new List<BackupFileInfo>();
        if (!Directory.Exists(_options.BackupRootDirectory))
        {
            return Task.FromResult<IReadOnlyList<BackupFileInfo>>(backups);
        }

        foreach (var folder in Directory.GetDirectories(_options.BackupRootDirectory))
        {
            var folderName = Path.GetFileName(folder);
            if (folderName is null || !DateOnly.TryParseExact(folderName, DateFolderFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            foreach (var filePath in Directory.EnumerateFiles(folder, $"{key}*{DumpExtension}"))
            {
                var backup = Describe(key, date, folderName, filePath);
                if (backup is not null)
                {
                    backups.Add(backup);
                }
            }
        }

        // Newest first: by date folder, then time in it (an old "<key>.dump" takes its time from
        // the file, which a copy could have changed, so the folder decides the day). Id breaks a
        // tie (a daily and a manual backup started the same second).
        IReadOnlyList<BackupFileInfo> ordered = backups
            .OrderByDescending(backup => backup.Date)
            .ThenByDescending(backup => backup.TakenAt)
            .ThenByDescending(backup => backup.Id, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(ordered);
    }

    public async Task<BackupFileInfo?> GetLatestAsync(string key, CancellationToken cancellationToken)
        => (await ListAsync(key, cancellationToken)).FirstOrDefault();

    /// <summary>Reads one file in a date folder as a backup of <paramref name="key"/>, or null when
    /// its name isn't one of this key's backup names (another key that starts the same way, or a
    /// stray file).</summary>
    private static BackupFileInfo? Describe(string key, DateOnly date, string folderName, string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        var info = new FileInfo(filePath);

        // Written before ADR-198: "<key>.dump", one per day, from the daily run.
        if (string.Equals(fileName, key + DumpExtension, StringComparison.Ordinal))
        {
            var takenAt = TimeZoneInfo.ConvertTime(new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), HospitalTimeZone.India);
            return new BackupFileInfo(key, folderName, date, takenAt, BackupKind.Daily, filePath, info.Length);
        }

        if (!fileName.StartsWith(key + "_", StringComparison.Ordinal))
        {
            return null;
        }

        var match = TimedFileSuffix().Match(fileName[(key.Length + 1)..]);
        if (!match.Success
            || !TimeOnly.TryParseExact(match.Groups["time"].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        var kind = match.Groups["manual"].Success ? BackupKind.Manual : BackupKind.Daily;
        var wallClock = date.ToDateTime(time, DateTimeKind.Unspecified);
        var takenAtIst = new DateTimeOffset(wallClock, HospitalTimeZone.India.GetUtcOffset(wallClock));
        var id = $"{folderName}_{match.Groups["time"].Value}" + (kind == BackupKind.Manual ? ManualSuffix : string.Empty);
        return new BackupFileInfo(key, id, date, takenAtIst, kind, filePath, info.Length);
    }

    [GeneratedRegex(@"^(?<time>\d{6})(?<manual>_manual)?\.dump$", RegexOptions.CultureInvariant)]
    private static partial Regex TimedFileSuffix();

    public Task CleanupOldBackupsAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_options.BackupRootDirectory))
        {
            return Task.CompletedTask;
        }

        var cutoff = HospitalTimeZone.Today.AddDays(-_options.RetentionDays);
        foreach (var directory in Directory.GetDirectories(_options.BackupRootDirectory))
        {
            var name = Path.GetFileName(directory);
            if (name is null || !DateOnly.TryParseExact(name, DateFolderFormat, out var folderDate) || folderDate >= cutoff)
            {
                continue;
            }

            try
            {
                Directory.Delete(directory, recursive: true);
                _logger.LogInformation("Deleted backup folder past the {RetentionDays}-day retention window: {Directory}", _options.RetentionDays, directory);
            }
            catch (Exception ex)
            {
                // Not fatal to the run — an undeleted old folder just means slightly more disk
                // used, not a failed backup; logged so it isn't silently ignored forever.
                _logger.LogWarning(ex, "Failed to delete old backup folder {Directory}", directory);
            }
        }

        return Task.CompletedTask;
    }
}
