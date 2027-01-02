using FluentAssertions;
using HMS.Modules.IPD.Application;
using Xunit;

namespace HMS.UnitTests.Modules.IPD.Application;

public class AdvanceEditRuleTests
{
    // 1 January 2027, 11:45 PM in India (UTC+5:30).
    private static readonly DateTime TakenAt = new(2027, 1, 1, 18, 15, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("2027-01-01", false, false, true)] // the hospital day it was taken
    [InlineData("2027-01-02", false, false, false)] // past midnight in India
    [InlineData("2027-01-02", true, false, true)] // any-day right
    [InlineData("2027-01-01", false, true, false)] // final bill made
    [InlineData("2027-01-02", true, true, false)] // final bill made, any-day right
    public void BlockReason_AllowsTheDayItWasTakenOrTheAnyDayRightUntilTheFinalBill(string today, bool canEditAnyDay, bool isFinalBillMade, bool canEdit)
    {
        var reason = AdvanceEditRule.BlockReason(TakenAt, isFinalBillMade, canEditAnyDay, DateOnly.Parse(today));

        (reason is null).Should().Be(canEdit);
    }
}
