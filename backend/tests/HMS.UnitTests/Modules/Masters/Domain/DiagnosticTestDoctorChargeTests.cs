using FluentAssertions;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Masters.Domain;
using Xunit;

namespace HMS.UnitTests.Modules.Masters.Domain;

/// <summary>ADR-161: only a procedure can take a doctor's charge at billing.</summary>
public class DiagnosticTestDoctorChargeTests
{
    [Fact]
    public void SetDoctorChargeAtBilling_OnAProcedure_TurnsItOnAndOff()
    {
        var tapping = DiagnosticTest.Create("Pleural Tapping", DiagnosticTestServiceType.Procedure, "Procedural Charges", 2000m, 300m, false, null, true, null);

        tapping.SetDoctorChargeAtBilling(true);
        tapping.DoctorChargeAtBilling.Should().BeTrue();

        tapping.SetDoctorChargeAtBilling(false);
        tapping.DoctorChargeAtBilling.Should().BeFalse();
    }

    [Theory]
    [InlineData(DiagnosticTestServiceType.Injection)]
    [InlineData(DiagnosticTestServiceType.Laboratory)]
    [InlineData(DiagnosticTestServiceType.File)]
    public void SetDoctorChargeAtBilling_OnAnythingButAProcedure_StaysOff(DiagnosticTestServiceType serviceType)
    {
        var test = DiagnosticTest.Create("Injections - Direct IV", serviceType, null, 500m, 200m, false, null, true, null);

        test.SetDoctorChargeAtBilling(true);

        test.DoctorChargeAtBilling.Should().BeFalse();
    }

    [Fact]
    public void AProcedureMovedToAnotherType_LosesTheSwitchOnTheNextSet()
    {
        var tapping = DiagnosticTest.Create("Pleural Tapping", DiagnosticTestServiceType.Procedure, null, 2000m, 300m, false, null, true, null);
        tapping.SetDoctorChargeAtBilling(true);

        tapping.Update("Pleural Tapping", DiagnosticTestServiceType.Injection, null, 2000m, 300m, false, null, true, null);
        tapping.SetDoctorChargeAtBilling(true);

        tapping.DoctorChargeAtBilling.Should().BeFalse();
    }

    // ADR-169: a procedure's doctor's share, as a scan's.
    [Fact]
    public void SetDoctorCharge_OnAProcedure_KeepsTheShare()
    {
        var dressing = DiagnosticTest.Create("Dressing - Minor", DiagnosticTestServiceType.Procedure, "Procedural Charges", 200m, 50m, false, null, true, null);

        dressing.SetDoctorCharge(100m);

        dressing.DoctorCharge.Should().Be(100m);
    }

    // ADR-172: an injection keeps a doctor's share too (Intra-articular: ₹1,000).
    [Fact]
    public void SetDoctorCharge_OnAnInjection_KeepsTheShare()
    {
        var injection = DiagnosticTest.Create("Injections - Intra-articular / Specific Sites", DiagnosticTestServiceType.Injection, "Injection Charges", 1500m, 100m, false, null, true, null);

        injection.SetDoctorCharge(1000m);

        injection.DoctorCharge.Should().Be(1000m);
    }

    [Theory]
    [InlineData(DiagnosticTestServiceType.Laboratory)]
    [InlineData(DiagnosticTestServiceType.File)]
    public void SetDoctorCharge_OnALabTestOrFile_IsZero(DiagnosticTestServiceType serviceType)
    {
        var test = DiagnosticTest.Create("Injections - Direct IV", serviceType, null, 500m, 200m, false, null, true, null);

        test.SetDoctorCharge(100m);

        test.DoctorCharge.Should().Be(0m);
    }

    [Fact]
    public void ADoctorsChargeAtBilling_ReplacesTheDoctorsShare()
    {
        var tapping = DiagnosticTest.Create("Pleural Tapping", DiagnosticTestServiceType.Procedure, null, 2000m, 300m, false, null, true, null);
        tapping.SetDoctorCharge(500m);

        tapping.SetDoctorChargeAtBilling(true);
        tapping.DoctorCharge.Should().Be(0m);

        tapping.SetDoctorCharge(500m);
        tapping.DoctorCharge.Should().Be(0m);
    }

    [Fact]
    public void SetDoctorCharge_Negative_Throws()
    {
        var dressing = DiagnosticTest.Create("Dressing - Minor", DiagnosticTestServiceType.Procedure, null, 200m, 50m, false, null, true, null);

        var act = () => dressing.SetDoctorCharge(-1m);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
