using FluentAssertions;
using HMS.Modules.Identity.Application.Validators;
using HMS.Modules.Identity.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Identity.Application.Validators;

public class LoginRequestValidatorTests
{
    private readonly LoginRequestValidator _validator = new();

    [Fact]
    public void ARoleId_IsEnoughWithoutALoginType()
    {
        var request = new LoginRequest { RoleId = Guid.NewGuid(), Username = "dr.ada", Password = "secret" };

        _validator.Validate(request).IsValid.Should().BeTrue();
    }

    [Fact]
    public void AKnownLoginType_IsStillAcceptedWithoutARoleId()
    {
        var request = new LoginRequest { LoginType = "receptionist", Username = "dr.ada", Password = "secret" };

        _validator.Validate(request).IsValid.Should().BeTrue();
    }

    [Fact]
    public void AnEmptyRoleId_IsRejected()
    {
        var request = new LoginRequest { RoleId = Guid.Empty, Username = "dr.ada", Password = "secret" };

        var result = _validator.Validate(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(LoginRequest.RoleId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("nobody")]
    [InlineData("staff")] // only ever worked out from a role, never asked for
    public void WithoutARoleId_TheLoginTypeMustBeAKnownOne(string loginType)
    {
        var request = new LoginRequest { LoginType = loginType, Username = "dr.ada", Password = "secret" };

        var result = _validator.Validate(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(LoginRequest.LoginType));
    }
}
