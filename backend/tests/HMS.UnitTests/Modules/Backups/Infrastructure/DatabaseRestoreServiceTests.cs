using FluentAssertions;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Infrastructure;
using HMS.Modules.Platform.Application.Abstractions;
using HMS.Modules.Platform.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Infrastructure;

// ADR-227: Platform Admin → Restore. The live database is only touched by the final swap, and
// whatever goes wrong before it leaves the hospital's data as it was.
public class DatabaseRestoreServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly TenantInfo Lhs = new(TenantId, "lhs", "hms_lhs", "Host=localhost;Database=hms_lhs;Username=hms;Password=hms", true, [], [DatabaseRestoreFeature.Key]);

    // 3:30:12 PM in India.
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 12, TimeSpan.Zero);
    private const string Replacement = "hms_lhs_restoring_20261209153012";
    private const string PreviousCopy = "hms_lhs_old_20261209_1530";
    private const string BackupFile = "upload.dump";
    private const string TableOfContents = "2; 3079 26316 EXTENSION - vector \n9; 2615 26297 SCHEMA - billing hms\n";

    private readonly ITenantDirectory _tenantDirectory = Substitute.For<ITenantDirectory>();
    private readonly IPlatformDashboardService _platformDashboard = Substitute.For<IPlatformDashboardService>();
    private readonly IPostgresDatabaseAdmin _databaseAdmin = Substitute.For<IPostgresDatabaseAdmin>();
    private readonly IPgRestoreRunner _pgRestore = Substitute.For<IPgRestoreRunner>();
    private readonly DatabaseRestoreService _sut;

    public DatabaseRestoreServiceTests()
    {
        _tenantDirectory.FindByIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(Lhs);
        _tenantDirectory.GetAllActiveTenantsAsync(Arg.Any<CancellationToken>()).Returns([Lhs]);
        _pgRestore.ListAsync(BackupFile, Arg.Any<CancellationToken>()).Returns(new PgRestoreResult(true, TableOfContents, null));
        _pgRestore.RestoreAsync(Arg.Any<string>(), BackupFile, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new PgRestoreResult(true, string.Empty, null));
        _databaseAdmin.GetExtensionNamesAsync(Replacement, Arg.Any<CancellationToken>()).Returns(new HashSet<string> { "plpgsql", "vector" });
        _databaseAdmin.ConnectionStringFor(Replacement).Returns($"Database={Replacement}");
        _databaseAdmin.SwapAsync("hms_lhs", Replacement, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _platformDashboard.MigrateAsync(TenantId, Arg.Any<CancellationToken>()).Returns(Result<TenantListItemResponse>.Success(new TenantListItemResponse()));

        _sut = new DatabaseRestoreService(_tenantDirectory, _platformDashboard, _databaseAdmin, _pgRestore, new FixedTimeProvider(Now), NullLogger<DatabaseRestoreService>.Instance);
    }

    [Fact]
    public async Task Restore_RestoresIntoANewDatabase_SwapsItIn_KeepsTheOldDataAsACopy_ThenMigrates()
    {
        var result = await _sut.RestoreAsync(TenantId, BackupFile, "LHS", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PreviousCopyName.Should().Be(PreviousCopy);
        result.Value.DatabaseName.Should().Be("hms_lhs");
        result.Value.MigrationSucceeded.Should().BeTrue();
        Received.InOrder(() =>
        {
            _databaseAdmin.CreateAsync(Replacement, Arg.Any<CancellationToken>());
            _pgRestore.RestoreAsync($"Database={Replacement}", BackupFile, Arg.Any<string>(), Arg.Any<CancellationToken>());
            _databaseAdmin.SwapAsync("hms_lhs", Replacement, PreviousCopy, Arg.Any<CancellationToken>());
            _platformDashboard.MigrateAsync(TenantId, Arg.Any<CancellationToken>());
        });
        await _databaseAdmin.DidNotReceive().DropAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_RefusesAWrongHospitalCode_WithoutTouchingAnyDatabase()
    {
        var result = await _sut.RestoreAsync(TenantId, BackupFile, "demo", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.ConfirmationMismatch);
        await _pgRestore.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
        await _databaseAdmin.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task Restore_SwitchedOffInTheHospitalsFeatures_IsRefused_WithoutTouchingAnyDatabase()
    {
        var withoutRestore = Lhs with { EnabledFeatures = ["settings", "settings.backup"] };
        _tenantDirectory.FindByIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(withoutRestore);

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.RestoreNotEnabled);
        await _pgRestore.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
        await _databaseAdmin.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public void RestoreSwitch_IsASubFeatureOfBackup_SoTheFeaturesPageListsIt()
    {
        FeatureCatalog.SubFeatures.Should().ContainEquivalentOf(new SubFeature(DatabaseRestoreFeature.Key, "settings.backup"));
    }

    [Fact]
    public async Task Restore_UnknownHospital_IsNotFound()
    {
        var result = await _sut.RestoreAsync(Guid.NewGuid(), BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.HospitalNotFound);
    }

    [Fact]
    public async Task Restore_RefusesAFileThatIsNotABackup_BeforeCreatingAnything()
    {
        _pgRestore.ListAsync(BackupFile, Arg.Any<CancellationToken>()).Returns(new PgRestoreResult(false, string.Empty, "pg_restore: error: input file does not appear to be a valid archive"));

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.InvalidBackupFile);
        await _databaseAdmin.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task Restore_WhenPgRestoreIsMissing_SaysSo_InsteadOfBlamingTheFile()
    {
        _pgRestore.ListAsync(BackupFile, Arg.Any<CancellationToken>())
            .Returns(new PgRestoreResult(false, string.Empty, "pg_restore could not be started", CouldNotStart: true));

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.PgRestoreMissing);
        result.Error.Should().Contain("pg_restore was not found");
        await _databaseAdmin.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task Restore_ThatFails_DropsTheNewDatabase_AndNeverSwaps()
    {
        _pgRestore.RestoreAsync(Arg.Any<string>(), BackupFile, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new PgRestoreResult(false, string.Empty, "pg_restore: error: could not execute query: ERROR:  relation already exists"));

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.RestoreFailed);
        result.Error.Should().Contain("not changed").And.Contain("relation already exists");
        await _databaseAdmin.DidNotReceiveWithAnyArgs().SwapAsync(default!, default!, default!, default);
        await _databaseAdmin.Received(1).DropAsync(Replacement, Arg.Any<CancellationToken>());
        await _platformDashboard.DidNotReceiveWithAnyArgs().MigrateAsync(default, default);
    }

    [Fact]
    public async Task Restore_WhenSomeoneElseStaysConnected_DropsTheNewDatabase_AndSaysSo()
    {
        _databaseAdmin.SwapAsync("hms_lhs", Replacement, PreviousCopy, Arg.Any<CancellationToken>()).Returns(false);

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.DatabaseInUse);
        await _databaseAdmin.Received(1).DropAsync(Replacement, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_WhenTheSwapThrows_StillDropsTheNewDatabase()
    {
        _databaseAdmin.SwapAsync("hms_lhs", Replacement, PreviousCopy, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("connection lost"));

        var act = () => _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        await _databaseAdmin.Received(1).DropAsync(Replacement, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_TwiceInOneMinute_NumbersTheSecondCopy()
    {
        _databaseAdmin.ExistsAsync(PreviousCopy, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.Value!.PreviousCopyName.Should().Be(PreviousCopy + "_2");
        await _databaseAdmin.Received(1).SwapAsync("hms_lhs", Replacement, PreviousCopy + "_2", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_SkipsTheBackupsExtensionEntries_TheNewDatabaseAlreadyHas()
    {
        string? listed = null;
        _pgRestore.RestoreAsync(Arg.Any<string>(), BackupFile, Arg.Do<string>(path => listed = File.ReadAllText(path)), Arg.Any<CancellationToken>())
            .Returns(new PgRestoreResult(true, string.Empty, null));

        await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        listed.Should().Be("9; 2615 26297 SCHEMA - billing hms\n");
    }

    [Fact]
    public async Task Restore_WhoseMigrationFails_IsStillRestored_AndReportsTheMigration()
    {
        _platformDashboard.MigrateAsync(TenantId, Arg.Any<CancellationToken>())
            .Returns(Result<TenantListItemResponse>.Failure("PLATFORM.MIGRATION_FAILED", "Migration failed for hospital 'lhs'."));

        var result = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.MigrationSucceeded.Should().BeFalse();
        result.Value.MigrationError.Should().Be("Migration failed for hospital 'lhs'.");
    }

    [Fact]
    public async Task Restore_WhileAnotherIsRunning_IsRefused()
    {
        var release = new TaskCompletionSource<PgRestoreResult>();
        _pgRestore.ListAsync(BackupFile, Arg.Any<CancellationToken>()).Returns(release.Task);

        var first = _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);
        var second = await _sut.RestoreAsync(TenantId, BackupFile, "lhs", CancellationToken.None);
        release.SetResult(new PgRestoreResult(true, TableOfContents, null));
        await first;

        second.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.RestoreInProgress);
        (await first).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task PreviousCopies_ListsOnlyEachHospitalsOldCopies_NewestFirst()
    {
        _databaseAdmin.ListAsync("hms_lhs_old_", Arg.Any<CancellationToken>()).Returns(
        [
            new DatabaseListing("hms_lhs_old_20261205_2053", 142_000_000, true),
            new DatabaseListing("hms_lhs_old_20261209_1530", 102_000_000, false),
            new DatabaseListing("hms_lhs_old_notes", 1, true),
        ]);

        var copies = await _sut.GetPreviousCopiesAsync(CancellationToken.None);

        copies.Select(c => c.Name).Should().Equal("hms_lhs_old_20261209_1530", "hms_lhs_old_20261205_2053");
        copies[0].CanDelete.Should().BeFalse();
        copies[1].CanDelete.Should().BeTrue();
        copies[1].HospitalCode.Should().Be("lhs");
        copies[1].CopiedAt.Should().Be(new DateTime(2026, 12, 5, 15, 23, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task DeletePreviousCopy_DropsIt()
    {
        _databaseAdmin.ExistsAsync(PreviousCopy, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.DeletePreviousCopyAsync(PreviousCopy, PreviousCopy, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _databaseAdmin.Received(1).DropAsync(PreviousCopy, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeletePreviousCopy_NeedsTheNameTypedExactly()
    {
        var result = await _sut.DeletePreviousCopyAsync(PreviousCopy, "hms_lhs_old", CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.ConfirmationMismatch);
        await _databaseAdmin.DidNotReceiveWithAnyArgs().DropAsync(default!, default);
    }

    [Theory]
    [InlineData("hms_lhs")] // the live database
    [InlineData("hms_platform")]
    [InlineData("hms_lhs_bkp_28sep26")]
    public async Task DeletePreviousCopy_NeverDropsAnythingButAPreviousCopy(string name)
    {
        _databaseAdmin.ExistsAsync(name, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.DeletePreviousCopyAsync(name, name, CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.CopyNotFound);
        await _databaseAdmin.DidNotReceiveWithAnyArgs().DropAsync(default!, default);
    }

    [Fact]
    public async Task DeletePreviousCopy_OwnedByAnotherPostgresUser_SaysSo()
    {
        _databaseAdmin.ExistsAsync(PreviousCopy, Arg.Any<CancellationToken>()).Returns(true);
        _databaseAdmin.DropAsync(PreviousCopy, Arg.Any<CancellationToken>())
            .ThrowsAsync(new PostgresException("must be owner of database", "ERROR", "ERROR", PostgresErrorCodes.InsufficientPrivilege));

        var result = await _sut.DeletePreviousCopyAsync(PreviousCopy, PreviousCopy, CancellationToken.None);

        result.ErrorCode.Should().Be(DatabaseRestoreErrorCodes.CopyNotOwned);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
