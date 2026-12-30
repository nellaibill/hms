using FluentAssertions;
using HMS.Modules.Identity.Application;
using HMS.Modules.Identity.Application.Abstractions;
using HMS.Modules.Identity.Contracts;
using HMS.Modules.Identity.Domain;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Identity.Application;

public class AuthenticationServiceTests
{
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly IRoleRepository _roleRepository = Substitute.For<IRoleRepository>();
    private readonly IPasswordHasher _passwordHasher = Substitute.For<IPasswordHasher>();
    private readonly IJwtTokenGenerator _jwtTokenGenerator = Substitute.For<IJwtTokenGenerator>();
    private readonly ITenantContext _tenantContext = new TenantContext();
    private readonly AuthenticationService _sut;
    private readonly Guid _tenantId = Guid.NewGuid();

    public AuthenticationServiceTests()
    {
        // Mirrors what HMS.Api's TenantResolutionMiddleware already did before this
        // service's LoginAsync is ever called in production — see that middleware's own
        // doc comment for why tenant resolution can't happen inside AuthenticationService
        // itself.
        _tenantContext.SetTenant(_tenantId, "Host=localhost;Database=hms_legacy");

        _sut = new AuthenticationService(
            _userRepository, _roleRepository, _passwordHasher, _jwtTokenGenerator, _tenantContext, NullLogger<AuthenticationService>.Instance);
    }

