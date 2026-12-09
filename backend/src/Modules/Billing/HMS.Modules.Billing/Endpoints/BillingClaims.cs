using System.Security.Claims;
using HMS.Modules.Billing.Contracts;
using HMS.Shared.Infrastructure;

namespace HMS.Modules.Billing.Endpoints;

/// <summary>
/// Reads who the caller is for Billing's approval rules. "Super Admin" is the caller's login
/// type — the login page only lets a user sign in as superAdmin when their role is the Super
/// Admin role (HMS.Modules.Identity's LoginTypes), the same claim InvoiceRevertRequestsController
/// and OpdConsultationsController read.
/// </summary>
internal static class BillingClaims
{
    private const string SuperAdminLoginType = "superAdmin";

    /// <summary>The login type of a role named "Hospital Administrator" (LoginTypes).</summary>
    private const string AdminLoginType = "admin";

    /// <summary>A hospital's own administrator role is often just called "Admin" (LHS's is). That
    /// name matches none of LoginTypes' role names, so its users sign in as "staff"; the RoleName
    /// claim is what says they're the hospital's admin.</summary>
    private const string AdminRoleName = "Admin";

    public static bool IsSuperAdmin(this ClaimsPrincipal user)
        => string.Equals(user.FindFirst("LoginType")?.Value, SuperAdminLoginType, StringComparison.OrdinalIgnoreCase);

    /// <summary>ADR-228: signed in as the hospital's administrator — the "admin" login type, or a
    /// role named "Admin" — but not as a Super Admin (see <see cref="IsSuperAdmin"/>).</summary>
    public static bool IsAdmin(this ClaimsPrincipal user)
        => !user.IsSuperAdmin()
           && (string.Equals(user.FindFirst("LoginType")?.Value, AdminLoginType, StringComparison.OrdinalIgnoreCase)
               || string.Equals(user.FindFirst("RoleName")?.Value?.Trim(), AdminRoleName, StringComparison.OrdinalIgnoreCase));

    /// <summary>ADR-228: an Admin or a Super Admin — who can edit and cancel a bill from any day,
    /// whatever a completed scan says, and cancel it without asking for approval.</summary>
    public static bool IsAdminOrSuperAdmin(this ClaimsPrincipal user) => user.IsSuperAdmin() || user.IsAdmin();

    public static string? GetUsername(this ClaimsPrincipal user) => user.FindFirst("Username")?.Value;

    /// <summary>ConsultantId is the caller's own consultant only for a consultant's login
    /// (GetScopedConsultantId) — a Super Admin or receptionist linked to a consultant record
    /// doesn't decide that consultant's discounts as them.</summary>
    public static BillingActor GetBillingActor(this ClaimsPrincipal user)
        => new(user.GetUserId(), user.GetUsername(), user.IsSuperAdmin(), user.GetScopedConsultantId(), user.IsAdmin());
}
