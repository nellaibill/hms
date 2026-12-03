using FluentAssertions;
using HMS.Shared.Kernel;
using Xunit;

namespace HMS.UnitTests.Shared;

// ADR-173: the year in a UHID, OP No/IP No, Adm No, invoice, lab or pharmacy number is the year
// in India when it was issued (the UTC year still says the old year until 5:30 AM IST on
// 1 January), and the running number has no leading zeros and no fixed width.
public class DocumentNumberTests
{
    [Theory]
    [InlineData(2026, 12, 31, 18, 29, "P-2026-40123")] // 11:59 PM IST, 31 Dec 2026
    [InlineData(2026, 12, 31, 18, 30, "P-2027-40123")] // 12:00 AM IST, 1 Jan 2027
    [InlineData(2026, 12, 31, 23, 59, "P-2027-40123")] // 5:29 AM IST, 1 Jan 2027 — UTC still says 2026
    [InlineData(2027, 1, 1, 0, 0, "P-2027-40123")]
    public void Format_UsesTheIndianYear_NotTheUtcYear(int y, int mo, int d, int h, int mi, string expected)
    {
        DocumentNumber.Format("P", 40123, new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc))
            .Should().Be(expected);
    }

    [Theory]
    [InlineData("P", 51, "P-2026-51")]
    [InlineData("P", 40051, "P-2026-40051")]
    [InlineData("P", 100000, "P-2026-100000")] // one lakh
    [InlineData("P", 1234567, "P-2026-1234567")] // no six-digit limit
    [InlineData("OP", 45, "OP-2026-45")]
    [InlineData("IP", 12, "IP-2026-12")]
    [InlineData("ADM", 7, "ADM-2026-7")]
    [InlineData("INV", 255, "INV-2026-255")]
    [InlineData("LAB", 1, "LAB-2026-1")]
    [InlineData("PH", 1239, "PH-2026-1239")]
    public void Format_IsPrefixYearAndTheNumberWithoutLeadingZeros(string prefix, long sequence, string expected)
    {
        DocumentNumber.Format(prefix, sequence, new DateTime(2026, 12, 3, 6, 0, 0, DateTimeKind.Utc))
            .Should().Be(expected);
    }

    [Fact]
    public void Format_WithoutAnInstant_UsesTodaysIndianYear()
    {
        DocumentNumber.Format("INV", 1).Should().Be($"INV-{HospitalTimeZone.Today.Year}-1");
    }
}
