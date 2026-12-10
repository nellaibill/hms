using HMS.Modules.Identity.Application.Abstractions;
using HMS.Modules.Identity.Contracts;
using HMS.Shared.Infrastructure;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Identity.Application;

/// <summary>
/// Orchestrates the Login use case. Rules 1 and 3 (unknown user, wrong password) share one
/// <see cref="AuthenticationErrorCodes.InvalidLogin"/> failure, so the API never confirms which
/// usernames exist. Rule 2 (locked out) says so and for how long. Rules 4 to 6 run only after
/// the password is proven correct, so they name the exact problem (deactivated account,
/// inactive role, wrong "Sign in as"). See ADR-099 and ADR-213. Soft-deleted users need no special handling:
/// IUserRepository.GetByUsernameAsync already excludes them via User's EF global query filter,
/// so they naturally fail rule 1 exactly like a username that never existed.
///
/// HMS Multi-Tenancy Phase C: by the time this runs, <see cref="ITenantContext"/> has
/// already been resolved and populated by HMS.Api's TenantResolutionMiddleware (from the
/// X-Hospital-Code header on this same login request — see that middleware's own doc
/// comment for why tenant resolution can't happen here, inside this service, instead).
/// IUserRepository/IdentityDbContext are already tenant-aware by the time this method's
/// first line runs.
/// </summary>
internal class AuthenticationService : IAuthenticationService
{
    /// <summary>Brute-force throttling thresholds (HMS Security Hardening: login had no
    /// account lockout at all). Not user-configurable — a single deployment target, no
    /// evidence yet of needing per-environment tuning. LoginMessages.InvalidCredentials
    /// states them to the user, so they live there.</summary>
    private const int MaxFailedLoginAttempts = LoginMessages.MaxFailedAttempts;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(LoginMessages.LockoutMinutes);

    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly ITenantContext _tenantContext;
    private readonly ILogger<AuthenticationService> _logger;

    public AuthenticationService(
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        ITenantContext tenantContext,
        ILogger<AuthenticationService> logger)
    {
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _tenantContext = tenantContext;
        _logger = logger;
    }

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        if (!_tenantContext.IsResolved)
        {
            // Should be unreachable in production — TenantResolutionMiddleware always
            // resolves the tenant before this action runs (see its own doc comment). A
            // hard failure here, not a generic login rejection, since it means the request
            // reached this method through some path other than that middleware.
            throw new InvalidOperationException("LoginAsync was called without a tenant having been resolved for this request.");
        }

        // Rule 1: user exists.
        var user = await _userRepository.GetByUsernameAsync(request.Username, cancellationToken);
        if (user is null)
        {
            _logger.LogInformation("Login failed for {Username}: user not found", request.Username);
            return Fail();
        }

        // Rule 2 (brute-force throttling): a prior run of wrong-password attempts already
        // locked this account out. Rejected before even touching the password hasher — a
        // locked-out account gains nothing from an accurate password.
        var now = DateTime.UtcNow;
        if (user.IsLockedOut(now))
        {
            _logger.LogWarning("Login failed for {Username}: account is locked out until {LockedOutUntil}", request.Username, user.LockedOutUntil);
            return Locked(user.LockedOutUntil!.Value - now);
        }

