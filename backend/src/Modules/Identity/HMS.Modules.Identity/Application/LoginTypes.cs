namespace HMS.Modules.Identity.Application;

/// <summary>
/// The stable login types the rest of the backend authorizes on (the JWT's "LoginType" claim —
/// Billing, Documents, OPD, Radiology and Settings check for "superAdmin", "receptionist" and
/// so on). Each maps to the Role display name a Super Admin is expected to create for it,
/// compared case-insensitively against Role.Name.
///
/// ADR-213: the login page's "Sign in as" now lists the hospital's own active roles and sends
/// the chosen role's id; the login type is then worked out from the role's name with
/// <see cref="ForRoleName"/>. A role with no entry here (e.g. "OP Staff") signs in as
/// <see cref="Staff"/>, which no endpoint grants anything extra to — that user gets exactly
/// what their role's permissions allow. The older loginType request field still works.
/// </summary>
internal static class LoginTypes
{
    /// <summary>The login type for a role that matches none of <see cref="RoleNameByLoginType"/>.
    /// Never accepted as a request's LoginType (<see cref="IsKnown"/> is false for it).</summary>
    public const string Staff = "staff";

    public static readonly IReadOnlyDictionary<string, string> RoleNameByLoginType =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["superAdmin"] = "Super Admin",
            ["admin"] = "Hospital Administrator",
            ["receptionist"] = "Receptionist",
            ["doctor"] = "Doctor / Consultant",
            ["nurse"] = "Nurse",
            ["labTechnician"] = "Lab Technician",
            ["radiologist"] = "Radiologist",
            ["pharmacist"] = "Pharmacist",
            ["hr"] = "HR Officer",
            ["accounts"] = "Accounts Officer",
        };

    public static bool IsKnown(string? loginType) =>
        !string.IsNullOrWhiteSpace(loginType) && RoleNameByLoginType.ContainsKey(loginType);

    public static bool RoleMatches(string loginType, string roleName) =>
        RoleNameByLoginType.TryGetValue(loginType, out var expectedRoleName) &&
        string.Equals(expectedRoleName, roleName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The login type a user of this role signs in with — the matching key above, or
    /// <see cref="Staff"/> when the role's name matches none of them.</summary>
    public static string ForRoleName(string roleName) =>
        RoleNameByLoginType.FirstOrDefault(entry => string.Equals(entry.Value, roleName.Trim(), StringComparison.OrdinalIgnoreCase)).Key
        ?? Staff;
}
