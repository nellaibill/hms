using System.Security.Claims;

namespace HMS.Modules.DischargeSummary.Endpoints;

/// <summary>Reads who the caller is for the discharge summary's edit rule (ADR-285).</summary>
internal static class DischargeSummaryClaims
{
    /// <summary>
    /// Signed in as the hospital's Super Admin or Admin. The two login types cover roles named
    /// "Super Admin" and "Hospital Administrator" (HMS.Modules.Identity's LoginTypes); a role just
    /// called "Admin", as at LHS, signs in as "staff" and is known by its name only — the same
    /// reading Billing makes (BillingClaims.IsAdmin, ADR-228).
    /// </summary>
    public static bool IsAdminOrSuperAdmin(this ClaimsPrincipal user)
        => user.FindFirst("LoginType")?.Value?.ToLowerInvariant() is "superadmin" or "admin"
           || string.Equals(user.FindFirst("RoleName")?.Value?.Trim(), "Admin", StringComparison.OrdinalIgnoreCase);
}
