using System.Security.Claims;
using HMS.Shared.Infrastructure;

namespace HMS.Modules.IPD.Endpoints;

/// <summary>
/// Who may change a recorded advance (ADR-290): whoever may edit a bill, by the same switches on
/// the Roles page (Billing → Edit Bill, today's or any day's — ADR-232), on top of the right to
/// record one. A Super Admin always may, as Billing reads it (BillingClaims).
/// </summary>
internal static class AdvanceClaims
{
    private const string Record = "finance-billing.create";
    private const string EditBill = "finance-billing.bill-edit";
    private const string EditBillAnyDay = "finance-billing.bill-edit-any-day";

    public static bool CanEditAdvances(this ClaimsPrincipal user)
        => user.HasPermission(Record) && (user.HasPermission(EditBill) || user.CanEditAdvancesAnyDay());

    public static bool CanEditAdvancesAnyDay(this ClaimsPrincipal user)
        => user.HasPermission(EditBillAnyDay)
           || string.Equals(user.FindFirst("LoginType")?.Value, "superAdmin", StringComparison.OrdinalIgnoreCase);
}
