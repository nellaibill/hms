using HMS.Shared.Kernel;

namespace HMS.Modules.Masters.Contracts;

public record CreateDiagnosticPackageRequest
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    /// <summary>A deliberate bundle-discount price — independent of the sum of the package's
    /// item prices, never auto-computed. See Domain/DiagnosticPackage.cs.</summary>
    public decimal TotalPrice { get; init; }
    /// <summary>The package's own running cost — 0 when not yet costed. See Domain/DiagnosticPackage.cs.</summary>
    public decimal CostPrice { get; init; }
    public bool IsActive { get; init; } = true;
    /// <summary>At least one DiagnosticService id is required — a package with zero tests
    /// isn't a bundle worth creating.</summary>
    public IReadOnlyList<Guid> ServiceIds { get; init; } = [];
    /// <summary>Where it sits in the Price List — lower comes first; null when not placed yet
    /// (ADR-154).</summary>
    public int? SortOrder { get; init; }
    /// <summary>The hospital's fixed part of the package price, 0 to 100 percent; the lab gets the
    /// rest. Null when none is entered (ADR-286).</summary>
    public decimal? HospitalSharePercent { get; init; }
    /// <summary>The outside lab the whole package is sent to; null when our own lab does it
    /// (ADR-286).</summary>
    public Guid? ProviderId { get; init; }
}

public record UpdateDiagnosticPackageRequest
{
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public decimal TotalPrice { get; init; }
    public decimal CostPrice { get; init; }
    public bool IsActive { get; init; } = true;
    /// <summary>Where it sits in the Price List — lower comes first; null when not placed yet
    /// (ADR-154).</summary>
    public int? SortOrder { get; init; }
    /// <summary>The hospital's fixed part of the package price, 0 to 100 percent; the lab gets the
    /// rest. Null when none is entered (ADR-286).</summary>
    public decimal? HospitalSharePercent { get; init; }
    /// <summary>The outside lab the whole package is sent to; null when our own lab does it
    /// (ADR-286).</summary>
    public Guid? ProviderId { get; init; }
}

/// <summary>Adds one test to an existing package ("Add another Test" on the package detail
/// page) — mirrors AddAllergyRequest's one-row-at-a-time shape.</summary>
public record AddDiagnosticPackageItemRequest
{
    public Guid ServiceId { get; init; }
}

public record DiagnosticPackageItemResponse
{
    public Guid Id { get; init; }
    public Guid ServiceId { get; init; }
}

public record DiagnosticPackageResponse
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public decimal TotalPrice { get; init; }
    public decimal CostPrice { get; init; }
    public bool IsActive { get; init; }
    public IReadOnlyList<DiagnosticPackageItemResponse> Items { get; init; } = [];
    public int? SortOrder { get; init; }
    public decimal? HospitalSharePercent { get; init; }
    public Guid? ProviderId { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public class DiagnosticPackageListQuery : PagedRequest
{
    public bool? IsActive { get; set; }
}