    // A single user + role + password, wired to pass every rule, so each failure test only
    // needs to break the one condition it's testing.
    private (User User, Role Role) SeedActiveUserWithMatchingRole(string loginType = "doctor", string roleName = "Doctor / Consultant")
    {
        var role = Role.Create(roleName, null, false, 0, null);
        var user = User.Create("dr.ada", "Ada", "Lovelace", "ada@example.com", null, role.Id, null);
        user.SetPasswordHash("stored-hash", null);

        _userRepository.GetByUsernameAsync("dr.ada", Arg.Any<CancellationToken>()).Returns(user);
        _roleRepository.GetByIdAsync(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        _passwordHasher.VerifyPassword("correct-password", "stored-hash").Returns(true);
        _jwtTokenGenerator
            .GenerateToken(user.Id, user.Username, role.Id, role.Name, loginType, Arg.Any<IEnumerable<string>>(), _tenantId, Arg.Any<IEnumerable<string>>(), Arg.Any<Guid?>())
            .Returns("a.jwt.token");

        return (user, role);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ReturnsTokenAndUser()
    {
        var (user, role) = SeedActiveUserWithMatchingRole();
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Token.Should().Be("a.jwt.token");
        result.Value.User.Id.Should().Be(user.Id);
        result.Value.User.RoleName.Should().Be(role.Name);
        result.Value.User.LoginType.Should().Be("doctor");
        // SeedActiveUserWithMatchingRole sets the stored hash via SetPasswordHash — same
        // "someone else chose this password" path a real admin-created user goes through.
        result.Value.User.MustChangePassword.Should().BeTrue();
        user.LastLoginAt.Should().NotBeNull();
        await _userRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ReturnsTheRolesHiddenMenus()
    {
        var (_, role) = SeedActiveUserWithMatchingRole();
        role.SetHiddenMenus(["/clinical/ipd", "/diagnostics/lab"]);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.User.HiddenMenus.Should().Equal("/clinical/ipd", "/diagnostics/lab");
    }

    [Fact]
    public async Task LoginAsync_WhenUsernameNotFound_ReturnsGenericInvalidLoginFailure()
    {
        _userRepository.GetByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((User?)null);
        var request = new LoginRequest { LoginType = "doctor", Username = "nobody", Password = "whatever" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
        result.Error.Should().Be(LoginMessages.InvalidCredentials);
    }

    [Fact]
    public async Task LoginAsync_WithWrongPassword_ReturnsGenericInvalidLoginFailure()
    {
        SeedActiveUserWithMatchingRole();
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
    }

    [Fact]
    public async Task LoginAsync_WhenUserHasNoPasswordSetYet_ReturnsGenericInvalidLoginFailure()
    {
        var role = Role.Create("Doctor / Consultant", null, false, 0, null);
        var user = User.Create("dr.ada", "Ada", "Lovelace", "ada@example.com", null, role.Id, null);
        _userRepository.GetByUsernameAsync("dr.ada", Arg.Any<CancellationToken>()).Returns(user);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "anything" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsInactive_SaysTheAccountIsDeactivated()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.Deactivate(null);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.AccountInactive);
        result.Error.Should().Contain("deactivated");
    }

    [Fact]
    public async Task LoginAsync_WhenUserIsInactiveAndThePasswordIsWrong_StaysGeneric()
    {
        // Deactivation is only revealed to someone who knows the password.
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.Deactivate(null);
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
    }

    [Fact]
    public async Task LoginAsync_WhenLoginTypeDoesNotMatchAssignedRole_NamesTheSignInAsOptionToChoose()
    {
        // Seeded role is "Doctor / Consultant", but the caller selects "nurse".
        SeedActiveUserWithMatchingRole();
        var request = new LoginRequest { LoginType = "nurse", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.LoginTypeMismatch);
        result.Error.Should().Be("This account can't sign in as Nurse. Choose \"Doctor / Consultant\" under \"Sign in as\" and try again.");
        await _userRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WhenTheRoleMatchesNoSignInAsOption_SaysToAskTheAdministrator()
    {
        SeedActiveUserWithMatchingRole(roleName: "Ward Clerk");
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.LoginTypeMismatch);
        result.Error.Should().Contain("Ask your hospital administrator to check its role");
    }

    // ADR-213: "Sign in as" lists the hospital's active roles and sends the chosen role's id.

    [Fact]
    public async Task LoginAsync_WithTheUsersOwnRoleId_SignsInWithTheRolesLoginType()
    {
        var (user, role) = SeedActiveUserWithMatchingRole();
        var request = new LoginRequest { RoleId = role.Id, Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Token.Should().Be("a.jwt.token");
        result.Value.User.Id.Should().Be(user.Id);
        result.Value.User.LoginType.Should().Be("doctor");
    }

    [Fact]
    public async Task LoginAsync_WithTheSuperAdminRoleId_SignsInAsSuperAdmin()
    {
        var (_, role) = SeedActiveUserWithMatchingRole(loginType: "superAdmin", roleName: "Super Admin");
        var request = new LoginRequest { RoleId = role.Id, Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.User.LoginType.Should().Be("superAdmin");
    }

    [Fact]
    public async Task LoginAsync_WithARoleIdForAHospitalsOwnRole_SignsInAsStaff()
    {
        // "OP Staff" matches none of the fixed login types, so it couldn't sign in at all before.
        var (_, role) = SeedActiveUserWithMatchingRole(loginType: "staff", roleName: "OP Staff");
        var request = new LoginRequest { RoleId = role.Id, Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.User.LoginType.Should().Be(LoginTypes.Staff);
        result.Value.User.RoleName.Should().Be("OP Staff");
    }

    [Fact]
    public async Task LoginAsync_WithAnotherRolesId_NamesTheRoleToChoose()
    {
        SeedActiveUserWithMatchingRole();
        var receptionist = Role.Create("Receptionist", null, false, 0, null);
        _roleRepository.GetByIdAsync(receptionist.Id, Arg.Any<CancellationToken>()).Returns(receptionist);
        var request = new LoginRequest { RoleId = receptionist.Id, Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.LoginTypeMismatch);
        result.Error.Should().Be("This account can't sign in as Receptionist. Choose \"Doctor / Consultant\" under \"Sign in as\" and try again.");
        await _userRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WithARoleIdThatNoLongerExists_StillNamesTheRoleToChoose()
    {
        SeedActiveUserWithMatchingRole();
        var request = new LoginRequest { RoleId = Guid.NewGuid(), Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.LoginTypeMismatch);
        result.Error.Should().Be("This account can't sign in as the role chosen. Choose \"Doctor / Consultant\" under \"Sign in as\" and try again.");
    }

    [Fact]
    public async Task LoginAsync_WhenTheUsersRoleIsInactive_SaysSo()
    {
        var (_, role) = SeedActiveUserWithMatchingRole();
        role.Deactivate(null);
        var request = new LoginRequest { RoleId = role.Id, Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.RoleInactive);
        result.Error.Should().Be("This account's role, Doctor / Consultant, is inactive. Ask your hospital administrator to make the role active or give the account another role.");
        await _userRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WhenTheUsersRoleIsInactive_SaysSoForTheOlderLoginTypeToo()
    {
        var (_, role) = SeedActiveUserWithMatchingRole();
        role.Deactivate(null);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.RoleInactive);
    }

    [Fact]
    public async Task LoginAsync_WhenTheRoleIsInactiveAndThePasswordIsWrong_StaysGeneric()
    {
        var (_, role) = SeedActiveUserWithMatchingRole();
        role.Deactivate(null);
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { RoleId = role.Id, Username = "dr.ada", Password = "wrong-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
    }

    [Fact]
    public async Task GetSignInRolesAsync_ListsTheActiveRolesNamesAndDescriptionsInTheRepositorysOrder()
    {
        var superAdmin = Role.Create("Super Admin", "Full system access", true, 0, null);
        var opStaff = Role.Create("OP Staff", "Out-Patient Sisters", false, 0, null);
        _roleRepository.GetActiveForSignInAsync(Arg.Any<CancellationToken>()).Returns([superAdmin, opStaff]);

        var roles = await _sut.GetSignInRolesAsync(CancellationToken.None);

        roles.Should().BeEquivalentTo(
            [
                new SignInRoleResponse { Id = superAdmin.Id, Name = "Super Admin", Description = "Full system access" },
                new SignInRoleResponse { Id = opStaff.Id, Name = "OP Staff", Description = "Out-Patient Sisters" },
            ],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task LoginAsync_DoesNotCallSaveChanges_WhenAnyRuleFails()
    {
        _userRepository.GetByUsernameAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((User?)null);
        var request = new LoginRequest { LoginType = "doctor", Username = "nobody", Password = "whatever" };

        await _sut.LoginAsync(request, CancellationToken.None);

        await _userRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_WithWrongPassword_IncrementsFailedLoginAttempts()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        await _sut.LoginAsync(request, CancellationToken.None);

        user.FailedLoginAttempts.Should().Be(1);
        user.IsLockedOut(DateTime.UtcNow).Should().BeFalse();
        await _userRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_AfterFiveWrongPasswordAttempts_LocksTheAccountOut()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        for (var i = 0; i < 5; i++)
        {
            await _sut.LoginAsync(request, CancellationToken.None);
        }

        user.FailedLoginAttempts.Should().Be(5);
        user.IsLockedOut(DateTime.UtcNow).Should().BeTrue();
    }

    [Fact]
    public async Task LoginAsync_WrongPasswordsBeforeTheFifth_GetTheGenericMessageStatingTheLockoutRule()
    {
        SeedActiveUserWithMatchingRole();
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        for (var i = 0; i < 4; i++)
        {
            var result = await _sut.LoginAsync(request, CancellationToken.None);
            result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
            result.Error.Should().Be(LoginMessages.InvalidCredentials);
        }
    }

    [Fact]
    public async Task LoginAsync_TheFifthWrongPassword_SaysTheAccountIsNowLocked()
    {
        SeedActiveUserWithMatchingRole();
        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        Result<LoginResponse> result = null!;
        for (var i = 0; i < 5; i++)
        {
            result = await _sut.LoginAsync(request, CancellationToken.None);
        }

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.AccountLocked);
        result.Error.Should().Contain("Try again in 15 minutes");
    }

    [Fact]
    public async Task LoginAsync_WhenAccountIsLockedOut_SaysHowLongWithoutCheckingThePassword()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.RecordFailedLogin(DateTime.UtcNow.AddMinutes(-3), maxAttempts: 1, lockoutDuration: TimeSpan.FromMinutes(15));
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.AccountLocked);
        result.Error.Should().Contain("Try again in 12 minutes");
        _passwordHasher.DidNotReceive().VerifyPassword(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task LoginAsync_WithUnderAMinuteOfLockoutLeft_SaysOneMinute()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.RecordFailedLogin(DateTime.UtcNow.AddMinutes(-14.9), maxAttempts: 1, lockoutDuration: TimeSpan.FromMinutes(15));
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.Error.Should().Contain("Try again in 1 minute,");
    }

    [Fact]
    public async Task LoginAsync_AWrongPasswordAfterALockoutRunsOut_StartsAFreshCount()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        // Five wrong attempts 20 minutes ago: the 15-minute lockout has already run out.
        for (var i = 0; i < 5; i++)
        {
            user.RecordFailedLogin(DateTime.UtcNow.AddMinutes(-20), maxAttempts: 5, lockoutDuration: TimeSpan.FromMinutes(15));
        }

        _passwordHasher.VerifyPassword("wrong-password", "stored-hash").Returns(false);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "wrong-password" };

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidLogin);
        user.FailedLoginAttempts.Should().Be(1);
        user.IsLockedOut(DateTime.UtcNow).Should().BeFalse();
    }

    [Fact]
    public void AnAdministratorPasswordReset_LiftsTheLockout()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.RecordFailedLogin(DateTime.UtcNow, maxAttempts: 1, lockoutDuration: TimeSpan.FromMinutes(15));

        user.SetPasswordHash("new-hash", null);

        user.IsLockedOut(DateTime.UtcNow).Should().BeFalse();
        user.FailedLoginAttempts.Should().Be(0);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ResetsAnyPriorFailedAttempts()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        user.RecordFailedLogin(DateTime.UtcNow, maxAttempts: 5, lockoutDuration: TimeSpan.FromMinutes(15));
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        await _sut.LoginAsync(request, CancellationToken.None);

        user.FailedLoginAttempts.Should().Be(0);
        user.LockedOutUntil.Should().BeNull();
    }

    [Fact]
    public async Task LoginAsync_WhenTenantContextIsNotResolved_Throws()
    {
        // Should be unreachable in production (TenantResolutionMiddleware always resolves
        // it first) — this proves the defensive guard fires rather than silently querying
        // whatever connection an unresolved tenant-aware DbContext might fall back to.
        var unresolvedTenantContext = new TenantContext();
        var sut = new AuthenticationService(
            _userRepository, _roleRepository, _passwordHasher, _jwtTokenGenerator, unresolvedTenantContext, NullLogger<AuthenticationService>.Instance);
        var request = new LoginRequest { LoginType = "doctor", Username = "dr.ada", Password = "correct-password" };

        var act = () => sut.LoginAsync(request, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ChangePasswordAsync_WithCorrectCurrentPassword_RotatesHashAndClearsMustChangePassword()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        _userRepository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.HashPassword("NewStrongP@ss1").Returns("new-hash");

        var result = await _sut.ChangePasswordAsync(user.Id, "correct-password", "NewStrongP@ss1", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        user.PasswordHash.Should().Be("new-hash");
        user.MustChangePassword.Should().BeFalse();
        await _userRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_WithWrongCurrentPassword_ReturnsFailureWithoutSaving()
    {
        var (user, _) = SeedActiveUserWithMatchingRole();
        _userRepository.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        _passwordHasher.VerifyPassword("wrong-current", "stored-hash").Returns(false);

        var result = await _sut.ChangePasswordAsync(user.Id, "wrong-current", "NewStrongP@ss1", CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidCurrentPassword);
        await _userRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenUserDoesNotExist_ReturnsFailure()
    {
        _userRepository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await _sut.ChangePasswordAsync(Guid.NewGuid(), "whatever", "NewStrongP@ss1", CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(AuthenticationErrorCodes.InvalidCurrentPassword);
    }
}
