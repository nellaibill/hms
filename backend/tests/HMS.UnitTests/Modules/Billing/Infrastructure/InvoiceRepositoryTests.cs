using FluentAssertions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Billing.Infrastructure;
using HMS.Modules.Billing.Infrastructure.Repositories;
using HMS.Modules.Patients.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Infrastructure;

/// <summary>
/// InvoiceRepository's Collection Summary query (ADR-125) run through EF Core with Billing's real
/// model, query filters included, on the in-memory provider — so the line-item soft-delete
/// filter is in play, which a mocked repository can't show (ADR-225).
/// </summary>
public class InvoiceRepositoryTests
{
    private readonly DbContextOptions<BillingDbContext> _options = new DbContextOptionsBuilder<BillingDbContext>()
        .UseInMemoryDatabase($"billing-{Guid.NewGuid():N}")
        .Options;

    private readonly Guid _patientId = Guid.NewGuid();
    private readonly Guid _visitId = Guid.NewGuid();

    private static InvoiceLineItemSpec Consultation(decimal price = 500m) =>
        new(BillingType.Consultation, "general-medicine", "dr-karthikeyan", null, null, 1, price, 0m, false, null);

    private static InvoiceLineItemSpec LabTest(decimal price) =>
        new(BillingType.Laboratory, null, "dr-karthikeyan", Guid.NewGuid().ToString(), null, 1, price, 0m, false, null);

    /// <summary>A bill for Selvi Arumugam's OP visit, every line paid in cash and saved.</summary>
    private async Task<Invoice> GivenPaidBillAsync(string invoiceNumber, params InvoiceLineItemSpec[] lines)
    {
        var invoice = Invoice.Create(invoiceNumber, _patientId, _visitId, "Selvi Arumugam", "41027", lines, createdBy: null, VisitType.OP);
        await using var db = new BillingDbContext(_options);
        db.Invoices.Add(invoice);
        foreach (var line in invoice.Items.ToList())
        {
            invoice.MarkItemPaid(line.Id, null);
            db.Payments.Add(Payment.Create(invoice.Id, line.Id, line.Total, PaymentMethod.Cash, null, null));
        }

        await db.SaveChangesAsync();
        return invoice;
    }

    private async Task<IReadOnlyList<(Payment Payment, Invoice Invoice)>> PaymentsTakenTodayAsync()
    {
        await using var db = new BillingDbContext(_options);
        return await new InvoiceRepository(db).GetPaymentsTakenAsync(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), CancellationToken.None);
    }

    [Fact]
    public async Task GetPaymentsTakenAsync_KeepsThePaymentAndTheRefundOfALabTestTakenOffAPaidBill_WithTheirLine()
    {
        var saved = await GivenPaidBillAsync("INV-2026-301", Consultation(), LabTest(300m));
        var hivLineId = saved.Items.Single(i => i.BillingType == BillingType.Laboratory).Id;

        // Edit Bill (ADR-224) swaps HIV - ELISA for HBsAg: the new test paid, the old one refunded and taken off.
        Guid hbsagLineId;
        await using (var db = new BillingDbContext(_options))
        {
            var repository = new InvoiceRepository(db);
            var invoice = (await repository.GetByIdAsync(saved.Id, CancellationToken.None))!;
            var hbsag = invoice.AddLine(LabTest(400m), null);
            invoice.MarkItemPaid(hbsag.Id, null);
            hbsagLineId = hbsag.Id;
            db.Payments.Add(Payment.Create(invoice.Id, hbsag.Id, 400m, PaymentMethod.Upi, "UPI-88231", null));
            db.Payments.Add(Payment.Create(invoice.Id, hivLineId, -300m, PaymentMethod.Upi, "UPI-88231", null));
            invoice.RemoveRefundedLine(hivLineId, null);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        var taken = await PaymentsTakenTodayAsync();

        taken.Select(t => t.Payment.Amount).Should().BeEquivalentTo([500m, 300m, 400m, -300m]);
        foreach (var (payment, invoice) in taken)
        {
            invoice.FindLineIncludingRemoved(payment.InvoiceLineItemId).Should().NotBeNull("every payment, the removed test's included, keeps its line");
        }

        var removed = taken.First(t => t.Payment.InvoiceLineItemId == hivLineId).Invoice.FindLineIncludingRemoved(hivLineId)!;
        removed.IsDeleted.Should().BeTrue();
        removed.Total.Should().Be(300m);
        var bill = taken[0].Invoice;
        bill.Items.Select(i => i.Id).Should().NotContain(hivLineId, "the bill itself still reads without the removed test");
        bill.Items.Select(i => i.Id).Should().Contain(hbsagLineId);
        bill.NetAmount.Should().Be(900m);
    }

    [Fact]
    public async Task GetPaymentsTakenAsync_StillLeavesOutVoidedAndDeletedBills_AndDeletedPayments()
    {
        var kept = await GivenPaidBillAsync("INV-2026-302", Consultation(500m));
        var voided = await GivenPaidBillAsync("INV-2026-303", Consultation(600m));
        var deleted = await GivenPaidBillAsync("INV-2026-304", Consultation(700m));
        var withDeletedPayment = await GivenPaidBillAsync("INV-2026-305", Consultation(800m));

        await using (var db = new BillingDbContext(_options))
        {
            (await db.Invoices.SingleAsync(i => i.Id == voided.Id)).Revert("Billed to the wrong patient", null);
            (await db.Invoices.SingleAsync(i => i.Id == deleted.Id)).SoftDelete(null);
            (await db.Payments.SingleAsync(p => p.InvoiceId == withDeletedPayment.Id)).SoftDelete(null);
            await db.SaveChangesAsync();
        }

        var taken = await PaymentsTakenTodayAsync();

        taken.Select(t => t.Invoice.Id).Should().Equal(kept.Id);
    }

    private async Task<IReadOnlyList<Guid>> BillsMadeBetweenAsync(DateTimeOffset? from, DateTimeOffset? to)
    {
        await using var db = new BillingDbContext(_options);
        var (items, _) = await new InvoiceRepository(db).GetPagedAsync(new InvoiceListQuery { PageSize = 100, CreatedFrom = from, CreatedTo = to }, CancellationToken.None);
        return items.Select(i => i.Id).ToList();
    }

    [Fact]
    public async Task GetPagedAsync_WithADateRange_ReturnsOnlyBillsMadeInIt_FromInclusiveToExclusive()
    {
        var bill = await GivenPaidBillAsync("INV-2026-306", Consultation());
        var madeAt = new DateTimeOffset(DateTime.SpecifyKind(bill.CreatedAt, DateTimeKind.Utc));

        (await BillsMadeBetweenAsync(madeAt.AddHours(-1), madeAt.AddHours(1))).Should().Equal(bill.Id);
        (await BillsMadeBetweenAsync(madeAt, madeAt.AddTicks(1))).Should().Equal([bill.Id], "From is inclusive");
        (await BillsMadeBetweenAsync(madeAt.AddHours(-1), madeAt)).Should().BeEmpty("To is exclusive");
        (await BillsMadeBetweenAsync(madeAt.AddTicks(1), madeAt.AddHours(1))).Should().BeEmpty();
        // Sent as India time, as the reports do: the same instant, so the same bill.
        var inIndia = TimeSpan.FromMinutes(330);
        (await BillsMadeBetweenAsync(madeAt.AddHours(-1).ToOffset(inIndia), madeAt.AddHours(1).ToOffset(inIndia))).Should().Equal(bill.Id);
        (await BillsMadeBetweenAsync(null, null)).Should().Equal(bill.Id);
    }
}
