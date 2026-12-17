using FluentAssertions;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Application;

/// <summary>ADR-193: a bill's lab order follows the bill when it is edited.</summary>
public class LabOrderServiceSyncTests
{
    private readonly ILabOrderRepository _repository = Substitute.For<ILabOrderRepository>();
    private readonly ILabOrderNumberGenerator _numberGenerator = Substitute.For<ILabOrderNumberGenerator>();
    private readonly IDiagnosticServiceService _diagnosticServiceService = Substitute.For<IDiagnosticServiceService>();
    private readonly IDiagnosticPackageService _diagnosticPackageService = Substitute.For<IDiagnosticPackageService>();
    private readonly LabOrderService _sut;

    private readonly Guid _invoiceId = Guid.NewGuid();
    private readonly Guid _cbcLineId = Guid.NewGuid();
    private readonly Guid _cbcId = Guid.NewGuid();
    private readonly Guid _tshId = Guid.NewGuid();
    private readonly Guid _xrayId = Guid.NewGuid();

    public LabOrderServiceSyncTests()
    {
        _sut = new LabOrderService(_repository, _numberGenerator, _diagnosticServiceService, _diagnosticPackageService, Substitute.For<ILabBillLookup>(), Substitute.For<ILogger<LabOrderService>>());
        _numberGenerator.NextLabOrderNumberAsync(Arg.Any<CancellationToken>()).Returns("LAB-2026-21");
        GivenService(_cbcId, "Complete Blood Count");
        GivenService(_tshId, "TSH");
        GivenService(_xrayId, "X-Ray Chest PA", DiagnosticTestServiceType.Radiology);
    }

