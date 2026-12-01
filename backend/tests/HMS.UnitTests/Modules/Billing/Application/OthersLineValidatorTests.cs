using FluentAssertions;
using HMS.Modules.Billing.Application.Validators;
using HMS.Modules.Billing.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-162: an "Others - Specify" procedure, injection or scan — named at the counter,
/// with its own running cost (and doctor's charge for a procedure or scan), never charged at less
/// than it costs. ADR-161's doctor's charge stays a procedure's (or an "Others" scan's).</summary>
public class OthersLineValidatorTests
{
    private readonly CreateInvoiceLineItemRequestValidator _validator = new();

    private static CreateInvoiceLineItemRequest Others(BillingType type, decimal unitPrice, decimal? runningCost, decimal? doctorCharge, string? name = "Wound wash with dressing") => new()
    {
        BillingType = type,
        ConsultantId = "dr-karthikeyan",
        CustomServiceName = name,
        RunningCost = runningCost,
        DoctorCharge = doctorCharge,
        Quantity = 1,
        UnitPrice = unitPrice,
    };

    [Theory]
    [InlineData(BillingType.Procedure, 2000, 400, 1500)]
    [InlineData(BillingType.Radiology, 1900, 400, 1500)]
    [InlineData(BillingType.Procedure, 0, 0, 0)]
    public void ProcedureOrScan_WithItsAmounts_IsValid(BillingType type, decimal unitPrice, decimal runningCost, decimal doctorCharge)
        => _validator.Validate(Others(type, unitPrice, runningCost, doctorCharge)).IsValid.Should().BeTrue();

    [Fact]
    public void Injection_WithARunningCostAndNoDoctorsCharge_IsValid()
        => _validator.Validate(Others(BillingType.Injection, 300m, 250m, null)).IsValid.Should().BeTrue();

    [Fact]
    public void ChargeBelowDoctorsChargePlusRunningCost_IsRefused()
    {
        var result = _validator.Validate(Others(BillingType.Procedure, 1899m, 400m, 1500m));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("can't be less than the doctor's charge plus the running cost"));
    }

    [Fact]
    public void Injection_WithADoctorsCharge_IsRefused()
        => _validator.Validate(Others(BillingType.Injection, 500m, 250m, 100m)).IsValid.Should().BeFalse();

    [Fact]
    public void ProcedureOrScan_WithoutADoctorsChargeOrRunningCost_IsRefused()
    {
        _validator.Validate(Others(BillingType.Procedure, 2000m, 400m, null)).IsValid.Should().BeFalse();
        _validator.Validate(Others(BillingType.Radiology, 2000m, null, 500m)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void BlankName_OrAnOthersLaboratoryLine_OrOneLinkedToAPriceListItem_IsRefused()
    {
        _validator.Validate(Others(BillingType.Procedure, 2000m, 400m, 500m, name: "  ")).IsValid.Should().BeFalse();
        _validator.Validate(Others(BillingType.Laboratory, 2000m, 400m, null)).IsValid.Should().BeFalse();
        _validator.Validate(Others(BillingType.Procedure, 2000m, 400m, 500m) with { ServiceId = Guid.NewGuid().ToString() }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void RunningCost_OnAPriceListLine_IsRefused()
        => _validator.Validate(Others(BillingType.Procedure, 2000m, 400m, null, name: null) with { ServiceId = Guid.NewGuid().ToString() }).IsValid.Should().BeFalse();

    [Fact]
    public void DoctorsCharge_OnAPriceListScan_IsStillRefused()
        => _validator.Validate(new CreateInvoiceLineItemRequest { BillingType = BillingType.Radiology, ServiceId = Guid.NewGuid().ToString(), DoctorCharge = 500m, Quantity = 1, UnitPrice = 2000m })
            .IsValid.Should().BeFalse();
}
