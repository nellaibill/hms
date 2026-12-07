namespace HMS.Modules.Identity.Contracts;

/// <summary>
/// One option in the login page's "Sign in as" list (ADR-213) — an active role of the hospital
/// named by the X-Hospital-Code header. Only what the list shows; never permissions.
/// </summary>
public record SignInRoleResponse
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
}
