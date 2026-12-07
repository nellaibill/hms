using FluentValidation;
using FluentValidation.Results;
using HMS.Modules.Identity.Application;
using HMS.Modules.Identity.Application.Mapping;
using HMS.Modules.Identity.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Identity.Endpoints;

/// <summary>
/// The Authentication module's HTTP surface — login and a protected diagnostic endpoint
/// (GET /me) that proves the JWT bearer pipeline actually validates issued tokens.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public class AuthenticationController : ControllerBase
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly IValidator<ChangePasswordRequest> _changePasswordValidator;
    private readonly ITenantContext _tenantContext;
    private readonly ILogger<AuthenticationController> _logger;

    public AuthenticationController(
        IAuthenticationService authenticationService,
        IValidator<LoginRequest> loginValidator,
        IValidator<ChangePasswordRequest> changePasswordValidator,
        ITenantContext tenantContext,
        ILogger<AuthenticationController> logger)
    {
        _authenticationService = authenticationService;
        _loginValidator = loginValidator;
        _changePasswordValidator = changePasswordValidator;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    /// <summary>Authenticates a user and issues a JWT.</summary>
    /// <response code="200">Login succeeded; the response contains a bearer token.</response>
    /// <response code="400">The request failed validation.</response>
    /// <response code="401">Login was refused: wrong credentials (IDENTITY.INVALID_LOGIN), a locked
    /// account (IDENTITY.ACCOUNT_LOCKED), a deactivated account (IDENTITY.ACCOUNT_INACTIVE), an
    /// inactive role (IDENTITY.ROLE_INACTIVE) or a "Sign in as" that doesn't match the account's
    /// role (IDENTITY.LOGIN_TYPE_MISMATCH).</response>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingPolicyNames.Login)]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var validation = await _loginValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(BuildValidationError(validation));
        }

        var result = await _authenticationService.LoginAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapFailure(result.ErrorCode!, result.Error!);
        }

        _logger.LogInformation("POST /api/v1/auth/login succeeded for {Username}", request.Username);

        return Ok(new ApiResponse<LoginResponse> { Data = result.Value });
    }

    /// <summary>The login page's "Sign in as" options (ADR-213): the active roles of the hospital
    /// named by the X-Hospital-Code header, which TenantResolutionMiddleware resolves for this
    /// path just as it does for login. Names and descriptions only.</summary>
    /// <response code="200">The hospital's active roles, Super Admin first.</response>
    /// <response code="403">The X-Hospital-Code header is missing, or names no active hospital (TENANT.INVALID).</response>
    [AllowAnonymous]
    [HttpGet("sign-in-roles")]
    public async Task<IActionResult> SignInRoles(CancellationToken cancellationToken)
    {
        var roles = await _authenticationService.GetSignInRolesAsync(cancellationToken);
        return Ok(new ApiResponse<IReadOnlyList<SignInRoleResponse>> { Data = roles });
    }

    /// <summary>Returns the caller's own identity, as read from the validated JWT — proof
    /// the bearer token pipeline is actually enforced end to end. Repeated claim types
    /// (one Permission/Feature claim per grant) come back as one comma-separated value.</summary>
    /// <response code="200">The token was valid.</response>
    /// <response code="401">No token, or the token was missing/invalid/expired.</response>
    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        var claims = User.Claims.ToClaimsDictionary();
        return Ok(new ApiResponse<Dictionary<string, string>> { Data = claims });
    }

    /// <summary>The features the caller's hospital can use right now (ADR-145), read live from
    /// the tenant's platform.tenant_features rows on this very request (TenantResolutionMiddleware)
    /// rather than from the token, so a feature a Platform Admin just switched off disappears from
    /// the app without a re-login. Same "no restrictions means everything" default as login.</summary>
    /// <response code="200">The hospital's current feature keys.</response>
    /// <response code="401">No token, or the token was missing/invalid/expired.</response>
    [Authorize]
    [HttpGet("features")]
    public IActionResult Features()
    {
        var enabledFeatures = _tenantContext.EnabledFeatures;
        var featureKeys = enabledFeatures is null || enabledFeatures.Count == 0
            ? FeatureCatalog.AllWithSubFeatures
            : enabledFeatures;
        return Ok(new ApiResponse<CurrentFeaturesResponse> { Data = new CurrentFeaturesResponse { FeatureKeys = featureKeys } });
    }

    /// <summary>Self-service password change for the caller's own account — proves the
    /// current password, then rotates it and clears MustChangePassword.</summary>
    /// <response code="204">The password was changed.</response>
    /// <response code="400">The request failed validation, or the current password was wrong.</response>
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var validation = await _changePasswordValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return BadRequest(BuildValidationError(validation));
        }

        var result = await _authenticationService.ChangePasswordAsync(User.GetUserId()!.Value, request.CurrentPassword, request.NewPassword, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapFailure(result.ErrorCode!, result.Error!);
        }

        _logger.LogInformation("POST /api/v1/auth/change-password succeeded for user {UserId}", User.GetUserId());

        return NoContent();
    }

    private IActionResult MapFailure(string errorCode, string message)
    {
        var status = errorCode switch
        {
            AuthenticationErrorCodes.InvalidLogin or
                AuthenticationErrorCodes.AccountLocked or
                AuthenticationErrorCodes.AccountInactive or
                AuthenticationErrorCodes.RoleInactive or
                AuthenticationErrorCodes.LoginTypeMismatch => StatusCodes.Status401Unauthorized,
            AuthenticationErrorCodes.InvalidCurrentPassword => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status400BadRequest,
        };

        var error = new ApiErrorResponse
        {
            ErrorCode = errorCode,
            Message = message,
            CorrelationId = HttpContext.GetCorrelationId(),
            Timestamp = DateTime.UtcNow,
        };

        return StatusCode(status, error);
    }

    private ApiErrorResponse BuildValidationError(ValidationResult validation) => new()
    {
        ErrorCode = "VALIDATION.FAILED",
        Message = "One or more validation errors occurred.",
        ValidationErrors = validation.Errors
            .Select(e => new ValidationErrorItem { Field = e.PropertyName, Message = e.ErrorMessage })
            .ToList(),
        CorrelationId = HttpContext.GetCorrelationId(),
        Timestamp = DateTime.UtcNow,
    };
}
