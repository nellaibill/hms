using HMS.Modules.Platform.Application.Abstractions;
using HMS.Shared.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace HMS.Api.Configuration;

/// <summary>
/// JWT bearer authentication for the whole host. Reads the same Jwt:Issuer/Audience/
/// SigningKey keys that HMS.Modules.Identity's JwtTokenGenerator uses to issue tokens, so
/// issuing and validating always agree. Registered here (not ModuleRegistration): it's
/// host-level pipeline configuration, like CorsConfiguration/SwaggerConfiguration.
/// </summary>
public static class JwtConfiguration
{
    public static IServiceCollection AddHmsJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Missing 'Jwt:Issuer' configuration value.");
        var audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Missing 'Jwt:Audience' configuration value.");
        var signingKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Missing 'Jwt:SigningKey' configuration value.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // Keeps claim type names exactly as JwtTokenGenerator issued them (e.g.
                // "UserId", "RoleName") — without this, JwtSecurityTokenHandler silently
                // remaps well-known short names (like "sub") to long
                // http://schemas.microsoft.com/... ClaimTypes URIs on the way in.
                options.MapInboundClaims = false;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    // Hospital tokens carry no "exp" (ADR-131: no session time limit), so a
                    // missing expiry must not fail validation. Any token that does carry one
                    // (Platform tokens) is still checked against it. Platform tokens without
                    // one are rejected in OnTokenValidated below.
                    ValidateLifetime = true,
                    RequireExpirationTime = false,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };

                options.Events = new JwtBearerEvents
                {
                    // Server-side revocation (HMS Security Hardening: a leaked or "logged
                    // out" Platform token previously stayed valid until natural JWT expiry).
                    // Scoped to Platform tokens only (the "PlatformUserId" claim — hospital
                    // tokens never carry one) — this revocation system doesn't cover
                    // hospital-user tokens, matching the finding's scope.
                    OnTokenValidated = async context =>
                    {
                        var platformUserId = context.Principal?.FindFirst("PlatformUserId");
                        if (platformUserId is null)
                        {
                            return;
                        }

                        // RequireExpirationTime is off for hospital tokens (ADR-131) — Platform
                        // tokens must still expire.
                        if (context.SecurityToken.ValidTo == DateTime.MinValue)
                        {
                            context.Fail("Token is missing an expiry.");
                            return;
                        }

                        var jti = context.Principal?.FindFirst("jti")?.Value;
                        if (string.IsNullOrEmpty(jti))
                        {
                            context.Fail("Token is missing a jti claim.");
                            return;
                        }

                        var revokedTokenStore = context.HttpContext.RequestServices.GetRequiredService<IRevokedTokenStore>();
                        if (await revokedTokenStore.IsRevokedAsync(jti, context.HttpContext.RequestAborted))
                        {
                            context.Fail("Token has been revoked.");
                        }
                    },
                };
            });

        services.AddAuthorization(options =>
        {
            // Platform Admin and hospital-user tokens share one bearer scheme (same
            // Jwt:Issuer/Audience/SigningKey) but carry different claim shapes — this
            // policy is the seam that keeps them from being used against each other's
            // endpoints. Hospital tokens never carry a "platform" LoginType claim value.
            options.AddPolicy("Platform", policy => policy.RequireClaim("LoginType", "platform"));

            // A stricter subset of "Platform": destructive/high-privilege Platform Portal
            // actions (register a hospital, enable/disable a hospital, trigger a tenant
            // migration) additionally require the PlatformRole=="SuperAdmin" claim
            // (PlatformJwtTokenGenerator) — a SupportUser-role platform token can still view
            // the dashboard but not perform any of those actions. See docs/DecisionLog.md
            // ADR-014.
            options.AddPolicy("PlatformSuperAdmin", policy => policy
                .RequireClaim("LoginType", "platform")
                .RequireClaim("PlatformRole", "SuperAdmin"));

            // Mirrors "Platform" above: only hospital-issued tokens carry a "UserId" claim
            // (JwtTokenGenerator) — Platform tokens carry "PlatformUserId" instead
            // (PlatformJwtTokenGenerator) — so this is exclusive to hospital tokens the same
            // way "Platform" is exclusive to platform tokens.
            var hospitalPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim("UserId")
                .Build();
            options.AddPolicy("Hospital", hospitalPolicy);

            // ADR-150: screens only the hospital's Super Admin may open (Activity Log). A
            // hospital token signed in as Super Admin — the login type the login page allows
            // only for the Super Admin role (Identity's LoginTypes) — whatever permissions a
            // role has been given.
            options.AddPolicy(HospitalPolicies.SuperAdmin, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim("UserId")
                .RequireAssertion(context => string.Equals(
                    context.User.FindFirst("LoginType")?.Value, "superAdmin", StringComparison.OrdinalIgnoreCase)));

            // Secure by default (HMS Security Hardening Phase A): every controller action
            // requires a valid Hospital token unless it explicitly opts out via
            // [AllowAnonymous] or a different policy (e.g. [Authorize(Policy = "Platform")]).
            // DefaultPolicy governs a bare [Authorize] (e.g. DocumentsController,
            // PatientsController, AuthenticationController.Me); FallbackPolicy governs
            // actions with no authorization attribute at all — previously the majority of
            // hospital-facing controllers (Users, Roles, Permissions, Masters, Products, HR,
            // IPD, Calendar, Branding) had none, meaning they accepted anonymous requests.
            options.DefaultPolicy = hospitalPolicy;
            options.FallbackPolicy = hospitalPolicy;
        });

        // HMS Security Hardening Phase B: backs [RequirePermission("...")] — apply it
        // alongside a bare [Authorize] on any hospital action that needs a specific
        // permission, e.g. RolesController.Create. See PermissionAuthorization.cs.
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        // [RequireAnyPermission("a", "b")] — the any-of form (ADR-130).
        services.AddSingleton<IAuthorizationHandler, AnyPermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler, SuperAdminOrPermissionAuthorizationHandler>();

        // Tenant Feature/Module Management: backs [RequireFeature("...")] — apply it
        // alongside a bare [Authorize] on any hospital action belonging to an optional
        // module. Scoped (not Singleton) because it depends on the request-scoped
        // ITenantContext — see FeatureAuthorizationHandler's own doc comment.
        services.AddScoped<IAuthorizationHandler, FeatureAuthorizationHandler>();

        return services;
    }
}
