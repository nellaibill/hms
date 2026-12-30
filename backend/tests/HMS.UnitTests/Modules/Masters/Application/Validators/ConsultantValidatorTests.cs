using FluentValidation.TestHelper;
using HMS.Modules.Masters.Application.Validators;
using HMS.Modules.Masters.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Masters.Application.Validators;

public class ConsultantValidatorTests
{
    private static CreateConsultantRequest ValidRequest(int? priority = null) => new()
    {
        Name = "Dr. Karthikeyan",
        IsActive = true,
        Priority = priority,
    };

    [Fact]
    public void CreateValidator_WithNoPriority_IsValid()
    {
        var validator = new CreateConsultantRequestValidator();

        var result = validator.TestValidate(ValidRequest());

        result.ShouldNotHaveValidationErrorFor(x => x.Priority);
    }

    [Fact]
    public void CreateValidator_WithPositivePriority_IsValid()
    {
        var validator = new CreateConsultantRequestValidator();

        var result = validator.TestValidate(ValidRequest(priority: 1));

        result.ShouldNotHaveValidationErrorFor(x => x.Priority);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CreateValidator_WithNonPositivePriority_IsInvalid(int priority)
    {
        var validator = new CreateConsultantRequestValidator();

        var result = validator.TestValidate(ValidRequest(priority));

        result.ShouldHaveValidationErrorFor(x => x.Priority);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Dr. S. Meena", true)]
    [InlineData("Dr. Meenakshisundaram Venkatachalapathy", true)]
    [InlineData("Dr. Meenakshisundaram Venkatachalapathy P", false)]
    public void Validators_TakeAnOptionalShortName_OfUpToFortyCharacters(string? shortName, bool valid)
    {
        var created = new CreateConsultantRequestValidator().TestValidate(ValidRequest() with { ShortName = shortName });
        var updated = new UpdateConsultantRequestValidator().TestValidate(new UpdateConsultantRequest { Name = "Dr. Meena", ShortName = shortName });

        if (valid)
        {
            created.ShouldNotHaveValidationErrorFor(x => x.ShortName);
            updated.ShouldNotHaveValidationErrorFor(x => x.ShortName);
        }
        else
        {
            created.ShouldHaveValidationErrorFor(x => x.ShortName);
            updated.ShouldHaveValidationErrorFor(x => x.ShortName);
        }
    }
}
