using FluentAssertions;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Masters.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-286: the fixed split a lab line keeps from billing time.</summary>
public class LabShareRulesTests
{
    private static readonly Guid QLab = Guid.NewGuid();

    [Fact]
    public void LabTest_OutsourcedOne_GoesToItsOutsideLab()
        => LabShareRules.LabTest(new DiagnosticServiceResponse { HospitalSharePercent = 40m, IsOutsourced = true, ProviderId = QLab })
            .Should().Be(new LabShare(40m, QLab));

    [Fact]
    public void LabTest_DoneInOurLab_HasNoOutsideLab()
        => LabShareRules.LabTest(new DiagnosticServiceResponse { HospitalSharePercent = 60m, IsOutsourced = false, ProviderId = QLab })
            .Should().Be(new LabShare(60m, null));

    [Fact]
    public void LabTest_ZeroPercent_IsARealShare()
        => LabShareRules.LabTest(new DiagnosticServiceResponse { HospitalSharePercent = 0m, IsOutsourced = true, ProviderId = QLab })
            .Should().Be(new LabShare(0m, QLab));

    [Fact]
    public void WithoutAPercentageOrARecord_ThereIsNoShare()
    {
        LabShareRules.LabTest(new DiagnosticServiceResponse { IsOutsourced = true, ProviderId = QLab }).Should().BeNull();
        LabShareRules.LabTest(null).Should().BeNull();
        LabShareRules.LabPackage(new DiagnosticPackageResponse { ProviderId = QLab }).Should().BeNull();
        LabShareRules.LabPackage(null).Should().BeNull();
    }

    [Fact]
    public void LabPackage_UsesItsOwnPercentageAndLab()
        => LabShareRules.LabPackage(new DiagnosticPackageResponse { HospitalSharePercent = 36.67m, ProviderId = QLab })
            .Should().Be(new LabShare(36.67m, QLab));

    [Fact]
    public void InvoiceLine_KeepsAShareOnlyOnALabLine_AndALabOnlyWithAPercentage()
    {
        var invoice = Invoice.Create(
            "INV-2027-000001",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Sankaralingam Perumal",
            "P-2027-040009",
            [
                new InvoiceLineItemSpec(BillingType.Laboratory, null, null, null, null, 1, 750m, 0m, false, null, HospitalSharePercent: 40m, OutsideLabId: QLab),
                new InvoiceLineItemSpec(BillingType.Laboratory, null, null, null, null, 1, 300m, 0m, false, null, OutsideLabId: QLab),
                new InvoiceLineItemSpec(BillingType.Radiology, null, null, null, null, 1, 1000m, 0m, false, null, HospitalSharePercent: 40m, OutsideLabId: QLab),
            ],
            createdBy: null);

        invoice.Items.Select(i => (i.HospitalSharePercent, i.OutsideLabId)).Should().Equal((40m, QLab), (null, null), (null, null));
    }
}