        // Rule 3: password matches. A user created before a password was ever set has a
        // null PasswordHash, which fails here rather than reaching the hasher.
        if (user.PasswordHash is null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            user.RecordFailedLogin(now, MaxFailedLoginAttempts, LockoutDuration);
            await _userRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Login failed for {Username}: wrong password ({FailedAttempts}/{MaxAttempts} failed attempts)",
                request.Username,
                user.FailedLoginAttempts,
                MaxFailedLoginAttempts);
            // The attempt that trips the lockout says so, rather than leaving the user to find
            // out on their next try.
            return user.IsLockedOut(now) ? Locked(LockoutDuration) : Fail();
        }

        // Rules 4 to 6 run only after a correct password, so their messages can be exact.

        // Rule 4: account is active.
        if (!user.IsActive)
        {
            _logger.LogInformation("Login failed for {Username}: inactive account", request.Username);
            return Result<LoginResponse>.Failure(
                AuthenticationErrorCodes.AccountInactive,
                "This account has been deactivated. Ask your hospital administrator to reactivate it.");
        }

        var role = await _roleRepository.GetByIdAsync(user.RoleId, cancellationToken);

        // Rule 5 (ADR-213): the account's role is active. Checked before rule 6 because
        // "Sign in as" lists active roles only — telling this user to choose their own role
        // there would send them looking for an option that isn't shown.
        if (role is not null && !role.IsActive)
        {
            _logger.LogInformation("Login failed for {Username}: role {RoleName} is inactive", request.Username, role.Name);
            return Result<LoginResponse>.Failure(
                AuthenticationErrorCodes.RoleInactive,
                $"This account's role, {role.Name}, is inactive. Ask your hospital administrator to make the role active or give the account another role.");
        }

        // Rule 6: "Sign in as" matches the user's assigned role — the chosen role itself
        // (RoleId, ADR-213), or for older callers the fixed LoginType's expected role name.
        string loginType;
        if (request.RoleId is { } selectedRoleId)
        {
            if (role is null || role.Id != selectedRoleId)
            {
                _logger.LogInformation("Login failed for {Username}: chosen role does not match assigned role", request.Username);
                var selectedRole = await _roleRepository.GetByIdAsync(selectedRoleId, cancellationToken);
                return Result<LoginResponse>.Failure(AuthenticationErrorCodes.LoginTypeMismatch, RoleMismatchMessage(selectedRole?.Name, role?.Name));
            }

            loginType = LoginTypes.ForRoleName(role.Name);
        }
        else
        {
            if (role is null || !LoginTypes.RoleMatches(request.LoginType, role.Name))
            {
                _logger.LogInformation("Login failed for {Username}: login type does not match assigned role", request.Username);
                return Result<LoginResponse>.Failure(AuthenticationErrorCodes.LoginTypeMismatch, LoginTypeMismatchMessage(request.LoginType, role?.Name));
            }

            loginType = request.LoginType;
        }

        user.RecordLogin(now);
        await _userRepository.SaveChangesAsync(cancellationToken);

        // A Platform Admin can restrict which business-domain modules this hospital has
        // access to at all (Tenant.EnabledModules) — independent of this user's own role.
        // Stripping the disabled modules' permissions out of the JWT here, rather than
        // adding a new enforcement mechanism, means [RequirePermission] rejects them through
        // the exact same pipeline it already uses for a role that lacks the permission.
        // Empty/unset means unrestricted (every existing tenant, provisioned before this
        // feature, has every module in EnabledModules by default — see Tenant.Create).
        var enabledModules = _tenantContext.EnabledModules;
        var permissionKeys = role.RolePermissions
            .Where(rp => rp.Permission.IsActive && !rp.Permission.IsDeleted)
            .Where(rp => enabledModules is null || enabledModules.Count == 0 || enabledModules.Contains(rp.Permission.Module))
            .Select(rp => rp.Permission.Key)
            .ToList();

        // Tenant Feature/Module Management: FeatureCatalog keys enabled for this tenant, for
        // the JWT's UI-only "Feature" claim (see JwtTokenGenerator's own doc comment). Empty/
        // unset means every feature (same "unrestricted by default" convention EnabledModules
        // above already uses) — covers tenants provisioned before platform.tenant_features
        // existed.
        // Includes the sub-features the tenant can use (ADR-145), e.g. "hr.leave-requests".
        var enabledFeatures = _tenantContext.EnabledFeatures;
        var featureKeys = enabledFeatures is null || enabledFeatures.Count == 0
            ? FeatureCatalog.AllWithSubFeatures
            : enabledFeatures;

        var token = _jwtTokenGenerator.GenerateToken(
            user.Id, user.Username, role.Id, role.Name, loginType, permissionKeys, _tenantContext.TenantId!.Value, featureKeys, user.ConsultantId);

        _logger.LogInformation("User {UserId} logged in", user.Id);

        return Result<LoginResponse>.Success(new LoginResponse
        {
            Token = token,
            User = new LoginUserResponse
            {
                Id = user.Id,
                Username = user.Username,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                RoleId = role.Id,
                RoleName = role.Name,
                ConsultantId = user.ConsultantId,
                LoginType = loginType,
                ProfilePhotoUrl = user.ProfilePhotoUrl,
                PermissionKeys = permissionKeys,
                FeatureKeys = featureKeys.ToList(),
                HiddenMenus = role.HiddenMenus.ToList(),
                PermissionsVersion = PermissionClaims.CurrentVersion,
                MustChangePassword = user.MustChangePassword,
            },
        });

        static Result<LoginResponse> Fail() =>
            Result<LoginResponse>.Failure(AuthenticationErrorCodes.InvalidLogin, LoginMessages.InvalidCredentials);
    }

    /// <summary>Minutes rather than a clock time: the server's clock and time zone aren't the
    /// user's, and "try again in 12 minutes" reads the same everywhere.</summary>
    private static Result<LoginResponse> Locked(TimeSpan remaining)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        return Result<LoginResponse>.Failure(
            AuthenticationErrorCodes.AccountLocked,
            $"This account is locked after {MaxFailedLoginAttempts} wrong password attempts. Try again in {minutes} minute{(minutes == 1 ? "" : "s")}, " +
            "or ask your hospital administrator to reset the password.");
    }

    /// <summary>ADR-213: "Sign in as" lists the hospital's active roles by name, so the role
    /// names here are the exact words the user sees on screen.</summary>
    private static string RoleMismatchMessage(string? selectedRoleName, string? roleName)
    {
        var selected = selectedRoleName ?? "the role chosen";
        return roleName is null
            ? $"This account can't sign in as {selected}, and it has no role. Ask your hospital administrator to check its role."
            : $"This account can't sign in as {selected}. Choose \"{roleName}\" under \"Sign in as\" and try again.";
    }

    public async Task<IReadOnlyList<SignInRoleResponse>> GetSignInRolesAsync(CancellationToken cancellationToken)
    {
        var roles = await _roleRepository.GetActiveForSignInAsync(cancellationToken);
        return roles
            .Select(role => new SignInRoleResponse { Id = role.Id, Name = role.Name, Description = role.Description })
            .ToList();
    }

    /// <summary>Names the "Sign in as" option that would work, for callers still sending the
    /// fixed LoginType. LoginTypes' role names are the old dropdown's own labels.</summary>
    private static string LoginTypeMismatchMessage(string selectedLoginType, string? roleName)
    {
        var selected = LoginTypes.RoleNameByLoginType.TryGetValue(selectedLoginType, out var selectedLabel) ? selectedLabel : selectedLoginType;
        var matching = roleName is null
            ? null
            : LoginTypes.RoleNameByLoginType.Values.FirstOrDefault(label => string.Equals(label, roleName, StringComparison.OrdinalIgnoreCase));

        return matching is null
            ? $"This account can't sign in as {selected}, and its role doesn't match any \"Sign in as\" option. Ask your hospital administrator to check its role."
            : $"This account can't sign in as {selected}. Choose \"{matching}\" under \"Sign in as\" and try again.";
    }

    /// <summary>
    /// Rule 1: the user exists and already has a PasswordHash to check against — same
    /// generic-failure posture as LoginAsync would apply, except revealing "wrong current
    /// password" here carries no enumeration risk (the caller already proved who they are
    /// via a valid bearer token before reaching this method).
    /// </summary>
    public async Task<Result> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.PasswordHash is null || !_passwordHasher.VerifyPassword(currentPassword, user.PasswordHash))
        {
            _logger.LogInformation("Change-password failed for user {UserId}: current password did not match", userId);
            return Result.Failure(AuthenticationErrorCodes.InvalidCurrentPassword, "Current password is incorrect.");
        }

        user.ChangeOwnPassword(_passwordHasher.HashPassword(newPassword));
        await _userRepository.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} changed their own password", userId);

        return Result.Success();
    }
}
