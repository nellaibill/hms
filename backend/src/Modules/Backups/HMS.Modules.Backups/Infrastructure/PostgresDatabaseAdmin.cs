using HMS.Modules.Backups.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace HMS.Modules.Backups.Infrastructure;

/// <summary>
/// <see cref="IPostgresDatabaseAdmin"/> on ConnectionStrings:PlatformAdmin (ADR-227). Pooling is
/// off for every connection made here: a pooled idle connection to a database would block the
/// very rename or drop this class is about to run on it.
/// </summary>
internal sealed class PostgresDatabaseAdmin : IPostgresDatabaseAdmin
{
    private const int MaxSwapAttempts = 5;
    private static readonly TimeSpan SwapRetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly string _adminConnectionString;
    private readonly ILogger<PostgresDatabaseAdmin> _logger;

    public PostgresDatabaseAdmin(IConfiguration configuration, ILogger<PostgresDatabaseAdmin> logger)
    {
        var configured = configuration.GetConnectionString("PlatformAdmin")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:PlatformAdmin' configuration value.");
        _adminConnectionString = new NpgsqlConnectionStringBuilder(configured) { Pooling = false }.ConnectionString;
        _logger = logger;
    }

    public string ConnectionStringFor(string databaseName)
        => new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = databaseName }.ConnectionString;

    public async Task<bool> ExistsAsync(string databaseName, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", connection);
        command.Parameters.AddWithValue("name", databaseName);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task CreateAsync(string databaseName, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(cancellationToken);
        await ExecuteAsync(connection, $"CREATE DATABASE {Quote(databaseName)}", cancellationToken);
    }

    public async Task DropAsync(string databaseName, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(cancellationToken);
        await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {Quote(databaseName)} WITH (FORCE)", cancellationToken);
    }

    public async Task<IReadOnlySet<string>> GetExtensionNamesAsync(string databaseName, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(ConnectionStringFor(databaseName));
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT extname FROM pg_extension", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }
        return names;
    }

    public async Task<bool> SwapAsync(string liveDatabaseName, string replacementDatabaseName, string previousCopyName, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            // The app's own idle pooled connections to the live database go first; the
            // server-side terminate below catches the ones busy in a request right now.
            NpgsqlConnection.ClearAllPools();

            await using var connection = await OpenAdminAsync(cancellationToken);
            await TerminateOwnConnectionsAsync(connection, liveDatabaseName, cancellationToken);

            try
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await ExecuteAsync(connection, $"ALTER DATABASE {Quote(liveDatabaseName)} RENAME TO {Quote(previousCopyName)}", cancellationToken, transaction);
                await ExecuteAsync(connection, $"ALTER DATABASE {Quote(replacementDatabaseName)} RENAME TO {Quote(liveDatabaseName)}", cancellationToken, transaction);
                await transaction.CommitAsync(cancellationToken);

                // Anything pooled in between was opened on the database that is now the
                // previous copy; drop it so the next request connects to the restored one.
                NpgsqlConnection.ClearAllPools();
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse)
            {
                if (attempt >= MaxSwapAttempts)
                {
                    _logger.LogWarning("Database '{Database}' is still in use by another Postgres user after {Attempts} attempts; restore not swapped in", liveDatabaseName, attempt);
                    return false;
                }

                await Task.Delay(SwapRetryDelay, cancellationToken);
            }
        }
    }

    public async Task<IReadOnlyList<DatabaseListing>> ListAsync(string namePrefix, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAdminAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT d.datname, pg_database_size(d.datname), pg_get_userbyid(d.datdba) = current_user
            FROM pg_database d
            WHERE d.datname LIKE @pattern ESCAPE '\'
            ORDER BY d.datname
            """,
            connection);
        command.Parameters.AddWithValue("pattern", EscapeLike(namePrefix) + "%");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var listings = new List<DatabaseListing>();
        while (await reader.ReadAsync(cancellationToken))
        {
            listings.Add(new DatabaseListing(reader.GetString(0), reader.GetInt64(1), reader.GetBoolean(2)));
        }
        return listings;
    }

    /// <summary>Only the app user's own sessions: Postgres refuses to end another user's, and
    /// those (pgAdmin, psql) are left for <see cref="SwapAsync"/> to report back.</summary>
    private static async Task TerminateOwnConnectionsAsync(NpgsqlConnection connection, string databaseName, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid() AND usename = current_user",
            connection);
        command.Parameters.AddWithValue("name", databaseName);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<NpgsqlConnection> OpenAdminAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Names reaching here are already checked against DatabaseRestoreNames.IsSafeIdentifier;
    /// quoting is the second line of defence, since DDL can't take a parameter.</summary>
    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string EscapeLike(string value) => value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
