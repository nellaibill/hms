namespace HMS.Modules.Backups.Contracts;

/// <summary>Every backup the server keeps for the caller's hospital, newest first (ADR-198).
/// <see cref="RetentionDays"/> is how many days of backups are kept before the daily run deletes
/// older ones.</summary>
public record TenantBackupHistoryResponse
{
    public int RetentionDays { get; init; }
    public IReadOnlyList<BackupItemResponse> Backups { get; init; } = [];
}

/// <summary>One kept backup. <see cref="Id"/> names it for its download; <see cref="Kind"/> is
/// "daily" (the 1:00 AM run) or "manual" (a Super Admin's "Back up now"); <see cref="TakenAt"/>
/// is when it started, in India time (+05:30).</summary>
public record BackupItemResponse
{
    public string Id { get; init; } = string.Empty;
    public DateTimeOffset TakenAt { get; init; }
    public string Kind { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
}
