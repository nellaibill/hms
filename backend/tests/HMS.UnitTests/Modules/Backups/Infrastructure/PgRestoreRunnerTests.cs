using FluentAssertions;
using HMS.Modules.Backups.Infrastructure;
using Npgsql;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Infrastructure;

public class PgRestoreRunnerTests
{
    [Fact]
    public void BuildRestoreStartInfo_RestoresTheListedEntriesAsOneTransaction_PasswordOnlyViaEnvironment()
    {
        var connection = new NpgsqlConnectionStringBuilder("Host=db.internal;Port=5433;Database=hms_lhs_restoring_20261209153012;Username=hms;Password=s3cret!");

        var startInfo = PgRestoreRunner.BuildRestoreStartInfo(connection, "C:\\pg\\pg_restore.exe", "C:\\tmp\\upload.dump", "C:\\tmp\\upload.list");

        startInfo.FileName.Should().Be("C:\\pg\\pg_restore.exe");
        startInfo.ArgumentList.Should().ContainInOrder(
            "-h", "db.internal", "-p", "5433", "-U", "hms", "-d", "hms_lhs_restoring_20261209153012",
            "--no-owner", "--no-acl", "--single-transaction", "--exit-on-error",
            "-L", "C:\\tmp\\upload.list", "C:\\tmp\\upload.dump");
        startInfo.ArgumentList.Should().NotContain("s3cret!");
        startInfo.Environment["PGPASSWORD"].Should().Be("s3cret!");
        startInfo.UseShellExecute.Should().BeFalse();
    }

    [Fact]
    public void BuildListStartInfo_OnlyReadsTheFile()
    {
        var startInfo = PgRestoreRunner.BuildListStartInfo("pg_restore", "upload.dump");

        startInfo.ArgumentList.Should().Equal("-l", "upload.dump");
        startInfo.RedirectStandardOutput.Should().BeTrue();
    }
}
