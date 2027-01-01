using FluentAssertions;
using FluentValidation.TestHelper;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Application.Abstractions;
using HMS.Modules.Masters.Application.Validators;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Masters.Domain;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Masters.Application;

/// <summary>ADR-286: a lab test's fixed hospital share, in percent; the lab gets the rest.</summary>
public class LabHospitalShareTests
{
    private static readonly Guid CategoryId = Guid.NewGuid();

    private readonly IDiagnosticServiceRepository _repository = Substitute.For<IDiagnosticServiceRepository>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly DiagnosticServiceService _sut;

    public LabHospitalShareTests()
    {
        var categories = Substitute.For<IDiagnosticCategoryService>();
        categories.GetByIdAsync(CategoryId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticCategoryResponse>.Success(new DiagnosticCategoryResponse { Id = CategoryId }));
        _sut = new DiagnosticServiceService(_repository, categories, Substitute.For<IDiagnosticProviderService>(), _activityLog);
    }

    private static CreateDiagnosticServiceRequest UrineCulture() => new()
    {
        Code = "URINECULTURE",
        Name = "Urine Culture",
        CategoryId = CategoryId,
        ServiceType = DiagnosticTestServiceType.Laboratory,
        Price = 750m,
        CostPrice = 450m,
        IsActive = true,
        HospitalSharePercent = 40m,
    };

    [Fact]
    public async Task CreateAsync_LabTest_KeepsTheHospitalsShare()
    {
        var result = await _sut.CreateAsync(UrineCulture(), actorId: null, CancellationToken.None);

        result.Value!.HospitalSharePercent.Should().Be(40m);
    }

    [Fact]
    public async Task CreateAsync_Scan_HasNoLabToShareWith()
    {
        var result = await _sut.CreateAsync(UrineCulture() with { ServiceType = DiagnosticTestServiceType.Radiology }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.HospitalSharePercent.Should().BeNull();
    }

    [Theory]
    [InlineData(null, "hospital share 40% → not set")]
    [InlineData(0.0, "hospital share 40% → 0%")]
    [InlineData(36.67, "hospital share 40% → 36.67%")]
    public async Task UpdateAsync_ChangesTheShareAndSaysSoInTheActivityLog(double? percent, string logged)
    {
        var expected = percent is double value ? (decimal?)(decimal)value : null;
        var test = DiagnosticService.Create("URINECULTURE", "Urine Culture", CategoryId, DiagnosticTestServiceType.Laboratory, false, null, 750m, 450m, true, null);
        test.SetHospitalShare(40m);
        _repository.GetByIdAsync(test.Id, Arg.Any<CancellationToken>()).Returns(test);

        var result = await _sut.UpdateAsync(
            test.Id,
            new UpdateDiagnosticServiceRequest
            {
                Code = "URINECULTURE",
                Name = "Urine Culture",
                CategoryId = CategoryId,
                ServiceType = DiagnosticTestServiceType.Laboratory,
                Price = 750m,
                CostPrice = 450m,
                IsActive = true,
                HospitalSharePercent = expected,
            },
            actorId: null,
            CancellationToken.None);

        result.Value!.HospitalSharePercent.Should().Be(expected);
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description.Contains(logged)), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void SetHospitalShare_OutsideZeroToAHundred_Throws(int percent)
    {
        var test = DiagnosticService.Create("CBC", "CBC", CategoryId, DiagnosticTestServiceType.Laboratory, false, null, 300m, 180m, true, null);

        var act = () => test.SetHospitalShare(percent);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0.0, true)]
    [InlineData(100.0, true)]
    [InlineData(36.67, true)]
    [InlineData(-0.5, false)]
    [InlineData(100.5, false)]
    [InlineData(33.333, false)]
    public void Validators_TakeZeroToAHundredWithUpToTwoDecimals(double? value, bool isValid)
    {
        var percent = value is double number ? (decimal?)(decimal)number : null;
        var test = new CreateDiagnosticServiceRequestValidator().TestValidate(UrineCulture() with { HospitalSharePercent = percent });
        var package = new UpdateDiagnosticPackageRequestValidator().TestValidate(new UpdateDiagnosticPackageRequest
        {
            Code = "FEVER",
            Name = "Fever Profile",
            TotalPrice = 1200m,
            IsActive = true,
            HospitalSharePercent = percent,
        });

        if (isValid)
        {
            test.ShouldNotHaveValidationErrorFor(x => x.HospitalSharePercent);
            package.ShouldNotHaveValidationErrorFor(x => x.HospitalSharePercent);
        }
        else
        {
            test.ShouldHaveValidationErrorFor(x => x.HospitalSharePercent);
            package.ShouldHaveValidationErrorFor(x => x.HospitalSharePercent);
        }
    }
}
