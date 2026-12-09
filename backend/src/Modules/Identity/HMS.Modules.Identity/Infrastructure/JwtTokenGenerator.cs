using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using HMS.Modules.Identity.Application.Abstractions;
using HMS.Shared.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace HMS.Modules.Identity.Infrastructure;

/// <summary>
/// Issues signed (HMAC-SHA256) JWTs. Reads Jwt:Issuer/Audience/SigningKey directly from
/// IConfiguration in the constructor, matching how IdentityModule already reads
/// ConnectionStrings:Default — no IOptions&lt;T&gt; wrapper, since nothing else in this
/// codebase uses that pattern yet. HMS.Api's JwtConfiguration reads the same keys to
/// configure bearer-token validation, so issuing and validating always agree.
/// <para>
/// Hospital tokens carry no expiry (ADR-131): a session lasts until the user signs out or
/// closes the tab, never a fixed time after sign-in. Jwt:ExpiresInMinutes now only applies
/// to Platform Admin tokens (PlatformJwtTokenGenerator).
/// </para>
/// </summary>
internal sealed class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly string _issuer;
    private readonly string _audience;
    private readonly SigningCredentials _signingCredentials;

    public JwtTokenGenerator(IConfiguration configuration)
    {
        _issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Missing 'Jwt:Issuer' configuration value.");
        _audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Missing 'Jwt:Audience' configuration value.");
        var signingKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Missing 'Jwt:SigningKey' configuration value.");

        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            SecurityAlgorithms.HmacSha256);
    }

    public string GenerateToken(
        Guid userId,
        string username,
        Guid roleId,
        string roleName,
        string loginType,
        IEnumerable<string> permissionKeys,
        Guid tenantId,
        IEnumerable<string> featureKeys,
        Guid? consultantId = null)
    {
        // Literal claim type names (UserId/Username/RoleId/RoleName/LoginType/TenantId),
        // not the long http://schemas.microsoft.com/... URIs JwtSecurityTokenHandler's
        // default inbound claim map would otherwise remap well-known types to — HMS.Api's
        // JwtConfiguration disables that mapping so these names survive validation intact.
        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", username),
            new("RoleId", roleId.ToString()),
            new("RoleName", roleName),
            new("LoginType", loginType),
            // HMS Multi-Tenancy Phase C: read by HMS.Api's TenantResolutionMiddleware on
            // every subsequent request to resolve which physical database this caller's
            // hospital modules must use — never a connection string or any other
            // infrastructure secret, just the tenant's identity (platform.tenants.Id).
            new("TenantId", tenantId.ToString()),
        };

        // Optional — only present when this user is linked to a Masters.Consultant record
        // (Identity.User.ConsultantId). ClaimsPrincipalExtensions.GetScopedConsultantId()
        // combines this with RoleName to decide whether a caller's clinical-data queries
        // (OPD, Investigations, Procedures, Admissions) get forced to their own consultant.
        if (consultantId.HasValue)
        {
            claims.Add(new Claim("ConsultantId", consultantId.Value.ToString()));
        }

        // One "Permission" claim per key — checked by
        // HMS.Shared.Infrastructure.PermissionAuthorizationHandler (HMS Security Hardening
        // Phase B) against [RequirePermission("...")] on protected actions.
        claims.AddRange(permissionKeys.Select(key => new Claim("Permission", key)));

        // ADR-232: which permission catalog these keys come from. A token without it was issued
        // before the billing permissions were split, and Billing reads it the old way.
        claims.Add(new Claim(PermissionClaims.VersionClaimType, PermissionClaims.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // One "Feature" claim per key — Tenant Feature/Module Management. UI/nav-gating
        // convenience only: FeatureAuthorizationHandler deliberately does NOT read this
        // claim for backend enforcement (a claim is a login-time snapshot; it checks live
        // tenant state instead so a disabled feature takes effect immediately, not after
        // this token expires — see FeatureAuthorizationHandler's own doc comment).
        claims.AddRange(featureKeys.Select(key => new Claim("Feature", key)));

        // No `expires` (so no "exp" claim) — ADR-131. JwtConfiguration sets
        // RequireExpirationTime = false so validation accepts it.
        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            signingCredentials: _signingCredentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
