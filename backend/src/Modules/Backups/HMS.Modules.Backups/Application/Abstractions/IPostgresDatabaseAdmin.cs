namespace HMS.Modules.Backups.Application.Abstractions;

/// <summary>
/// The server-level Postgres work a restore needs (ADR-227): create, rename, drop and list
/// whole databases. Runs on ConnectionStrings:PlatformAdmin, the connection hospital
/// provisioning already uses for CREATE/DROP DATABASE. Every name passed in must already be a
/// plain lower-case identifier (see DatabaseRestoreNames.IsSafeIdentifier).
/// </summary>
public interface IPostgresDatabaseAdmin
{
    Task<bool> ExistsAsync(string databaseName, CancellationToken cancellationToken);

    /// <summary>CREATE DATABASE from template1, so it starts with the extensions the server
    /// admin put there (pgvector — the app's own user can't create it, see
    /// docs/modules/Documents/DocumentManagement.md).</summary>
    Task CreateAsync(string databaseName, CancellationToken cancellationToken);

    /// <summary>DROP DATABASE … WITH (FORCE). Throws when the app's Postgres user doesn't own it.</summary>
    Task DropAsync(string databaseName, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> GetExtensionNamesAsync(string databaseName, CancellationToken cancellationToken);

    /// <summary>Closes the app's own connections to <paramref name="liveDatabaseName"/>, then in
    /// one transaction renames it to <paramref name="previousCopyName"/> and
    /// <paramref name="replacementDatabaseName"/> to <paramref name="liveDatabaseName"/>.
    /// Returns false, with nothing renamed, when someone else (pgAdmin, psql) stays connected.</summary>
    Task<bool> SwapAsync(string liveDatabaseName, string replacementDatabaseName, string previousCopyName, CancellationToken cancellationToken);

    /// <summary>Every database whose name starts with <paramref name="namePrefix"/>.</summary>
    Task<IReadOnlyList<DatabaseListing>> ListAsync(string namePrefix, CancellationToken cancellationToken);

    /// <summary>A connection string to <paramref name="databaseName"/> with the PlatformAdmin credentials.</summary>
    string ConnectionStringFor(string databaseName);
}

/// <param name="OwnedByAppUser">Whether the app's Postgres user owns it, and so can drop it.</param>
public sealed record DatabaseListing(string Name, long SizeBytes, bool OwnedByAppUser);
