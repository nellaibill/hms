using FluentAssertions;
using HMS.Modules.Backups.Configuration;
using HMS.Modules.Backups.Infrastructure;
using Xunit;

namespace HMS.UnitTests.Modules.Backups.Infrastructure;

// ADR-227: the names a restore gives its databases, and which entries pg_restore skips.
public class DatabaseRestoreNamesTests
{
    // 10:00:12 UTC is 3:30:12 PM in India — the names carry the hospital's time (ADR-147).
    private static readonly DateTimeOffset At = new(2026, 12, 9, 10, 0, 12, TimeSpan.Zero);

    [Fact]
    public void Replacement_AndPreviousCopy_AreNamedInIndiaTime()
    {
        DatabaseRestoreNames.Replacement("hms_lhs", At).Should().Be("hms_lhs_restoring_20261209153012");
        DatabaseRestoreNames.PreviousCopy("hms_lhs", At).Should().Be("hms_lhs_old_20261209_1530");
        DatabaseRestoreNames.PreviousCopy("hms_lhs", At, attempt: 2).Should().Be("hms_lhs_old_20261209_1530_2");
    }

    [Fact]
    public void TryGetCopiedAt_ReadsTheIndiaTimeInTheName_AsUtc()
    {
        // The copy made by hand on 5 Dec, before this feature, follows the same pattern.
        DatabaseRestoreNames.TryGetCopiedAt("hms_lhs_old_20261205_2053", "hms_lhs", out var copiedAt).Should().BeTrue();

        copiedAt.Should().Be(new DateTime(2026, 12, 5, 15, 23, 0, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData("hms_lhs_old_20261209_1530", true)]
    [InlineData("hms_lhs_old_20261209_1530_2", true)]
    [InlineData("hms_lhs", false)] // the live database itself
    [InlineData("hms_lhs_bkp_28sep26", false)] // a hand-made copy with another pattern
    [InlineData("hms_lhs_old_latest", false)]
    [InlineData("hms_lhs_old_20261209_1530_extra", false)]
    [InlineData("hms_lhs2_old_20261209_1530", false)] // another hospital's database
    [InlineData("hms_lhs_restoring_20261209153012", false)]
    public void IsPreviousCopyOf_MatchesOnlyThisDatabasesOldCopies(string candidate, bool expected)
    {
        DatabaseRestoreNames.IsPreviousCopyOf(candidate, "hms_lhs").Should().Be(expected);
    }

    [Theory]
    [InlineData("hms_lhs_old_20261209_1530", true)]
    [InlineData("Hms_lhs", false)]
    [InlineData("hms\"lhs", false)]
    [InlineData("hms lhs", false)]
    [InlineData("1hms", false)]
    public void IsSafeIdentifier_AllowsOnlyPlainLowerCaseNames(string name, bool expected)
    {
        DatabaseRestoreNames.IsSafeIdentifier(name).Should().Be(expected);
    }

    [Fact]
    public void IsSafeIdentifier_RefusesNamesPostgresWouldCut()
    {
        DatabaseRestoreNames.IsSafeIdentifier(new string('a', 63)).Should().BeTrue();
        DatabaseRestoreNames.IsSafeIdentifier(new string('a', 64)).Should().BeFalse();
    }

    private const string TableOfContents =
        ";\r\n" +
        "; Archive created at 2026-12-09 00:59:59\r\n" +
        ";     dbname: hms_lhs\r\n" +
        "9; 2615 26297 SCHEMA - activity_log hms\r\n" +
        "2; 3079 26316 EXTENSION - vector \r\n" +
        "7051; 0 0 COMMENT - EXTENSION vector \r\n" +
        "6865; 0 26644 TABLE DATA activity_log __ef_migrations_history hms\r\n";

    [Fact]
    public void BuildRestoreList_SkipsAnExtensionTheNewDatabaseAlreadyHas_AndItsComment()
    {
        var list = DatabaseRestoreNames.BuildRestoreList(TableOfContents, new HashSet<string> { "plpgsql", "vector" });

        list.Should().NotContain("EXTENSION - vector").And.NotContain("COMMENT - EXTENSION vector");
        list.Should().Contain("9; 2615 26297 SCHEMA - activity_log hms\n");
        list.Should().Contain("6865; 0 26644 TABLE DATA activity_log __ef_migrations_history hms\n");
        list.Should().NotContain("\r");
    }

    [Fact]
    public void BuildRestoreList_KeepsAnExtensionTheNewDatabaseLacks_SoTheRestoreFailsLoudly()
    {
        var list = DatabaseRestoreNames.BuildRestoreList(TableOfContents, new HashSet<string> { "plpgsql" });

        list.Should().Contain("2; 3079 26316 EXTENSION - vector");
        list.Should().Contain("7051; 0 0 COMMENT - EXTENSION vector");
    }

    [Fact]
    public void FindNewestPostgresTool_PicksTheHighestVersionThatHasTheTool()
    {
        var root = Path.Combine(Path.GetTempPath(), $"hms-pg-{Guid.NewGuid():N}");
        try
        {
            foreach (var version in new[] { "16", "18", "9.6", "notes" })
            {
                Directory.CreateDirectory(Path.Combine(root, version, "bin"));
            }
            File.WriteAllText(Path.Combine(root, "16", "bin", "pg_restore.exe"), string.Empty);
            File.WriteAllText(Path.Combine(root, "9.6", "bin", "pg_restore.exe"), string.Empty);
            File.WriteAllText(Path.Combine(root, "notes", "bin", "pg_restore.exe"), string.Empty);
            // 18 exists but has no pg_restore, so 16 wins.

            BackupOptions.FindNewestPostgresTool(root, "pg_restore.exe").Should().Be(Path.Combine(root, "16", "bin", "pg_restore.exe"));
            BackupOptions.FindNewestPostgresTool(Path.Combine(root, "missing"), "pg_restore.exe").Should().BeNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PgRestorePath_DefaultsToTheFolderPgDumpIsIn()
    {
        var pgDump = Path.Combine("pg", "18", "bin", "pg_dump.exe");

        new BackupOptions { PgDumpExecutablePath = pgDump }.ResolvePgRestoreExecutablePath()
            .Should().Be(Path.Combine("pg", "18", "bin", "pg_restore.exe"));
        // A bare "pg_dump" means "from PATH"; on a Windows box with no pg_restore on PATH the
        // standard Postgres install folder is used instead (that is the dev machine's setup).
        new BackupOptions { PgDumpExecutablePath = "pg_dump" }.ResolvePgRestoreExecutablePath()
            .Should().Match(path => path == "pg_restore" || path.EndsWith(Path.Combine("bin", "pg_restore.exe")));
        new BackupOptions { PgDumpExecutablePath = pgDump, PgRestoreExecutablePath = "custom_restore" }.ResolvePgRestoreExecutablePath()
            .Should().Be("custom_restore");
    }
}
