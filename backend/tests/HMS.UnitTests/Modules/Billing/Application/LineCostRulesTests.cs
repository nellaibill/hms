using FluentAssertions;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Masters.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-153: the cost a bill line keeps from billing time. These must match
/// billingCalculations.ts's resolveItemCostPrice / resolveItemCostSplit, which the reports use for
/// a line without a stored cost.</summary>
public class LineCostRulesTests
{
    private static readonly Guid Regular = Guid.NewGuid();
    private static readonly Guid Emergency = Guid.NewGuid();

    private static ConsultantResponse Meena() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Dr. S. Meena",
        ConsultationTypeCharges = [new ConsultationTypeChargeDto(Regular, 250m), new ConsultationTypeChargeDto(Emergency, 0m)],
    };

    [Fact]
    public void Consultation_IsTheConsultantsShareForThatType()
        => LineCostRules.Consultation(Meena(), Regular).Should().Be(new LineCost(250m, null));

    [Fact]
    public void Consultation_ShareOfZero_IsARealShare()
        => LineCostRules.Consultation(Meena(), Emergency).Should().Be(new LineCost(0m, null));

    [Fact]
    public void Consultation_TypeNotOfferedOrShareBlankOrNoConsultant_IsUnknown()
    {
        LineCostRules.Consultation(Meena(), Guid.NewGuid()).Should().BeNull();
        LineCostRules.Consultation(Meena() with { ConsultationTypeCharges = [new ConsultationTypeChargeDto(Regular, null)] }, Regular).Should().BeNull();
        LineCostRules.Consultation(null, Regular).Should().BeNull();
    }

    private static readonly Guid Lh = Guid.NewGuid();

    private static DiagnosticServiceResponse GrowthScan() => new()
    {
        Id = Guid.NewGuid(),
        Name = "ANC - Growth Scan",
        DoctorCharge = 300m,
        CostPrice = 150m,
        BedsidePrice = 500m,
        BedsideDoctorCharge = 200m,
        RateOptions = [new DiagnosticServiceRateOptionDto { Id = Lh, Name = "LH", Price = 800m, DoctorCharge = 250m, CostPrice = 100m }],
    };

    [Fact]
    public void Radiology_StandardRate_IsDoctorsSharePlusRunningCost()
        => LineCostRules.Radiology(GrowthScan(), null, isBedside: false, null).Should().Be(new LineCost(450m, 300m));

    [Fact]
    public void Radiology_RateOption_UsesTheOptionsShareAndRunningCost()
        => LineCostRules.Radiology(GrowthScan(), Lh, isBedside: false, null).Should().Be(new LineCost(350m, 250m));

    [Fact]
    public void Radiology_RemovedRateOption_FallsBackToTheStandardRate()
        => LineCostRules.Radiology(GrowthScan(), Guid.NewGuid(), isBedside: false, null).Should().Be(new LineCost(450m, 300m));

    [Fact]
    public void Radiology_Bedside_AddsTheLinesOwnBedsideShare_ElseTheServices()
    {
        LineCostRules.Radiology(GrowthScan(), null, isBedside: true, billedBedsideDoctorCharge: 350m).Should().Be(new LineCost(800m, 650m));
        LineCostRules.Radiology(GrowthScan(), null, isBedside: true, billedBedsideDoctorCharge: null).Should().Be(new LineCost(650m, 500m));
    }

    [Fact]
    public void Radiology_NotCostedOrNotFound_IsUnknown()
    {
        LineCostRules.Radiology(GrowthScan() with { DoctorCharge = 0m, CostPrice = 0m, RateOptions = [] }, null, isBedside: true, 300m).Should().BeNull();
        LineCostRules.Radiology(null, null, isBedside: false, null).Should().BeNull();
    }

    [Fact]
    public void LabTest_IsItsRunningCost_ZeroMeaningNotYetCosted()
    {
        LineCostRules.LabTest(new DiagnosticServiceResponse { CostPrice = 90m }).Should().Be(new LineCost(90m, null));
        LineCostRules.LabTest(new DiagnosticServiceResponse { CostPrice = 0m }).Should().BeNull();
        LineCostRules.LabTest(null).Should().BeNull();
    }

    private static readonly Guid Cbc = Guid.NewGuid();
    private static readonly Guid Esr = Guid.NewGuid();

    private static DiagnosticPackageResponse FeverProfile(decimal costPrice) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Fever Profile",
        CostPrice = costPrice,
        Items = [new DiagnosticPackageItemResponse { ServiceId = Cbc }, new DiagnosticPackageItemResponse { ServiceId = Esr }],
    };

    private static Dictionary<Guid, DiagnosticServiceResponse> Tests(decimal cbc, decimal esr) => new()
    {
        [Cbc] = new DiagnosticServiceResponse { Id = Cbc, CostPrice = cbc },
        [Esr] = new DiagnosticServiceResponse { Id = Esr, CostPrice = esr },
    };

    [Fact]
    public void LabPackage_OwnRunningCostWins()
        => LineCostRules.LabPackage(FeverProfile(200m), Tests(90m, 30m)).Should().Be(new LineCost(200m, null));

    [Fact]
    public void LabPackage_WithoutOwnCost_IsItsTestsTotal_OnlyWhenEveryTestIsCosted()
    {
        LineCostRules.LabPackage(FeverProfile(0m), Tests(90m, 30m)).Should().Be(new LineCost(120m, null));
        LineCostRules.LabPackage(FeverProfile(0m), Tests(90m, 0m)).Should().BeNull();
        LineCostRules.LabPackage(FeverProfile(0m), new Dictionary<Guid, DiagnosticServiceResponse> { [Cbc] = new() { Id = Cbc, CostPrice = 90m } }).Should().BeNull();
        LineCostRules.LabPackage(FeverProfile(0m) with { Items = [] }, Tests(90m, 30m)).Should().BeNull();
        LineCostRules.LabPackage(null, Tests(90m, 30m)).Should().BeNull();
    }

    [Fact]
    public void CostPrice_ZeroOrMissing_IsUnknown()
    {
        LineCostRules.CostPrice(350m).Should().Be(new LineCost(350m, null));
        LineCostRules.CostPrice(0m).Should().BeNull();
        LineCostRules.CostPrice(null).Should().BeNull();
    }

    [Fact]
    public void InvoiceLine_KeepsTheDoctorsShareOnlyOnAScan()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Sankaralingam Perumal",
            "P-2026-040009",
            [
                new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 500m, 0m, false, null, UnitCost: 400m, UnitDoctorShare: 400m),
                new InvoiceLineItemSpec(BillingType.Radiology, null, null, null, null, 1, 1000m, 0m, false, null, UnitCost: 450m, UnitDoctorShare: 300m),
                new InvoiceLineItemSpec(BillingType.Radiology, null, null, null, null, 1, 1000m, 0m, false, null, UnitCost: null, UnitDoctorShare: 300m),
            ],
            createdBy: null);

        invoice.Items.Select(i => (i.UnitCost, i.UnitDoctorShare)).Should().Equal((400m, null), (450m, 300m), (null, null));
    }

    private static DiagnosticTestResponse Procedure(decimal doctorShare, decimal runningCost)
        => new() { ServiceType = DiagnosticTestServiceType.Procedure, DoctorCharge = doctorShare, CostPrice = runningCost };

    // ADR-161: Pleural Tapping (price 2000, running cost 300) with a doctor's charge of 1000 on top.
    [Fact]
    public void Procedure_WithADoctorsCharge_IsTheRunningCostPlusTheCharge_TheChargeBeingTheDoctorsShare()
    {
        LineCostRules.Procedure(Procedure(0m, 300m), 1000m).Should().Be(new LineCost(1300m, 1000m));
        LineCostRules.Procedure(Procedure(0m, 300m), 0m).Should().Be(new LineCost(300m, 0m));
        LineCostRules.Procedure(Procedure(0m, 0m), 1000m).Should().BeNull();
    }

    // ADR-169: Dressing - Minor (price 200): doctor's share 100, running cost 50, as in the tariff sheet.
    [Fact]
    public void Procedure_IsItsDoctorsSharePlusRunningCost_TheShareBeingTheDoctorsPart()
    {
        LineCostRules.Procedure(Procedure(100m, 50m), null).Should().Be(new LineCost(150m, 100m));
        LineCostRules.Procedure(Procedure(150m, 0m), null).Should().Be(new LineCost(150m, 150m));
        LineCostRules.Procedure(Procedure(0m, 100m), null).Should().Be(new LineCost(100m, 0m));
    }

    [Fact]
    public void Procedure_NotCostedOrNotFound_IsUnknown()
    {
        LineCostRules.Procedure(Procedure(0m, 0m), null).Should().BeNull();
        LineCostRules.Procedure(null, null).Should().BeNull();
        LineCostRules.Procedure(null, 500m).Should().BeNull();
    }

    // ADR-162: an "Others - Specify" item costs what was entered with it; 0 is a real cost.
    [Fact]
    public void Others_ProcedureOrScan_IsRunningCostPlusDoctorsCharge_TheChargeBeingTheDoctorsShare()
    {
        LineCostRules.Others(BillingType.Procedure, 400m, 1500m).Should().Be(new LineCost(1900m, 1500m));
        LineCostRules.Others(BillingType.Radiology, 0m, 600m).Should().Be(new LineCost(600m, 600m));
        LineCostRules.Others(BillingType.Procedure, 0m, 0m).Should().Be(new LineCost(0m, 0m));
    }

    [Fact]
    public void Others_Injection_IsItsRunningCostAlone_AndUnknownWithoutOne()
    {
        LineCostRules.Others(BillingType.Injection, 250m, null).Should().Be(new LineCost(250m, null));
        LineCostRules.Others(BillingType.Procedure, null, 500m).Should().BeNull();
    }

    // ADR-172: an injection line keeps its doctor's share, never a doctor's charge entered at billing.
    [Fact]
    public void InvoiceLine_KeepsADoctorsChargeOnlyOnAProcedure_ButAnInjectionKeepsItsShare()
    {
        var invoice = Invoice.Create(
            "INV-2026-000002",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Murugan Pandian",
            "P-2026-040001",
            [
                new InvoiceLineItemSpec(BillingType.Procedure, null, null, null, null, 1, 3000m, 0m, false, null, UnitCost: 1300m, UnitDoctorShare: 1000m, DoctorCharge: 1000m),
                new InvoiceLineItemSpec(BillingType.Injection, null, null, null, null, 1, 1500m, 0m, false, null, UnitCost: 1100m, UnitDoctorShare: 500m, DoctorCharge: 500m),
            ],
            createdBy: null);

        invoice.Items.Select(i => (i.UnitCost, i.UnitDoctorShare, i.DoctorCharge)).Should().Equal((1300m, 1000m, 1000m), (1100m, 500m, null));
    }

    [Fact]
    public void InvoiceLine_OthersScan_KeepsItsNameAndDoctorsCharge()
    {
        var invoice = Invoice.Create(
            "INV-2026-000003",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Murugan Pandian",
            "P-2026-040001",
            [
                new InvoiceLineItemSpec(BillingType.Radiology, null, null, null, null, 1, 2500m, 0m, false, null, UnitCost: 1100m, UnitDoctorShare: 800m, DoctorCharge: 800m, CustomServiceName: "  Doppler - Knee  "),
            ],
            createdBy: null);

        var line = invoice.Items.Single();
        line.CustomServiceName.Should().Be("Doppler - Knee");
        line.ServiceId.Should().BeNull();
        (line.UnitCost, line.UnitDoctorShare, line.DoctorCharge).Should().Be((1100m, 800m, 800m));
    }

    // ADR-172: an injection's doctor's share plus its running cost; no share means all running cost.
    [Fact]
    public void Injection_IsItsDoctorsShareAndRunningCost_AndUnknownWhenNotCosted()
    {
        LineCostRules.Injection(new DiagnosticTestResponse { CostPrice = 100m, DoctorCharge = 1000m }).Should().Be(new LineCost(1100m, 1000m));
        LineCostRules.Injection(new DiagnosticTestResponse { CostPrice = 200m }).Should().Be(new LineCost(200m, 0m));
        LineCostRules.Injection(new DiagnosticTestResponse()).Should().BeNull();
        LineCostRules.Injection(null).Should().BeNull();
    }
}