    private void GivenService(Guid id, string name, DiagnosticTestServiceType type = DiagnosticTestServiceType.Laboratory) =>
        _diagnosticServiceService.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = id, Name = name, ServiceType = type }));

    /// <summary>The order raised from the bill: one CBC on <see cref="_cbcLineId"/>.</summary>
    private LabOrder GivenOrder()
    {
        var order = LabOrder.Create(
            "LAB-2026-20",
            _invoiceId,
            Guid.NewGuid(),
            "Kavin Murugesan",
            "41012",
            Guid.NewGuid(),
            "OP",
            [new LabOrderItemSpec(_cbcId, null, "Complete Blood Count", _cbcLineId, null, null, null)],
            createdBy: null);
        _repository.GetByInvoiceIdAsync(_invoiceId, Arg.Any<CancellationToken>()).Returns(order);
        return order;
    }

    private CreateLabOrderFromInvoiceRequest Bill(params CreateLabOrderLineRequest[] lines) => new()
    {
        InvoiceId = _invoiceId,
        PatientId = Guid.NewGuid(),
        PatientName = "mary jebakani",
        PatientUhid = "41013",
        VisitId = Guid.NewGuid(),
        Source = "OP",
        Lines = lines,
    };

    private CreateLabOrderLineRequest CbcLine(Guid? consultantId = null) =>
        new() { InvoiceLineItemId = _cbcLineId, ServiceId = _cbcId, ConsultantId = consultantId };

    [Fact]
    public async Task SyncFromInvoiceAsync_MovesTheOrderToTheBillsNewPatientAndPassesOnTheConsultant()
    {
        var order = GivenOrder();
        var consultantId = Guid.NewGuid();
        var request = Bill(CbcLine(consultantId));

        var result = await _sut.SyncFromInvoiceAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.PatientId.Should().Be(request.PatientId);
        order.PatientName.Should().Be("Mary Jebakani");
        order.PatientUhid.Should().Be("41013");
        order.VisitId.Should().Be(request.VisitId);
        order.Items.Single().ConsultantId.Should().Be(consultantId);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_AddsTestsForNewLinesAndTakesOffTestsForRemovedOnes()
    {
        var order = GivenOrder();
        var tshLineId = Guid.NewGuid();

        var result = await _sut.SyncFromInvoiceAsync(
            Bill(new CreateLabOrderLineRequest { InvoiceLineItemId = tshLineId, ServiceId = _tshId }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Items.Should().ContainSingle().Which.TestName.Should().Be("TSH");
        order.Items.Single().InvoiceLineItemId.Should().Be(tshLineId);
        order.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_NeverAddsAScan()
    {
        // ADR-216: a scan is worked on the Radiology page, never on the Laboratory Workflow.
        var order = GivenOrder();

        var result = await _sut.SyncFromInvoiceAsync(
            Bill(CbcLine(), new CreateLabOrderLineRequest { InvoiceLineItemId = Guid.NewGuid(), ServiceId = _xrayId }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Items.Should().ContainSingle().Which.ServiceId.Should().Be(_cbcId);
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WhenALineNowBillsAnotherTest_ReplacesItsTest()
    {
        var order = GivenOrder();

        await _sut.SyncFromInvoiceAsync(
            Bill(new CreateLabOrderLineRequest { InvoiceLineItemId = _cbcLineId, ServiceId = _tshId }),
            actorId: null,
            CancellationToken.None);

        order.Items.Should().ContainSingle().Which.TestName.Should().Be("TSH");
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WithNoTestsLeftOnTheBill_DeletesTheOrder()
    {
        var order = GivenOrder();

        var result = await _sut.SyncFromInvoiceAsync(Bill(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Items.Should().BeEmpty();
        order.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_NeverTakesOffATestTheLabHasStarted()
    {
        var order = GivenOrder();
        order.Items.Single().CollectSample(LabSampleType.Blood, null, null, null, actorId: null);

        await _sut.SyncFromInvoiceAsync(Bill(), actorId: null, CancellationToken.None);

        order.Items.Should().ContainSingle().Which.TestName.Should().Be("Complete Blood Count");
        order.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WhenAnAdminRemovedTheLine_TakesOffATestTheLabHasStarted()
    {
        // ADR-262: an Admin or Super Admin removed a line whose sample was collected.
        var order = GivenOrder();
        order.Items.Single().CollectSample(LabSampleType.Blood, null, null, null, actorId: null);

        var result = await _sut.SyncFromInvoiceAsync(Bill() with { RemoveStartedTests = true }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Items.Should().BeEmpty();
        order.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WhenAnAdminChangedTheLine_ReplacesATestTheLabHasStarted()
    {
        // ADR-262: the started CBC line now bills TSH.
        var order = GivenOrder();
        order.Items.Single().CollectSample(LabSampleType.Blood, null, null, null, actorId: null);
        GivenService(_tshId, "Thyroid Stimulating Hormone");

        var result = await _sut.SyncFromInvoiceAsync(
            Bill(new CreateLabOrderLineRequest { InvoiceLineItemId = _cbcLineId, ServiceId = _tshId }) with { RemoveStartedTests = true },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        order.Items.Should().ContainSingle().Which.TestName.Should().Be("Thyroid Stimulating Hormone");
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WithNoOrderYet_RaisesOne()
    {
        _repository.GetByInvoiceIdAsync(_invoiceId, Arg.Any<CancellationToken>()).Returns((LabOrder?)null);

        var result = await _sut.SyncFromInvoiceAsync(Bill(CbcLine()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.Received(1).AddAsync(Arg.Is<LabOrder>(o => o.Items.Count == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncFromInvoiceAsync_WithNoOrderAndNoTests_DoesNothing()
    {
        _repository.GetByInvoiceIdAsync(_invoiceId, Arg.Any<CancellationToken>()).Returns((LabOrder?)null);

        var result = await _sut.SyncFromInvoiceAsync(Bill(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.DidNotReceive().AddAsync(Arg.Any<LabOrder>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetStartedInvoiceLinesAsync_ListsOnlyLinesWithACollectedSample()
    {
        var order = GivenOrder();
        var pendingLineId = Guid.NewGuid();
        order.AddItems([new LabOrderItemSpec(_tshId, null, "TSH", pendingLineId, null, null, null)], createdBy: null);
        order.Items.First(i => i.InvoiceLineItemId == _cbcLineId).CollectSample(LabSampleType.Blood, null, null, null, actorId: null);

        var started = await _sut.GetStartedInvoiceLinesAsync(_invoiceId, CancellationToken.None);

        started.Should().Equal(_cbcLineId);
    }

    // ADR-250: Billing locks the bill for a receptionist once a test on it is completed.
    [Fact]
    public async Task GetTestsCompletedAtAsync_IsNullUntilATestHasItsResults()
    {
        var order = GivenOrder();
        order.Items.First(i => i.InvoiceLineItemId == _cbcLineId).CollectSample(LabSampleType.Blood, null, null, null, actorId: null);

        var completedAt = await _sut.GetTestsCompletedAtAsync(_invoiceId, CancellationToken.None);

        completedAt.Should().BeNull("a collected sample is not a completed test");
    }

    [Fact]
    public async Task GetTestsCompletedAtAsync_GivesWhenTheResultsWereSaved()
    {
        var order = GivenOrder();
        var cbc = order.Items.First(i => i.InvoiceLineItemId == _cbcLineId);
        cbc.EnterResults([new LabResultParameterSpec("Haemoglobin", "13.2", "g/dL", "12 - 16", null, null)], LabSampleType.Blood, actorId: null);

        var completedAt = await _sut.GetTestsCompletedAtAsync(_invoiceId, CancellationToken.None);

        completedAt.Should().Be(cbc.VerifiedAt);
        completedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task GetTestsCompletedAtAsync_ForAnInvoiceWithNoLabOrder_IsNull()
    {
        var completedAt = await _sut.GetTestsCompletedAtAsync(Guid.NewGuid(), CancellationToken.None);

        completedAt.Should().BeNull();
    }
}
