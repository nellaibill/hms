using FluentAssertions;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Infrastructure;

/// <summary>ADR-198: one place writes backups — under a ".partial" name until pg_dump succeeds,
/// one at a time per database, each named by the India time it started.</summary>
public class BackupRunnerTests : IDisposable
{
    private const string Key = "tenant-a";
    private const string ConnectionString = "Host=localhost;Database=hms_a;Username=u;Password=p";

    // 09:35:12 UTC = 15:05:12 India time.
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 6, 9, 35, 12, 400, TimeSpan.Zero));
    private readonly IPgDumpRunner _pgDump = Substitute.For<IPgDumpRunner>();
    private readonly string _root;
    private readonly FileSystemBackupStorage _storage;
    private readonly BackupRunner _sut;

    public BackupRunnerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "hms-backup-runner-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(_root);
        _storage = new FileSystemBackupStorage(
            Options.Create(new BackupOptions { BackupRootDirectory = _root, RetentionDays = 14 }),
            NullLogger<FileSystemBackupStorage>.Instance);
        _sut = new BackupRunner(_pgDump, _storage, _clock, NullLogger<BackupRunner>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_WritesToAPartialFile_ThenKeepsItUnderItsTimedName()
    {
        string? writtenTo = null;
        _pgDump.RunAsync(ConnectionString, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            writtenTo = call.ArgAt<string>(1);
            Directory.CreateDirectory(Path.GetDirectoryName(writtenTo)!);
            File.WriteAllText(writtenTo, "dump-bytes");
            return new PgDumpResult(true, null);
        });

        var result = await _sut.RunAsync(Key, ConnectionString, BackupKind.Manual, waitIfBusy: false, CancellationToken.None);

        writtenTo.Should().EndWith(".partial");
        File.Exists(writtenTo).Should().BeFalse();
        result.Status.Should().Be(BackupRunStatus.Succeeded);
        result.Backup!.Id.Should().Be("2026-12-06_150512_manual");
        result.Backup.Kind.Should().Be(BackupKind.Manual);
        result.Backup.TakenAt.Should().Be(new DateTimeOffset(2026, 12, 6, 15, 5, 12, TimeSpan.FromHours(5.5)));
        result.Backup.SizeBytes.Should().Be("dump-bytes".Length);
        File.Exists(Path.Combine(_root, "2026-12-06", "tenant-a_150512_manual.dump")).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_KeepsNothing_WhenPgDumpFails()
    {
        _pgDump.RunAsync(ConnectionString, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var path = call.ArgAt<string>(1);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "half-written");
            return new PgDumpResult(false, "connection refused");
        });

        var result = await _sut.RunAsync(Key, ConnectionString, BackupKind.Daily, waitIfBusy: true, CancellationToken.None);

        result.Status.Should().Be(BackupRunStatus.Failed);
        result.ErrorOutput.Should().Be("connection refused");
        (await _storage.ListAsync(Key, CancellationToken.None)).Should().BeEmpty();
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_ReturnsBusy_WhenABackupOfTheSameKeyIsRunning_AndNotAskedToWait()
    {
        var release = new TaskCompletionSource<PgDumpResult>();
        _pgDump.RunAsync(ConnectionString, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => release.Task);

        var first = _sut.RunAsync(Key, ConnectionString, BackupKind.Daily, waitIfBusy: true, CancellationToken.None);
        var second = await _sut.RunAsync(Key, ConnectionString, BackupKind.Manual, waitIfBusy: false, CancellationToken.None);
        release.SetResult(new PgDumpResult(false, "stopped by the test"));
        await first;

        second.Status.Should().Be(BackupRunStatus.Busy);
        await _pgDump.Received(1).RunAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_TakesTheNextSecond_WhenABackupStartedInTheSameSecondAlreadyExists()
    {
        _pgDump.RunAsync(ConnectionString, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var path = call.ArgAt<string>(1);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "dump");
            return new PgDumpResult(true, null);
        });

        var first = await _sut.RunAsync(Key, ConnectionString, BackupKind.Manual, waitIfBusy: false, CancellationToken.None);
        var second = await _sut.RunAsync(Key, ConnectionString, BackupKind.Manual, waitIfBusy: false, CancellationToken.None);

        first.Backup!.Id.Should().Be("2026-12-06_150512_manual");
        second.Backup!.Id.Should().Be("2026-12-06_150513_manual");
        (await _storage.ListAsync(Key, CancellationToken.None)).Should().HaveCount(2);
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
