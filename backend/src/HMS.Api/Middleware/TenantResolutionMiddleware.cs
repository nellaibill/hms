using HMS.Modules.Identity.Contracts;
using HMS.Modules.Platform.Application.Abstractions;
using HMS.Modules.Sync.Contracts;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authentication;

namespace HMS.Api.Middleware;

/// <summary>
/// HMS Multi-Tenancy Phase C's single runtime tenant-resolution seam. Runs after
/// UseAuthentication() and before MapControllers() (see Program.cs). Handles two cases:
///
/// 1. Every request carrying a Hospital JWT (identified the same way JwtConfiguration's
///    "Hospital" policy does: a "UserId" claim, which only hospital tokens carry — Platform
///    tokens carry "PlatformUserId" instead) — reads the "TenantId" claim and resolves it.
///
/// 2. The hospital login request itself (POST /api/v1/auth/login), which is unauthenticated
///    by definition — no JWT/TenantId claim can exist yet. The caller identifies its tenant
///    via the X-Hospital-Code header instead. This has to happen here, in middleware, and
///    not inside AuthenticationService/AuthenticationController: ASP.NET Core constructs an
///    MVC controller's entire constructor-injection graph (controller → IAuthenticationService
///    → IUserRepository → IdentityDbContext) *before* any action-method code runs, so by the
///    time a controller method's body could call something like ITenantDirectory, the
///    tenant-aware IdentityDbContext has already been constructed — too late. Resolving
///    here, before _next(context) reaches MapControllers(), guarantees ITenantContext is
///    populated before that constructor graph is ever built. GET /api/v1/auth/sign-in-roles,
///    the login page's "Sign in as" list (ADR-213), is resolved the same way.
///
/// Both branches populate the same request-scoped ITenantContext that every tenant-aware
/// hospital DbContext reads from. Requests that are neither of the above (Platform tokens,
/// other anonymous requests) pass through untouched — existing [Authorize]/
/// [Authorize(Policy=...)] attributes are still what decides whether the request is allowed
/// at all; this middleware only ever narrows an otherwise-permitted request further, never
/// widens access.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private const string TenantInvalidErrorCode = "TENANT.INVALID";
    private const string HospitalCodeHeaderName = "X-Hospital-Code";
    private const string LoginPath = "/api/v1/auth/login";
    private const string SignInRolesPath = "/api/v1/auth/sign-in-roles";

    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext, ITenantDirectory tenantDirectory)
    {
        var user = context.User;
        var isHospitalToken = user.Identity?.IsAuthenticated == true && user.HasClaim(c => c.Type == "UserId");

        if (isHospitalToken)
        {
            var tenantIdClaim = user.FindFirst("TenantId")?.Value;
            if (!Guid.TryParse(tenantIdClaim, out var tenantId))
            {
                // Tokens issued before this phase (or any other token missing the claim)
                // never resolve to a tenant — see Phase C's "existing tokens should not be
                // able to bypass the tenant status check indefinitely" requirement. The
                // caller must log in again to receive a tenant-aware token.
                await WriteRejectionAsync(context, "This token does not carry a valid tenant and can no longer be used. Please log in again.");
                return;
            }

            var tenant = await tenantDirectory.FindByIdAsync(tenantId, context.RequestAborted);
            if (tenant is null || !tenant.IsActive)
            {
                // Re-checked on every request (not cached beyond this one), so disabling a
                // tenant takes effect on that tenant's very next API call even though the
                // JWT itself remains cryptographically valid until it expires.
                await WriteRejectionAsync(context, "This hospital is not available.");
                return;
            }

            tenantContext.SetTenant(tenant.Id, tenant.ConnectionString, tenant.EnabledModules, tenant.EnabledFeatures);
        }
        else if (IsHospitalLoginRequest(context) || IsSignInRolesRequest(context))
        {
            var hospitalCode = context.Request.Headers[HospitalCodeHeaderName].ToString();
            if (string.IsNullOrWhiteSpace(hospitalCode))
            {
                await WriteRejectionAsync(context, $"The '{HospitalCodeHeaderName}' header is required.");
                return;
            }

            var tenant = await tenantDirectory.FindByHospitalCodeAsync(hospitalCode, context.RequestAborted);
            if (tenant is null || !tenant.IsActive)
            {
                // Login: exactly what a wrong username or password says (LoginMessages), so
                // the response never confirms whether the hospital code itself exists. The
                // "Sign in as" list (ADR-213) shows a hospital's roles, so it can't help but
                // tell a real code from a wrong one; it says so plainly instead.
                await WriteRejectionAsync(
                    context,
                    IsSignInRolesRequest(context) ? "This hospital code isn't recognised. Check it and try again." : LoginMessages.InvalidCredentials);
                return;
            }

            tenantContext.SetTenant(tenant.Id, tenant.ConnectionString, tenant.EnabledModules, tenant.EnabledFeatures);
        }
        else if (SyncAuthenticationDefaults.IsSyncAuthorizationHeader(context.Request.Headers.Authorization.ToString()))
        {
            // 3. An Edge server pushing sync data (ADR-133): no user token, an "HmsSync" API key
            // instead. UseAuthentication() only runs the default (JWT) scheme, so the key is
            // checked here, before the controller's tenant-aware DbContexts are constructed. A
            // failed check sets nothing and falls through: the receiver's own [Authorize] then
            // answers 401. The scheme only ever authorizes the sync receiver endpoints.
            var result = await context.AuthenticateAsync(SyncAuthenticationDefaults.Scheme);
            if (result.Succeeded
                && Guid.TryParse(result.Principal.FindFirst(SyncAuthenticationDefaults.TenantIdClaim)?.Value, out var syncTenantId))
            {
                var tenant = await tenantDirectory.FindByIdAsync(syncTenantId, context.RequestAborted);
                if (tenant is null || !tenant.IsActive)
                {
                    await WriteRejectionAsync(context, "This hospital is not available.");
                    return;
                }

                context.User = result.Principal;
                tenantContext.SetTenant(tenant.Id, tenant.ConnectionString, tenant.EnabledModules, tenant.EnabledFeatures);
            }
        }

        await _next(context);
    }

    private static bool IsHospitalLoginRequest(HttpContext context) =>
        HttpMethods.IsPost(context.Request.Method) &&
        context.Request.Path.Equals(LoginPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>The login page's "Sign in as" list (ADR-213) — unauthenticated like login
    /// itself, its hospital named by the same X-Hospital-Code header.</summary>
    private static bool IsSignInRolesRequest(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method) &&
        context.Request.Path.Equals(SignInRolesPath, StringComparison.OrdinalIgnoreCase);

    private static Task WriteRejectionAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";

        var error = new ApiErrorResponse
        {
            ErrorCode = TenantInvalidErrorCode,
            Message = message,
            CorrelationId = context.Items.TryGetValue("X-Correlation-Id", out var id) ? id?.ToString() ?? string.Empty : string.Empty,
            Timestamp = DateTime.UtcNow,
        };

        return context.Response.WriteAsJsonAsync(error);
    }
}
