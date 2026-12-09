using System.ComponentModel;
using System.Diagnostics;
using HMS.Modules.Backups.Application.Abstractions;
using HMS.Modules.Backups.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace HMS.Modules.Backups.Infrastructure;

/// <summary>
/// Shells out to pg_restore, the counterpart of <see cref="PgDumpRunner"/> (ADR-227). Same
/// rule for the password: it goes to the child process through PGPASSWORD, never on the
/// command line, which every other process on the machine can read.
/// </summary>
internal sealed class PgRestoreRunner : IPgRestoreRunner
{
    private readonly BackupOptions _options;
    private readonly ILogger<PgRestoreRunner> _logger;

    public PgRestoreRunner(IOptions<BackupOptions> options, ILogger<PgRestoreRunner> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<PgRestoreResult> ListAsync(string backupFilePath, CancellationToken cancellationToken)
        => RunAsync(BuildListStartInfo(_options.ResolvePgRestoreExecutablePath(), backupFilePath), cancellationToken);

    public Task<PgRestoreResult> RestoreAsync(string connectionString, string backupFilePath, string listFilePath, CancellationToken cancellationToken)
        => RunAsync(
            BuildRestoreStartInfo(new NpgsqlConnectionStringBuilder(connectionString), _options.ResolvePgRestoreExecutablePath(), backupFilePath, listFilePath),
            cancellationToken);

    private async Task<PgRestoreResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        Process process;
        try
        {
            process = Process.Start(startInfo) ?? throw new InvalidOperationException("pg_restore did not start.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _logger.LogError(
                ex,
                "Failed to start pg_restore at '{Path}' — is it installed next to pg_dump, or does Backups:PgRestoreExecutablePath point at it?",
                startInfo.FileName);
            return new PgRestoreResult(false, string.Empty, $"pg_restore could not be started: {ex.Message}", CouldNotStart: true);
        }

        using (process)
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (process.ExitCode != 0)
            {
                _logger.LogError("pg_restore exited with code {ExitCode}: {Error}", process.ExitCode, stderr);
                return new PgRestoreResult(false, stdout, stderr);
            }

            return new PgRestoreResult(true, stdout, null);
        }
    }

    internal static ProcessStartInfo BuildListStartInfo(string pgRestoreExecutablePath, string backupFilePath)
    {
        var startInfo = NewStartInfo(pgRestoreExecutablePath);
        startInfo.ArgumentList.Add("-l");
        startInfo.ArgumentList.Add(backupFilePath);
        return startInfo;
    }

    /// <summary>--no-owner/--no-acl: every object ends up owned by the user running the restore
    /// (the app's own Postgres user), whoever owned it on the server the backup came from.
    /// --single-transaction with --exit-on-error: a failed restore leaves nothing half-loaded.</summary>
    internal static ProcessStartInfo BuildRestoreStartInfo(NpgsqlConnectionStringBuilder connection, string pgRestoreExecutablePath, string backupFilePath, string listFilePath)
    {
        var startInfo = NewStartInfo(pgRestoreExecutablePath);
        startInfo.ArgumentList.Add("-h");
        startInfo.ArgumentList.Add(connection.Host ?? "localhost");
        startInfo.ArgumentList.Add("-p");
        startInfo.ArgumentList.Add(connection.Port.ToString());
        startInfo.ArgumentList.Add("-U");
        startInfo.ArgumentList.Add(connection.Username ?? string.Empty);
        startInfo.ArgumentList.Add("-d");
        startInfo.ArgumentList.Add(connection.Database ?? string.Empty);
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-acl");
        startInfo.ArgumentList.Add("--single-transaction");
        startInfo.ArgumentList.Add("--exit-on-error");
        startInfo.ArgumentList.Add("-L");
        startInfo.ArgumentList.Add(listFilePath);
        startInfo.ArgumentList.Add(backupFilePath);
        startInfo.Environment["PGPASSWORD"] = connection.Password ?? string.Empty;
        return startInfo;
    }

    private static ProcessStartInfo NewStartInfo(string pgRestoreExecutablePath) => new()
    {
        FileName = pgRestoreExecutablePath,
        RedirectStandardError = true,
        RedirectStandardOutput = true,
        UseShellExecute = false,
        CreateNoWindow = true,
    };
}
