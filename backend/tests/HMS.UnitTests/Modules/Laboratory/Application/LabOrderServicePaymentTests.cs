using FluentAssertions;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using HMS.Modules.Masters.Application;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Application;

/// <summary>ADR-219: the lab list shows each order's bill payment status and can filter on it;
/// the order page reads the order's bill.</summary>
public class LabOrderServicePaymentTests
{
    private readonly ILabOrderRepository _repository = Substitute.For<ILabOrderRepository>();
    private readonly ILabBillLookup _billLookup = Substitute.For<ILabBillLookup>();
    private readonly LabOrderService _sut;

    public LabOrderServicePaymentTests()
    {
        _sut = new LabOrderService(
            _repository,
            Substitute.For<ILabOrderNumberGenerator>(),
            Substitute.For<IDiagnosticServiceService>(),
            Substitute.For<IDiagnosticPackageService>(),
            _billLookup,
            Substitute.For<ILogger<LabOrderService>>());
    }

    private static LabOrder Order(string number, string patientName) => LabOrder.Create(
        number, Guid.NewGuid(), Guid.NewGuid(), patientName, "P-2026-41090", Guid.NewGuid(), "OP",
        [new LabOrderItemSpec(Guid.NewGuid(), null, "Thyroid Profile", Guid.NewGuid(), null, null, null)],
        createdBy: null);

    [Fact]
    public async Task GetPagedAsync_GivesEachOrderItsBillPaymentStatus()
    {
        var paid = Order("LAB-2026-60", "Sundari Velusamy");
        var unpaid = Order("LAB-2026-61", "Arumugam Perumal");
        var query = new LabOrderListQuery { PageSize = 25 };
        _repository.GetPagedAsync(query, null, Arg.Any<CancellationToken>()).Returns(([paid, unpaid], 2));
        _billLookup.GetPaymentStatusesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, LabPaymentStatus> { [paid.InvoiceId!.Value] = LabPaymentStatus.Paid, [unpaid.InvoiceId!.Value] = LabPaymentStatus.NotPaid });

        var page = await _sut.GetPagedAsync(query, CancellationToken.None);

        page.Items.Select(order => (order.LabOrderNumber, order.PaymentStatus)).Should().Equal(
            ("LAB-2026-60", LabPaymentStatus.Paid),
            ("LAB-2026-61", LabPaymentStatus.NotPaid));
        await _repository.DidNotReceive().GetInvoiceIdsAsync(Arg.Any<LabOrderListQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPagedAsync_APaymentFilter_KeepsOnlyTheBillsWithThatStatus()
    {
        var paidBill = Guid.NewGuid();
        var unpaidBill = Guid.NewGuid();
        var query = new LabOrderListQuery { PageSize = 25, PaymentStatus = LabPaymentStatus.NotPaid };
        _repository.GetInvoiceIdsAsync(query, Arg.Any<CancellationToken>()).Returns([paidBill, unpaidBill]);
        _billLookup.GetPaymentStatusesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, LabPaymentStatus> { [paidBill] = LabPaymentStatus.Paid, [unpaidBill] = LabPaymentStatus.NotPaid });
        _repository.GetPagedAsync(query, Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>()).Returns(([], 0));

        await _sut.GetPagedAsync(query, CancellationToken.None);

        await _repository.Received(1).GetPagedAsync(
            query, Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids != null && ids.SequenceEqual(new[] { unpaidBill })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPagedAsync_APaymentFilterWithNoBills_FindsNothing()
    {
        var query = new LabOrderListQuery { PaymentStatus = LabPaymentStatus.Paid };
        _repository.GetInvoiceIdsAsync(query, Arg.Any<CancellationToken>()).Returns([]);
        _repository.GetPagedAsync(query, Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>()).Returns(([], 0));

        var page = await _sut.GetPagedAsync(query, CancellationToken.None);

        page.Items.Should().BeEmpty();
        await _billLookup.DidNotReceive().GetPaymentStatusesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).GetPagedAsync(query, Arg.Is<IReadOnlyCollection<Guid>?>(ids => ids != null && ids.Count == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetBillAsync_ReturnsTheOrdersBill()
    {
        var order = Order("LAB-2026-62", "Kanmani Subramanian");
        var bill = new LabOrderBillResponse { InvoiceId = order.InvoiceId!.Value, InvoiceNumber = "INV-2026-230", PaymentStatus = LabPaymentStatus.Paid };
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        _billLookup.GetBillAsync(order.InvoiceId!.Value, Arg.Any<CancellationToken>()).Returns(bill);

        var result = await _sut.GetBillAsync(order.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(bill);
    }

    [Fact]
    public async Task GetBillAsync_AnUnknownOrder_IsOrderNotFound()
    {
        var result = await _sut.GetBillAsync(Guid.NewGuid(), CancellationToken.None);

        result.ErrorCode.Should().Be("LABORATORY.ORDER_NOT_FOUND");
    }

    [Fact]
    public async Task GetBillAsync_ABillNotFound_IsBillNotFound()
    {
        var order = Order("LAB-2026-63", "Ponnammal Ramasamy");
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);

        var result = await _sut.GetBillAsync(order.Id, CancellationToken.None);

        result.ErrorCode.Should().Be("LABORATORY.BILL_NOT_FOUND");
    }
}
