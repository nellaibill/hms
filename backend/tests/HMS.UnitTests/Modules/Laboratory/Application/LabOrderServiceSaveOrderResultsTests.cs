using FluentAssertions;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Application.Validators;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using HMS.Modules.Masters.Application;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Application;

/// <summary>ADR-206 / ADR-207: one save for every line of a result form (e.g. all of a Liver
/// Function Test's items), all or nothing; saved items are complete.</summary>
public class LabOrderServiceSaveOrderResultsTests
{
    private readonly ILabOrderRepository _repository = Substitute.For<ILabOrderRepository>();
    private readonly LabOrderService _sut;

    public LabOrderServiceSaveOrderResultsTests()
    {
        _sut = new LabOrderService(
            _repository,
            Substitute.For<ILabOrderNumberGenerator>(),
            Substitute.For<IDiagnosticServiceService>(),
            Substitute.For<IDiagnosticPackageService>(),
            Substitute.For<ILabBillLookup>(),
            Substitute.For<ILogger<LabOrderService>>());
    }

    private static LabOrder BuildLftOrder()
    {
        var packageId = Guid.NewGuid();
        LabOrderItemSpec Spec(string name) => new(Guid.NewGuid(), packageId, name, Guid.NewGuid(), null, null, null);
        return LabOrder.Create(
            "LAB-2026-000001", Guid.NewGuid(), Guid.NewGuid(), "Selvi Pandian", "41001", Guid.NewGuid(), "OP",
            [Spec("S G O T"), Spec("S G P T")],
            createdBy: null);
    }

    private static SaveItemResultsRequest Entry(Guid itemId, string name, string value) => new()
    {
        ItemId = itemId,
        SampleType = LabSampleType.Serum,
        Parameters = [new ResultParameterRequest { ParameterName = name, ResultValue = value, Unit = "U/L", ReferenceRange = "5 - 40", Flag = LabResultFlag.Normal }],
    };

    [Fact]
    public async Task SaveOrderResultsAsync_SavesEveryItemOnceAndReturnsTheOrder()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        var sgpt = order.Items.Single(i => i.TestName == "S G P T");

