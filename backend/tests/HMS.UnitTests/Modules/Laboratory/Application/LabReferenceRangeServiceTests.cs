using System.Text.Json;
using FluentAssertions;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Application;

/// <summary>ADR-208: the lab's own reference ranges, one settings row per hospital.</summary>
public class LabReferenceRangeServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ILabSettingsRepository _repository = Substitute.For<ILabSettingsRepository>();
    private readonly LabReferenceRangeService _sut;

    public LabReferenceRangeServiceTests()
    {
        _sut = new LabReferenceRangeService(_repository, Substitute.For<ILogger<LabReferenceRangeService>>());
    }

    [Fact]
    public async Task Get_ReturnsNoEntries_UntilTheRangesAreFirstSaved()
    {
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns((LabSettings?)null);

        var result = await _sut.GetAsync(CancellationToken.None);

        result.Entries.Should().BeEmpty();
        result.SavedAt.Should().BeNull();
    }

    [Fact]
    public async Task Get_ReturnsTheSavedEntries()
    {
        var saved = new LabReferenceRangesRequest
        {
            Entries = [new LabReferenceRangeEntry { Key = "line:sgot", All = new LabRangeBounds { Low = "5", High = "35" } }],
        };
        var settings = LabSettings.Create(JsonSerializer.Serialize(saved, JsonOptions), createdBy: null);
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns(settings);

        var result = await _sut.GetAsync(CancellationToken.None);

        result.Entries.Should().ContainSingle().Which.Should().BeEquivalentTo(saved.Entries[0]);
        result.SavedAt.Should().Be(settings.CreatedAt);
    }

    [Fact]
    public async Task Get_ReturnsNoEntries_WhenTheStoredRowNoLongerParses()
    {
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns(LabSettings.Create("{\"entries\": 5}", createdBy: null));

        var result = await _sut.GetAsync(CancellationToken.None);

        result.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_AddsTheSettingsRow_WhenNoneExists()
    {
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns((LabSettings?)null);
        var actorId = Guid.NewGuid();

        var result = await _sut.UpdateAsync(
            new LabReferenceRangesRequest { Entries = [new LabReferenceRangeEntry { Key = "line:alp", Male = new LabRangeBounds { Low = "40", High = "129" } }] },
            actorId,
            CancellationToken.None);

        await _repository.Received(1).AddAsync(
            Arg.Is<LabSettings>(s => s.CreatedBy == actorId && s.ReferenceRangesJson.Contains("\"line:alp\"")),
            Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        result.Entries.Should().ContainSingle().Which.Male!.High.Should().Be("129");
        result.SavedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Update_ReplacesTheEntriesOnTheExistingRow()
    {
        var settings = LabSettings.Create("{\"entries\":[{\"key\":\"line:sgot\",\"text\":\"old\"}]}", createdBy: null);
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns(settings);
        var actorId = Guid.NewGuid();

        await _sut.UpdateAsync(
            new LabReferenceRangesRequest { Entries = [new LabReferenceRangeEntry { Key = "line:sgpt", All = new LabRangeBounds { Low = "5", High = "40" } }] },
            actorId,
            CancellationToken.None);

        await _repository.DidNotReceive().AddAsync(Arg.Any<LabSettings>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        settings.UpdatedBy.Should().Be(actorId);
        settings.ReferenceRangesJson.Should().Contain("line:sgpt").And.NotContain("line:sgot");
    }

    [Fact]
    public async Task Update_TrimsValues_AndLeavesOutBlankValuesAndEmptyLines()
    {
        _repository.GetAsync(Arg.Any<CancellationToken>()).Returns((LabSettings?)null);

        var result = await _sut.UpdateAsync(
            new LabReferenceRangesRequest
            {
                Entries =
                [
                    new LabReferenceRangeEntry
                    {
                        Key = " service:7d0f1c2e-0000-4000-8000-000000000001 ",
                        Unit = " g/dl ",
                        All = new LabRangeBounds { Low = " 12.0 ", High = "15.0" },
                        Male = new LabRangeBounds { Low = " ", High = "" },
                        Text = "  ",
                    },
                    new LabReferenceRangeEntry { Key = "line:tbil", Unit = " ", All = new LabRangeBounds() },
                ],
            },
            actorId: null,
            CancellationToken.None);

        result.Entries.Should().ContainSingle().Which.Should().BeEquivalentTo(new LabReferenceRangeEntry
        {
            Key = "service:7d0f1c2e-0000-4000-8000-000000000001",
            Unit = "g/dl",
            All = new LabRangeBounds { Low = "12.0", High = "15.0" },
        });
    }
}
