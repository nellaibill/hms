using System.Security.Claims;
using FluentAssertions;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Contracts;
using HMS.Modules.Backups.Endpoints;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Endpoints;

public class TenantBackupsControllerTests
{
    private static readonly Guid CallerTenantId = Guid.NewGuid();
    private const string CallerConnectionString = "Host=localhost;Database=hms_caller;Username=u;Password=p";

    private readonly IBackupStorage _storage = Substitute.For<IBackupStorage>();
    private readonly IBackupRunner _runner = Substitute.For<IBackupRunner>();
    private readonly ITenantFilesArchive _filesArchive = Substitute.For<ITenantFilesArchive>();
    private readonly TenantBackupsController _sut;

    public TenantBackupsControllerTests()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(CallerTenantId);
        tenantContext.ConnectionString.Returns(CallerConnectionString);
        var options = Options.Create(new BackupOptions { RetentionDays = 14 });
        _sut = new TenantBackupsController(_storage, _runner, _filesArchive, tenantContext, options)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = SignedInAs("superAdmin") } },
        };
    }

    private static ClaimsPrincipal SignedInAs(string loginType)
        => new(new ClaimsIdentity([new Claim("LoginType", loginType)], "test"));

    // ADR-148, ADR-236: a backup holds every patient's record, so every backup action needs a Super
    // Admin's sign-in or the role's own Backup switch — Settings access (identity-administration.view)
    // alone is not enough. SuperAdminOrPermissionAuthorizationHandlerTests covers the check itself.
    [Fact]
    public void EveryBackupAction_NeedsASuperAdminSignInOrTheBackupSwitch()
    {
        var actions = typeof(TenantBackupsController).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute), inherit: false).Length > 0)
            .ToList();

        actions.Should().HaveCount(7);
        actions.Should().AllSatisfy(action =>
        {
            action.GetCustomAttributes(typeof(HMS.Shared.Infrastructure.RequireSuperAdminOrPermissionAttribute), inherit: false)
                .Cast<HMS.Shared.Infrastructure.RequireSuperAdminOrPermissionAttribute>()
                .Should().ContainSingle().Which.PermissionKeys.Should().Equal("identity-administration.backup");
            action.GetCustomAttributes(typeof(HMS.Shared.Infrastructure.RequirePermissionAttribute), inherit: false).Should().BeEmpty();
            action.GetCustomAttributes(typeof(HMS.Shared.Infrastructure.RequireAnyPermissionAttribute), inherit: false).Should().BeEmpty();
        });
    }

    private static BackupFileInfo Backup(string id, DateTimeOffset takenAt, BackupKind kind, long size = 100)
        => new(CallerTenantId.ToString(), id, DateOnly.FromDateTime(takenAt.DateTime), takenAt, kind, Path.Combine("backups", id + ".dump"), size);

    private static readonly TimeSpan Ist = TimeSpan.FromHours(5.5);

    [Fact]
    public async Task GetMyHistory_ListsTheCallersOwnBackups_WithTimeKindAndRetention()
    {
        _storage.ListAsync(CallerTenantId.ToString(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Backup("2026-12-06_150512_manual", new DateTimeOffset(2026, 12, 6, 15, 5, 12, Ist), BackupKind.Manual, 900),
            Backup("2026-12-06_010002", new DateTimeOffset(2026, 12, 6, 1, 0, 2, Ist), BackupKind.Daily, 800),
        });

        var result = await _sut.GetMyHistory(CancellationToken.None);

        var response = result.Should().BeOfType<OkObjectResult>().Subject.Value
            .Should().BeOfType<ApiResponse<TenantBackupHistoryResponse>>().Subject.Data!;
        response.RetentionDays.Should().Be(14);
        response.Backups.Select(backup => (backup.Id, backup.Kind, backup.SizeBytes)).Should().Equal(
            ("2026-12-06_150512_manual", "manual", 900L),
            ("2026-12-06_010002", "daily", 800L));
        response.Backups[0].TakenAt.Should().Be(new DateTimeOffset(2026, 12, 6, 15, 5, 12, Ist));
    }

    [Fact]
    public async Task BackUpNow_BacksUpTheCallersOwnDatabase_AsAManualBackup()
    {
        var taken = Backup("2026-12-06_150512_manual", new DateTimeOffset(2026, 12, 6, 15, 5, 12, Ist), BackupKind.Manual);
        _runner.RunAsync(CallerTenantId.ToString(), CallerConnectionString, BackupKind.Manual, false, Arg.Any<CancellationToken>())
            .Returns(new BackupRunResult(BackupRunStatus.Succeeded, taken, null));

        var result = await _sut.BackUpNow();

        var item = result.Should().BeOfType<OkObjectResult>().Subject.Value
            .Should().BeOfType<ApiResponse<BackupItemResponse>>().Subject.Data!;
        item.Id.Should().Be("2026-12-06_150512_manual");
        item.Kind.Should().Be("manual");
    }

    [Fact]
    public async Task BackUpNow_Returns409_WhenABackupIsAlreadyRunning()
    {
        _runner.RunAsync(default!, default!, default, default, default).ReturnsForAnyArgs(BackupRunResult.Busy);

        var result = await _sut.BackUpNow();

        var conflict = result.Should().BeOfType<ConflictObjectResult>().Subject;
        conflict.Value.Should().BeOfType<ApiErrorResponse>().Which.ErrorCode.Should().Be("BACKUPS.IN_PROGRESS");
    }

    [Fact]
    public async Task BackUpNow_Returns500WithoutPgDumpsText_WhenTheBackupFails()
    {
        _runner.RunAsync(default!, default!, default, default, default)
            .ReturnsForAnyArgs(new BackupRunResult(BackupRunStatus.Failed, null, "FATAL: password authentication failed for user \"hms\""));

        var result = await _sut.BackUpNow();

        var error = result.Should().BeOfType<ObjectResult>().Subject;
        error.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        var body = error.Value.Should().BeOfType<ApiErrorResponse>().Subject;
        body.ErrorCode.Should().Be("BACKUPS.FAILED");
        body.Message.Should().NotContain("password");
    }

    [Fact]
    public async Task DownloadMyBackup_StreamsTheListedBackupWithThatId()
    {
        var wanted = Backup("2026-12-05_010000", new DateTimeOffset(2026, 12, 5, 1, 0, 0, Ist), BackupKind.Daily);
        _storage.ListAsync(CallerTenantId.ToString(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Backup("2026-12-06_010000", new DateTimeOffset(2026, 12, 6, 1, 0, 0, Ist), BackupKind.Daily),
            wanted,
        });

        var result = await _sut.DownloadMyBackup("2026-12-05_010000", CancellationToken.None);

        var file = result.Should().BeOfType<PhysicalFileResult>().Subject;
        file.FileName.Should().Be(wanted.FilePath);
        file.FileDownloadName.Should().Be("backup-2026-12-05_010000.dump");
    }

    [Theory]
    [InlineData("2026-11-01_010000")]
    [InlineData("..\\..\\appsettings")]
    public async Task DownloadMyBackup_Returns404_ForAnIdNotAmongTheCallersBackups(string backupId)
    {
        _storage.ListAsync(CallerTenantId.ToString(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            Backup("2026-12-06_010000", new DateTimeOffset(2026, 12, 6, 1, 0, 0, Ist), BackupKind.Daily),
        });

        var result = await _sut.DownloadMyBackup(backupId, CancellationToken.None);

        var notFound = result.Should().BeOfType<NotFoundObjectResult>().Subject;
        notFound.Value.Should().BeOfType<ApiErrorResponse>().Which.ErrorCode.Should().Be("BACKUPS.NOT_FOUND");
    }

    [Fact]
    public async Task GetMyFiles_ReturnsTheCallersOwnTenantSummary()
    {
        _filesArchive.GetSummaryAsync(CallerTenantId, Arg.Any<CancellationToken>()).Returns(new TenantFilesSummary(
        [
            new TenantFileCategory("documents", "Documents", 2, 300),
            new TenantFileCategory("branding", "Branding", 1, 50),
        ]));

        var result = await _sut.GetMyFiles(CancellationToken.None);

        var response = result.Should().BeOfType<OkObjectResult>().Subject.Value
            .Should().BeOfType<ApiResponse<TenantFilesSummaryResponse>>().Subject.Data!;
        response.FileCount.Should().Be(3);
        response.TotalSizeBytes.Should().Be(350);
        response.Categories.Select(category => category.Key).Should().Equal("documents", "branding");
    }

    [Fact]
    public async Task DownloadMyFiles_ZipsTheCallersOwnTenant_AndStreamsItFromTheStart()
    {
        var zipBytes = "fake-zip-bytes"u8.ToArray();
        _filesArchive.WriteZipAsync(CallerTenantId, Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                call.Arg<Stream>().Write(zipBytes);
                return 4;
            });

        var result = await _sut.DownloadMyFiles(CancellationToken.None);

        var file = result.Should().BeOfType<FileStreamResult>().Subject;
        await using var stream = file.FileStream;
        file.ContentType.Should().Be("application/zip");
        file.FileDownloadName.Should().StartWith("documents-and-images-").And.EndWith(".zip");
        stream.Position.Should().Be(0);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.ToArray().Should().Equal(zipBytes);
    }

    [Fact]
    public async Task DownloadMyFiles_Returns404_WhenTheTenantHasNoFilesYet()
    {
        _filesArchive.WriteZipAsync(CallerTenantId, Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(0);

        var result = await _sut.DownloadMyFiles(CancellationToken.None);

        var notFound = result.Should().BeOfType<NotFoundObjectResult>().Subject;
        notFound.Value.Should().BeOfType<ApiErrorResponse>().Which.ErrorCode.Should().Be("BACKUPS.NO_FILES");
    }
}