        var result = await _sut.SaveOrderResultsAsync(
            order.Id,
            new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32"), Entry(sgpt.Id, "SGPT (ALT)", "28")] },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Should().OnlyContain(i => i.Status == LabOrderItemStatus.Verified);
        result.Value.OverallStatus.Should().Be(LabOrderStatus.Verified);
        sgot.Parameters.Single().ResultValue.Should().Be("32");
        sgpt.Parameters.Single().ResultValue.Should().Be("28");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveOrderResultsAsync_LeavesItemsThatAreNotInTheRequestAlone()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        var sgpt = order.Items.Single(i => i.TestName == "S G P T");

        await _sut.SaveOrderResultsAsync(order.Id, new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32")] }, null, CancellationToken.None);

        sgpt.Status.Should().Be(LabOrderItemStatus.PendingCollection);
        sgpt.Events.Select(e => e.EventType).Should().Equal(LabOrderItemEventType.Created);
    }

    [Fact]
    public async Task SaveOrderResultsAsync_WhenTheOrderIsMissing_ReturnsOrderNotFound()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((LabOrder?)null);

        var result = await _sut.SaveOrderResultsAsync(Guid.NewGuid(), new SaveOrderResultsRequest { Items = [Entry(Guid.NewGuid(), "SGOT (AST)", "32")] }, null, CancellationToken.None);

        result.ErrorCode.Should().Be(LaboratoryErrorCodes.OrderNotFound);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveOrderResultsAsync_WhenAnItemIsNotOnTheOrder_ReturnsItemNotFoundAndTouchesNothing()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");

        var result = await _sut.SaveOrderResultsAsync(
            order.Id,
            new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32"), Entry(Guid.NewGuid(), "SGPT (ALT)", "28")] },
            null,
            CancellationToken.None);

        result.ErrorCode.Should().Be(LaboratoryErrorCodes.ItemNotFound);
        sgot.Status.Should().Be(LabOrderItemStatus.PendingCollection);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveOrderResultsAsync_WhenOneItemCannotBeCompleted_SavesNothing()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        var sgpt = order.Items.Single(i => i.TestName == "S G P T");

        // No result lines (the validator stops this at the endpoint; the domain refuses it too).
        var result = await _sut.SaveOrderResultsAsync(
            order.Id,
            new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32"), new SaveItemResultsRequest { ItemId = sgpt.Id }] },
            null,
            CancellationToken.None);

        result.ErrorCode.Should().Be(LaboratoryErrorCodes.InvalidStatusTransition);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveOrderResultsAsync_OnAlreadyEnteredItems_EditsThem()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        await _sut.SaveOrderResultsAsync(order.Id, new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32")] }, null, CancellationToken.None);

        var result = await _sut.SaveOrderResultsAsync(order.Id, new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "45")] }, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        sgot.Status.Should().Be(LabOrderItemStatus.Verified);
        sgot.Parameters.Single().ResultValue.Should().Be("45");
    }

    /// <summary>ADR-270: the lab report's Report Generation Time.</summary>
    [Fact]
    public async Task SaveOrderResultsAsync_RecordsWhenResultsWereSaved_AndASaveAgainMovesItOn()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        order.ResultsSavedAt.Should().BeNull();

        var before = DateTime.UtcNow;
        var first = await _sut.SaveOrderResultsAsync(order.Id, new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32")] }, null, CancellationToken.None);

        first.Value!.ResultsSavedAt.Should().NotBeNull().And.BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow);
        var firstSavedAt = first.Value.ResultsSavedAt!.Value;

        await Task.Delay(5);
        var second = await _sut.SaveOrderResultsAsync(order.Id, new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "45")] }, null, CancellationToken.None);

        second.Value!.ResultsSavedAt.Should().BeAfter(firstSavedAt);
        order.ResultsSavedAt.Should().Be(second.Value.ResultsSavedAt);
    }

    [Fact]
    public async Task SaveOrderResultsAsync_WhenNothingIsSaved_LeavesTheSavedTimeAlone()
    {
        var order = BuildLftOrder();
        _repository.GetByIdAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        var sgot = order.Items.Single(i => i.TestName == "S G O T");
        var sgpt = order.Items.Single(i => i.TestName == "S G P T");

        await _sut.SaveOrderResultsAsync(
            order.Id,
            new SaveOrderResultsRequest { Items = [Entry(sgot.Id, "SGOT (AST)", "32"), new SaveItemResultsRequest { ItemId = sgpt.Id }] },
            null,
            CancellationToken.None);

        order.ResultsSavedAt.Should().BeNull();
    }

    [Fact]
    public void Validator_RejectsAnEmptyRequest_ARepeatedItem_AndAnItemWithNoLines()
    {
        var validator = new SaveOrderResultsRequestValidator();
        var itemId = Guid.NewGuid();

        validator.Validate(new SaveOrderResultsRequest()).IsValid.Should().BeFalse();
        validator.Validate(new SaveOrderResultsRequest { Items = [Entry(itemId, "SGOT (AST)", "32"), Entry(itemId, "SGOT (AST)", "33")] }).IsValid.Should().BeFalse();
        validator.Validate(new SaveOrderResultsRequest { Items = [new SaveItemResultsRequest { ItemId = itemId }] }).IsValid.Should().BeFalse();
        validator.Validate(new SaveOrderResultsRequest { Items = [Entry(itemId, "SGOT (AST)", " ")] }).IsValid.Should().BeFalse();
        validator.Validate(new SaveOrderResultsRequest { Items = [Entry(itemId, "SGOT (AST)", "32")] }).IsValid.Should().BeTrue();
    }
}
