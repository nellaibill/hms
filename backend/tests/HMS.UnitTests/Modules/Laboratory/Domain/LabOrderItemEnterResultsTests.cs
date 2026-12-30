using FluentAssertions;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Domain;

/// <summary>ADR-206 / ADR-207: results entered straight against a billed test complete it, with
/// no separate collect / receive / process / verify clicks, and can be edited at any time.</summary>
public class LabOrderItemEnterResultsTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    private static LabOrderItem BuildItem()
    {
        var spec = new LabOrderItemSpec(Guid.NewGuid(), null, "S G O T", Guid.NewGuid(), null, null, null);
        var order = LabOrder.Create("LAB-2026-000001", Guid.NewGuid(), Guid.NewGuid(), "Selvi Pandian", "41001", Guid.NewGuid(), "OP", [spec], createdBy: null);
        return order.Items.Single();
    }

    private static IReadOnlyList<LabResultParameterSpec> Sgot(string value = "32") =>
        [new LabResultParameterSpec("SGOT (AST)", value, "U/L", "5 - 40", LabResultFlag.Normal, null)];

    [Fact]
    public void EnterResults_OnAPendingCollectionItem_RunsEveryStepAndEndsVerified()
    {
        var item = BuildItem();

        item.EnterResults(Sgot(), LabSampleType.Serum, Actor);

        item.Status.Should().Be(LabOrderItemStatus.Verified);
        item.SampleType.Should().Be(LabSampleType.Serum);
        item.CollectedBy.Should().Be(Actor);
        item.VerifiedBy.Should().Be(Actor);
        item.Parameters.Should().ContainSingle(p => p.ParameterName == "SGOT (AST)" && p.ResultValue == "32");
        item.Events.Select(e => e.EventType).Should().Equal(
            LabOrderItemEventType.Created,
            LabOrderItemEventType.SampleCollected,
            LabOrderItemEventType.SampleReceived,
            LabOrderItemEventType.ProcessingStarted,
            LabOrderItemEventType.ResultDraftSaved,
            LabOrderItemEventType.SubmittedForVerification,
            LabOrderItemEventType.Verified);
    }

    [Fact]
    public void EnterResults_WithNoSampleType_RecordsOther()
    {
        var item = BuildItem();

        item.EnterResults(Sgot(), sampleType: null, Actor);

        item.SampleType.Should().Be(LabSampleType.Other);
    }

    [Fact]
    public void EnterResults_OnACollectedItem_KeepsItsSampleTypeAndSkipsCollection()
    {
        var item = BuildItem();
        item.CollectSample(LabSampleType.Blood, "OP counter", null, null, Actor);

        item.EnterResults(Sgot(), LabSampleType.Serum, Actor);

        item.Status.Should().Be(LabOrderItemStatus.Verified);
        item.SampleType.Should().Be(LabSampleType.Blood);
        item.Events.Count(e => e.EventType == LabOrderItemEventType.SampleCollected).Should().Be(1);
    }

    [Fact]
    public void EnterResults_OnAVerifiedItem_ReplacesTheValuesAndRecordsAnEdit()
    {
        var item = BuildItem();
        item.EnterResults(Sgot("32"), LabSampleType.Serum, Actor);
        var eventsBefore = item.Events.Count;

        item.EnterResults(Sgot("48"), LabSampleType.Serum, Actor);

        item.Status.Should().Be(LabOrderItemStatus.Verified);
        item.Parameters.Should().ContainSingle().Which.ResultValue.Should().Be("48");
        item.Events.Should().HaveCount(eventsBefore + 1);
        item.Events.Last().EventType.Should().Be(LabOrderItemEventType.ResultsEdited);
    }

    [Fact]
    public void EnterResults_OnAnItemAwaitingVerification_ReplacesTheSubmittedValuesAndVerifies()
    {
        var item = BuildItem();
        item.CollectSample(LabSampleType.Serum, null, null, null, Actor);
        item.ReceiveSample(Actor);
        item.StartProcessing(Actor);
        item.SaveResultDraft(Sgot("32"), Actor);
        item.SubmitForVerification(Actor);

        item.EnterResults(Sgot("50"), LabSampleType.Serum, Actor);

        item.Status.Should().Be(LabOrderItemStatus.Verified);
        item.Parameters.Should().ContainSingle().Which.ResultValue.Should().Be("50");
    }

    [Fact]
    public void EnterResults_OnARejectedSample_PutsItBackForRecollectionThenCompletesIt()
    {
        var item = BuildItem();
        item.CollectSample(LabSampleType.Blood, null, null, null, Actor);
        item.RejectSample(LabSampleRejectionReason.InsufficientSample, null, Actor);

        item.EnterResults(Sgot(), LabSampleType.Serum, Actor);

        item.Status.Should().Be(LabOrderItemStatus.Verified);
        item.RejectionReason.Should().BeNull();
        item.Events.Should().Contain(e => e.EventType == LabOrderItemEventType.RecollectionRequested);
    }

    [Fact]
    public void EnterResults_WithNoLines_IsRefusedBeforeVerification()
    {
        var item = BuildItem();

        var act = () => item.EnterResults([], LabSampleType.Serum, Actor);

        act.Should().Throw<InvalidOperationException>();
        item.Status.Should().NotBe(LabOrderItemStatus.Verified);
    }
}
