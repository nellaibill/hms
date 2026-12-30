using FluentAssertions;
using HMS.Modules.Laboratory.Application.Validators;
using HMS.Modules.Laboratory.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Laboratory.Application;

/// <summary>ADR-208: what the Reference Ranges page may save.</summary>
public class LabReferenceRangesRequestValidatorTests
{
    private readonly LabReferenceRangesRequestValidator _sut = new();

    private static LabReferenceRangesRequest With(params LabReferenceRangeEntry[] entries) => new() { Entries = entries };

    [Fact]
    public void Accepts_RangesTheLabTypes()
    {
        var result = _sut.Validate(With(
            new LabReferenceRangeEntry { Key = "line:dbil", All = new LabRangeBounds { Low = "0.0", High = "0.3" } },
            new LabReferenceRangeEntry
            {
                Key = "line:alp",
                Male = new LabRangeBounds { Low = "40", High = "129" },
                Female = new LabRangeBounds { Low = "35", High = "104" },
                Child = new LabRangeBounds { Low = "100", High = "400" },
            },
            new LabReferenceRangeEntry { Key = "service:9b2d6a3c-1111-4222-8333-444455556666", All = new LabRangeBounds { High = "5" }, Unit = "mg/L" },
            new LabReferenceRangeEntry { Key = "service:9b2d6a3c-1111-4222-8333-444455556667", All = new LabRangeBounds { Low = "-2", High = "2" } },
            new LabReferenceRangeEntry { Key = "service:9b2d6a3c-1111-4222-8333-444455556668", Text = "Negative" }));

        result.IsValid.Should().BeTrue(string.Join("; ", result.Errors));
    }

    [Fact]
    public void Rejects_ALineSavedTwice()
    {
        var result = _sut.Validate(With(
            new LabReferenceRangeEntry { Key = "line:sgot", Text = "a" },
            new LabReferenceRangeEntry { Key = "LINE:SGOT", Text = "b" }));

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("sgot")]
    [InlineData("line:sg ot")]
    public void Rejects_AKeyThePageDoesNotMake(string key)
    {
        _sut.Validate(With(new LabReferenceRangeEntry { Key = key, Text = "a" })).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("5 - 40", null)]
    [InlineData("abc", "4")]
    [InlineData("1", "1.2.3")]
    public void Rejects_ARangeEndThatIsNotANumber(string? low, string? high)
    {
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:sgot", All = new LabRangeBounds { Low = low, High = high } }))
            .IsValid.Should().BeFalse();
    }

    [Fact]
    public void Rejects_LowAboveHigh_ForEveryRange()
    {
        var bounds = new LabRangeBounds { Low = "129", High = "40" };

        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:alp", All = bounds })).IsValid.Should().BeFalse();
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:alp", Male = bounds })).IsValid.Should().BeFalse();
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:alp", Female = bounds })).IsValid.Should().BeFalse();
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:alp", Child = bounds })).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Rejects_TooManyLines()
    {
        var entries = Enumerable.Range(0, LabReferenceRangesRequestValidator.MaxEntries + 1)
            .Select(i => new LabReferenceRangeEntry { Key = $"T:line{i}", Text = "x" })
            .ToArray();

        _sut.Validate(With(entries)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Rejects_AnOverlongUnitOrText()
    {
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:sgot", Unit = new string('u', 31) })).IsValid.Should().BeFalse();
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:sgot", Text = new string('t', 2001) })).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Accepts_APrintedTextOf2000Characters()
    {
        _sut.Validate(With(new LabReferenceRangeEntry { Key = "line:sgot", Text = new string('t', 2000) })).IsValid.Should().BeTrue();
    }
}
