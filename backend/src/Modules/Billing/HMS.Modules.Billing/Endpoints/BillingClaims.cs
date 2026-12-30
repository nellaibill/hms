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
    /// role named "Admin" — but not as a Super Admin (see <see cref="IsSuperAdmin"/>). Since
    /// ADR-232 it only decides any-day edit and cancel for a session signed in before the billing
    /// permissions were split (<see cref="HasBillingPermission"/>).</summary>
    public static bool IsAdmin(this ClaimsPrincipal user)
        => !user.IsSuperAdmin()
           && (string.Equals(user.FindFirst("LoginType")?.Value, AdminLoginType, StringComparison.OrdinalIgnoreCase)
               || string.Equals(user.FindFirst("RoleName")?.Value?.Trim(), AdminRoleName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// ADR-232: whether the caller's role holds one of Billing's detail permissions
    /// (<see cref="BillingPermissions"/>). A Super Admin always does, even on a hospital not yet
    /// migrated. A session signed in before the split (no PermissionsVersion claim, ADR-131 keeps
    /// it open) gets what it could do then: every service, and today's edit and cancel, with
    /// finance-billing.create; any day's edit and cancel as an Admin (ADR-228); approving
    /// cancellations only as a Super Admin.
    /// </summary>
    public static bool HasBillingPermission(this ClaimsPrincipal user, string permissionKey)
    {
        if (user.IsSuperAdmin() || user.HasPermission(permissionKey))
        {
            return true;
        }

        if (!user.IsLegacyPermissionToken())
        {
            return false;
        }

        return permissionKey switch
        {
            BillingPermissions.EditAnyDay or BillingPermissions.CancelAnyDay => user.IsAdmin(),
            BillingPermissions.ApproveCancellations or BillingPermissions.ApproveDiscounts => false,
            _ => user.HasPermission(BillingPermissions.Create),
        };
    }

    /// <summary>ADR-232: may edit a bill made today (Roles → Billing → Edit Bill).</summary>
    public static bool CanEditBills(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.Edit) || user.CanEditBillsAnyDay();

    /// <summary>ADR-232 (was ADR-223/228's Admin or Super Admin): may edit a bill from any day,
    /// and past a completed scan's lock.</summary>
    public static bool CanEditBillsAnyDay(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.EditAnyDay);

    /// <summary>ADR-232: may cancel (or ask to cancel) a bill made today.</summary>
    public static bool CanCancelBills(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.Cancel) || user.CanCancelBillsAnyDay();

    /// <summary>ADR-232 (was ADR-228's Admin or Super Admin): may cancel a bill from any day, past
    /// a completed scan's lock, at once whatever Billing Approvals says.</summary>
    public static bool CanCancelBillsAnyDay(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.CancelAnyDay);

    /// <summary>ADR-232: may approve or reject others' cancellation requests (was Super Admin only).</summary>
    public static bool CanApproveCancellations(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.ApproveCancellations);

    public static string? GetUsername(this ClaimsPrincipal user) => user.FindFirst("Username")?.Value;

    /// <summary>ConsultantId is the caller's own consultant only for a consultant's login
    /// (GetScopedConsultantId) — a Super Admin or receptionist linked to a consultant record
    /// doesn't decide that consultant's discounts as them.</summary>
    public static BillingActor GetBillingActor(this ClaimsPrincipal user)
        => new(user.GetUserId(), user.GetUsername(), user.IsSuperAdmin(), user.GetScopedConsultantId(), !user.IsSuperAdmin() && user.CanEditBillsAnyDay(), !user.IsSuperAdmin() && user.CanApproveDiscounts());

    /// <summary>ADR-236: decides discounts the way the Super Admin does (Roles → Billing → Approve
    /// discounts): any part of a request, and the role's own discounts apply at once.</summary>
    public static bool CanApproveDiscounts(this ClaimsPrincipal user)
        => user.HasBillingPermission(BillingPermissions.ApproveDiscounts);
}

/// <summary>
/// ADR-232: Billing's permission keys beyond view/create/edit/delete — seeded in Identity's
/// PermissionSeedData, switched per role on the Roles page's Billing section.
/// </summary>
internal static class BillingPermissions
{
    public const string Create = "finance-billing.create";
    public const string Edit = "finance-billing.bill-edit";
    public const string EditAnyDay = "finance-billing.bill-edit-any-day";
    public const string Cancel = "finance-billing.bill-cancel";
    public const string CancelAnyDay = "finance-billing.bill-cancel-any-day";
    public const string ApproveCancellations = "finance-billing.cancel-approve";
    public const string ApproveDiscounts = "finance-billing.discount-approve";

    /// <summary>The permission a counter line of this type needs, or null for a type the counter
    /// doesn't bill (pharmacy, inpatient charges — raised by their own modules).</summary>
    public static string? ForBillingType(BillingType type) => type switch
    {
        BillingType.Consultation => "finance-billing.bill-consultation",
        BillingType.File => "finance-billing.bill-file",
        BillingType.Radiology => "finance-billing.bill-radiology",
        BillingType.Laboratory => "finance-billing.bill-laboratory",
        BillingType.Procedure => "finance-billing.bill-procedure",
        BillingType.Injection => "finance-billing.bill-injection",
        _ => null,
    };

    /// <summary>"Radiology" etc. — the service as the Roles page names it.</summary>
    public static string Describe(BillingType type) => type switch
    {
        BillingType.File => "File",
        _ => type.ToString(),
    };

    /// <summary>The first line type in <paramref name="types"/> the caller may not bill, if any.</summary>
    public static BillingType? FirstNotAllowed(ClaimsPrincipal user, IEnumerable<BillingType> types)
    {
        foreach (var type in types.Distinct())
        {
            if (ForBillingType(type) is { } key && !user.HasBillingPermission(key))
            {
                return type;
            }
        }

        return null;
    }
}
