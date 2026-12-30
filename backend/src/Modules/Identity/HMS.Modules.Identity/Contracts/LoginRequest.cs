namespace HMS.Modules.Identity.Contracts;

/// <summary>
/// RoleId is the role chosen under the login page's "Sign in as", which lists the hospital's
/// active roles (GET /api/v1/auth/sign-in-roles, ADR-213). It must be the user's own role.
///
/// LoginType is the older fixed "Sign in as" value (e.g. "doctor", "superAdmin"), still
/// accepted when RoleId is absent so scripts and the mobile app keep working;
/// AuthenticationService maps it to an expected Role name (see LoginTypes.cs).
/// </summary>
/// <summary>
/// HMS Multi-Tenancy Phase C: the hospital (tenant) itself is identified by the
/// X-Hospital-Code request header, not a body field — see
/// HMS.Api.Middleware.TenantResolutionMiddleware's own doc comment for why tenant
/// resolution has to happen in middleware, before this DTO is even bound.
/// </summary>
public record LoginRequest
{
    public Guid? RoleId { get; init; }
    public string LoginType { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}
