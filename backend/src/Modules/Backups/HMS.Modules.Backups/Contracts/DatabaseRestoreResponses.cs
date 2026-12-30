namespace HMS.Modules.Backups.Contracts;

/// <summary>The outcome of Platform Admin → Restore (ADR-227). The backup is in place once
/// this comes back; <see cref="MigrationSucceeded"/> says whether the restored database was
/// then brought up to this version's tables, as the hospital row's Migrate button does.</summary>
public record DatabaseRestoreResponse
{
    public Guid TenantId { get; init; }
    public string HospitalCode { get; init; } = string.Empty;
    public string DatabaseName { get; init; } = string.Empty;

    /// <summary>Where the data the restore replaced is kept, e.g. "hms_lhs_old_20261209_1530".</summary>
    public string PreviousCopyName { get; init; } = string.Empty;
    public DateTime RestoredAt { get; init; }
    public bool MigrationSucceeded { get; init; }
    public string? MigrationError { get; init; }
}

/// <summary>One kept copy of a hospital's replaced data, listed under Previous copies.</summary>
public record PreviousDatabaseCopyResponse
{
    public string Name { get; init; } = string.Empty;
    public Guid TenantId { get; init; }
    public string HospitalCode { get; init; } = string.Empty;
    public long SizeBytes { get; init; }

    /// <summary>When the copy was made (UTC), read from its name.</summary>
    public DateTime CopiedAt { get; init; }

    /// <summary>False when another Postgres user (e.g. postgres) owns it, so the app can't drop it.</summary>
    public bool CanDelete { get; init; }
}
