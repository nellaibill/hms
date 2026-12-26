using FluentAssertions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Billing.Infrastructure;
using HMS.Modules.Billing.Infrastructure.Repositories;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Infrastructure;

/// <summary>
/// ADR-281: the Cancellation Requests and Discount Requests lists for a role held to the latest days
/// keep every request still waiting for a decision, and of the others those raised or decided since
/// the day the API gives (here called Today).
/// </summary>
public class BillRequestHistoryTests
{
    private static readonly DateTime Today = new(2026, 12, 25, 18, 30, 0, DateTimeKind.Utc);

    private readonly DbContextOptions<BillingDbContext> _options = new DbContextOptionsBuilder<BillingDbContext>()
        .UseInMemoryDatabase($"billing-{Guid.NewGuid():N}")
        .Options;

    private static Invoice Bill(string number) => Invoice.Create(
        number, Guid.NewGuid(), Guid.NewGuid(), "Petchiammal Subbiah", "40518",
        [new InvoiceLineItemSpec(BillingType.Consultation, "ortho", Guid.NewGuid().ToString(), null, null, 1, 500m, 0m, false, null)],
        createdBy: null, VisitType.OP);

    private static T At<T>(T request, DateTime raised, DateTime? decided) where T : Entity
    {
        typeof(Entity).GetProperty(nameof(Entity.CreatedAt))!.SetValue(request, raised);
        if (decided is not null) typeof(T).GetProperty("DecidedAt")!.SetValue(request, decided);
        return request;
    }

    [Fact]
    public async Task RevertRequests_KeepWhatIsWaitingAndWhatIsFromToday()
    {
        InvoiceRevertRequest Request(string number, bool decided)
        {
            var invoice = Bill(number);
            var request = InvoiceRevertRequest.Create(invoice, "Billed the wrong consultant", "reception1", null);
            if (decided) request.Reject(null, "superadmin", null);
            return request;
        }

        await using (var db = new BillingDbContext(_options))
        {
            db.InvoiceRevertRequests.AddRange(
                At(Request("INV-1", decided: true), Today.AddDays(-3), Today.AddDays(-2)),
                At(Request("INV-2", decided: false), Today.AddDays(-3), null),
                At(Request("INV-3", decided: true), Today.AddDays(-1), Today.AddHours(2)),
                At(Request("INV-4", decided: true), Today, Today.AddHours(1)));
            await db.SaveChangesAsync();
        }

        async Task<IEnumerable<string>> List(DateTimeOffset? historyFrom, InvoiceRevertRequestStatus? status = null)
        {
            await using var db = new BillingDbContext(_options);
            var (items, total) = await new InvoiceRevertRequestRepository(db).GetPagedAsync(new InvoiceRevertRequestListQuery { HistoryFrom = historyFrom, Status = status }, CancellationToken.None);
            total.Should().Be(items.Count);
            return items.Select(i => i.InvoiceNumber);
        }

        (await List(null)).Should().BeEquivalentTo("INV-1", "INV-2", "INV-3", "INV-4");
        (await List(Today)).Should().BeEquivalentTo("INV-2", "INV-3", "INV-4");
        (await List(Today, InvoiceRevertRequestStatus.Rejected)).Should().BeEquivalentTo("INV-3", "INV-4");
        (await List(Today, InvoiceRevertRequestStatus.Pending)).Should().BeEquivalentTo("INV-2");
    }

    [Fact]
    public async Task DiscountRequests_KeepWhatIsWaitingAndWhatIsFromToday()
    {
        InvoiceDiscountRequest Request(string number, bool decided)
        {
            var invoice = Bill(number);
            var request = InvoiceDiscountRequest.Create(invoice, [(invoice.Items.Single(), 100m)], InvoiceDiscountType.Amount, 100m, "Staff relative", "reception1", null);
            if (decided) request.ApproveAll(null, "superadmin");
            return request;
        }

        await using (var db = new BillingDbContext(_options))
        {
            db.InvoiceDiscountRequests.AddRange(
                At(Request("INV-1", decided: true), Today.AddDays(-3), Today.AddDays(-2)),
                At(Request("INV-2", decided: false), Today.AddDays(-3), null),
                At(Request("INV-3", decided: true), Today, Today.AddHours(1)));
            await db.SaveChangesAsync();
        }

        async Task<IEnumerable<string>> List(DateTimeOffset? historyFrom)
        {
            await using var db = new BillingDbContext(_options);
            var (items, _) = await new InvoiceDiscountRequestRepository(db).GetPagedAsync(new InvoiceDiscountRequestListQuery { HistoryFrom = historyFrom }, CancellationToken.None);
            return items.Select(i => i.InvoiceNumber);
        }

        (await List(null)).Should().BeEquivalentTo("INV-1", "INV-2", "INV-3");
        (await List(Today)).Should().BeEquivalentTo("INV-2", "INV-3");
    }
}
