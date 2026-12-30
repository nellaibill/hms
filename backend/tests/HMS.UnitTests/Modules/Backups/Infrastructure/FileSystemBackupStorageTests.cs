using FluentAssertions;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Infrastructure;

public class FileSystemBackupStorageTests : IDisposable
{
    private readonly string _root;
    private readonly FileSystemBackupStorage _sut;

    public FileSystemBackupStorageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "hms-backup-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(_root);
        var options = Options.Create(new BackupOptions { BackupRootDirectory = _root, RetentionDays = 14 });
        _sut = new FileSystemBackupStorage(options, NullLogger<FileSystemBackupStorage>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void ResolveOutputPath_BuildsDateFolderThenKeyAndTime()
    {
        var path = _sut.ResolveOutputPath("masters", new DateTime(2026, 9, 10, 1, 0, 3), BackupKind.Daily);

        path.Should().Be(Path.Combine(_root, "2026-09-10", "masters_010003.dump"));
    }

    [Fact]
    public void ResolveOutputPath_MarksAManualBackup()
    {
        var path = _sut.ResolveOutputPath("tenant-a", new DateTime(2026, 12, 6, 15, 5, 12), BackupKind.Manual);

        path.Should().Be(Path.Combine(_root, "2026-12-06", "tenant-a_150512_manual.dump"));
    }

    // ADR-198: a day can hold the daily backup and any number of manual ones, each with its time.
    [Fact]
    public async Task ListAsync_ReturnsEveryBackupOfTheKey_NewestFirst_WithTimeAndKind()
    {
        WriteFile("2026-12-05", "tenant-a_010000.dump", "day-1");
        WriteFile("2026-12-06", "tenant-a_010002.dump", "day-2");
        WriteFile("2026-12-06", "tenant-a_150512_manual.dump", "manual");

        var backups = await _sut.ListAsync("tenant-a", CancellationToken.None);

        backups.Select(backup => backup.Id).Should().Equal("2026-12-06_150512_manual", "2026-12-06_010002", "2026-12-05_010000");
        backups[0].Kind.Should().Be(BackupKind.Manual);
        backups[0].TakenAt.Should().Be(new DateTimeOffset(2026, 12, 6, 15, 5, 12, TimeSpan.FromHours(5.5)));
        backups[0].SizeBytes.Should().Be("manual".Length);
        backups[1].Kind.Should().Be(BackupKind.Daily);
        backups[2].Date.Should().Be(new DateOnly(2026, 12, 5));
    }

    [Fact]
    public async Task ListAsync_ReadsABackupWrittenBeforeTimedNames_AsDailyWithTheFilesTime()
    {
        var path = WriteFile("2026-12-04", "tenant-a.dump", "old-style");
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 3, 19, 31, 0, DateTimeKind.Utc)); // 01:01 IST on the 4th

        var backup = (await _sut.ListAsync("tenant-a", CancellationToken.None)).Single();

        backup.Id.Should().Be("2026-12-04");
        backup.Kind.Should().Be(BackupKind.Daily);
        backup.TakenAt.Should().Be(new DateTimeOffset(2026, 12, 4, 1, 1, 0, TimeSpan.FromHours(5.5)));
    }

    [Fact]
    public async Task ListAsync_IgnoresUnfinishedDumps_OtherKeys_AndStrayFiles()
    {
        WriteFile("2026-12-06", "tenant-a_150512_manual.dump.partial", "still-running");
        WriteFile("2026-12-06", "tenant-ab_010000.dump", "another-tenant");
        WriteFile("2026-12-06", "tenant-a_notes.dump", "stray");
        WriteFile("2026-12-06", "tenant-a_010000.dump", "good");

        var backups = await _sut.ListAsync("tenant-a", CancellationToken.None);

        backups.Select(backup => backup.Id).Should().Equal("2026-12-06_010000");
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsNull_WhenNoBackupsExistYet()
    {
        var latest = await _sut.GetLatestAsync("masters", CancellationToken.None);

        latest.Should().BeNull();
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsTheNewestDateThatHasThisKey()
    {
        WriteBackupFile("masters", new DateOnly(2026, 9, 8), "old");
        WriteBackupFile("masters", new DateOnly(2026, 9, 10), "newest");
        WriteBackupFile("masters", new DateOnly(2026, 9, 9), "middle");

        var latest = await _sut.GetLatestAsync("masters", CancellationToken.None);

        latest.Should().NotBeNull();
        latest!.Date.Should().Be(new DateOnly(2026, 9, 10));
        latest.SizeBytes.Should().Be("newest".Length);
    }

    [Fact]
    public async Task GetLatestAsync_FallsBackToAnOlderDate_WhenTheNewestDateIsMissingThisKey()
    {
        // e.g. a day where masters dumped fine but this one tenant's pg_dump failed — that
        // tenant's own last good backup should still be found, not "nothing available".
        WriteBackupFile("tenant-a", new DateOnly(2026, 9, 9), "yesterday-ok");
        Directory.CreateDirectory(Path.Combine(_root, "2026-09-10")); // today's folder exists, but no tenant-a.dump inside it

        var latest = await _sut.GetLatestAsync("tenant-a", CancellationToken.None);

        latest.Should().NotBeNull();
        latest!.Date.Should().Be(new DateOnly(2026, 9, 9));
    }

    [Fact]
    public async Task GetLatestAsync_IgnoresNonDateNamedFolders()
    {
        Directory.CreateDirectory(Path.Combine(_root, "not-a-date"));
        File.WriteAllText(Path.Combine(_root, "not-a-date", "masters.dump"), "should-not-count");

        var latest = await _sut.GetLatestAsync("masters", CancellationToken.None);

        latest.Should().BeNull();
    }

    [Fact]
    public async Task CleanupOldBackupsAsync_DeletesFoldersPastRetention_KeepsRecentOnes()
    {
        var options = Options.Create(new BackupOptions { BackupRootDirectory = _root, RetentionDays = 14 });
        var sut = new FileSystemBackupStorage(options, NullLogger<FileSystemBackupStorage>.Instance);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var oldFolder = WriteBackupFile("masters", today.AddDays(-20), "old");
        var recentFolder = WriteBackupFile("masters", today.AddDays(-5), "recent");

        await sut.CleanupOldBackupsAsync(CancellationToken.None);

        Directory.Exists(oldFolder).Should().BeFalse();
        Directory.Exists(recentFolder).Should().BeTrue();
    }

    [Fact]
    public async Task CleanupOldBackupsAsync_LeavesNonDateFoldersAlone()
    {
        var strayFolder = Path.Combine(_root, "not-a-date-folder");
        Directory.CreateDirectory(strayFolder);

        await _sut.CleanupOldBackupsAsync(CancellationToken.None);

        Directory.Exists(strayFolder).Should().BeTrue();
    }

    private string WriteFile(string dateFolder, string fileName, string content)
    {
        var folder = Path.Combine(_root, dateFolder);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private string WriteBackupFile(string key, DateOnly date, string content)
    {
        var folder = Path.Combine(_root, date.ToString("yyyy-MM-dd"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, $"{key}.dump"), content);
        return folder;
    }
}
