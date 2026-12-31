using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.DischargeSummary.Application;

public class DischargeSummaryEditRuleTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    private static bool CanEdit(string finalizedAtUtc, bool canEditAnyDay = false)
        => DischargeSummaryEditRule.CanEdit(
            DischargeSummaryStatus.Finalized,
            DateTime.Parse(finalizedAtUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal),
            canEditAnyDay,
            Today);

    [Fact]
    public void Draft_CanAlwaysBeEdited()
        => DischargeSummaryEditRule.CanEdit(DischargeSummaryStatus.Draft, null, canEditAnyDay: false, Today).Should().BeTrue();

    /// <summary>The hospital's day, not the UTC one: midnight in India is 18:30 UTC.</summary>
    [Theory]
    [InlineData("2026-12-27T18:29:59Z", false)]
    [InlineData("2026-12-27T18:30:00Z", true)]
    [InlineData("2026-12-28T18:29:59Z", true)]
    public void Finalized_IsOpenUntilTheEndOfTheHospitalsDay(string finalizedAtUtc, bool expected)
    {
        CanEdit(finalizedAtUtc).Should().Be(expected);
        CanEdit(finalizedAtUtc, canEditAnyDay: true).Should().BeTrue();
    }
}
