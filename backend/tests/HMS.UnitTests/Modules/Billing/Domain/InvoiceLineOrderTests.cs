using FluentAssertions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Domain;

/// <summary>ADR-247: a bill keeps its lines in the order they were billed, so the printed bill
/// lists each section's lines as they were billed.</summary>
public class InvoiceLineOrderTests
{
    private static InvoiceLineItemSpec LabTest(string name, decimal price = 100m) =>
        new(BillingType.Laboratory, null, "dr-meena", name, null, 1, price, 0m, false, null);

    private static Invoice Bill(params InvoiceLineItemSpec[] lines) =>
        Invoice.Create("INV-2026-901", Guid.NewGuid(), Guid.NewGuid(), "Selvi Arumugam", "41031", lines, createdBy: null);

    [Fact]
    public void Create_NumbersTheLinesInTheOrderTheyWereBilled()
    {
        var invoice = Bill(LabTest("CRP"), LabTest("CBC + ESR"), LabTest("S G P T"), LabTest("Urine Routine"));

        invoice.Items.Select(i => i.ServiceId).Should().Equal("CRP", "CBC + ESR", "S G P T", "Urine Routine");
        invoice.Items.Select(i => i.LineNumber).Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void AddLine_PutsTheNewLineAfterEveryLineAlreadyOnTheBill_RemovedOnesIncluded()
    {
        var invoice = Bill(LabTest("CRP"), LabTest("CBC + ESR"), LabTest("S G P T"));
        invoice.RemoveLine(invoice.Items.Last().Id, deletedBy: null);

        var added = invoice.AddLine(LabTest("HbA1C"), createdBy: null);

        added.LineNumber.Should().Be(4);
        invoice.Items.Select(i => i.ServiceId).Should().Equal("CRP", "CBC + ESR", "HbA1C");
    }

    [Fact]
    public void ArrangeLines_ReadsTheLinesBackInTheOrderGiven()
    {
        var invoice = Bill(LabTest("CRP"), LabTest("CBC + ESR"), LabTest("S G P T"));
        var byName = invoice.Items.ToDictionary(i => i.ServiceId!, i => i.Id);

        invoice.ArrangeLines([byName["S G P T"], byName["CRP"], byName["CBC + ESR"]]);

        invoice.Items.Select(i => i.ServiceId).Should().Equal("S G P T", "CRP", "CBC + ESR");
        invoice.Items.Select(i => i.LineNumber).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void ArrangeLines_KeepsALineLeftOutOfTheListAfterTheListedOnes()
    {
        var invoice = Bill(LabTest("CRP"), LabTest("CBC + ESR"), LabTest("S G P T"));
        var byName = invoice.Items.ToDictionary(i => i.ServiceId!, i => i.Id);

        invoice.ArrangeLines([byName["S G P T"], byName["CRP"]]);

        invoice.Items.Select(i => i.ServiceId).Should().Equal("S G P T", "CRP", "CBC + ESR");
    }
}
