using FluentAssertions;
using HMS.Shared.Kernel;
using Xunit;

namespace HMS.UnitTests.Shared;

// ADR-173: the year in a UHID, OP No/IP No, Adm No, invoice or lab order number is the year in
// India when it was issued. The UTC year still says the old year until 5:30 AM IST on 1 January.
public class DocumentNumberTests
{
    [Theory]
    [InlineData(2026, 12, 31, 18, 29, "P-2026-040123")] // 11:59 PM IST, 31 Dec 2026
    [InlineData(2026, 12, 31, 18, 30, "P-2027-040123")] // 12:00 AM IST, 1 Jan 2027
    [InlineData(2026, 12, 31, 23, 59, "P-2027-040123")] // 5:29 AM IST, 1 Jan 2027 — UTC still says 2026
    [InlineData(2027, 1, 1, 0, 0, "P-2027-040123")]
    public void Format_UsesTheIndianYear_NotTheUtcYear(int y, int mo, int d, int h, int mi, string expected)
    {
        DocumentNumber.Format("P", 40123, new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc))
            .Should().Be(expected);
    }

    [Theory]
    [InlineData("OP", 45, "OP-2026-000045")]
    [InlineData("IP", 12, "IP-2026-000012")]
    [InlineData("ADM", 7, "ADM-2026-000007")]
    [InlineData("INV", 255, "INV-2026-000255")]
    [InlineData("LAB", 1, "LAB-2026-000001")]
    [InlineData("P", 1234567, "P-2026-1234567")] // past six digits it simply grows
    public void Format_IsPrefixYearAndSixDigitSequence(string prefix, long sequence, string expected)
    {
        DocumentNumber.Format(prefix, sequence, new DateTime(2026, 12, 3, 6, 0, 0, DateTimeKind.Utc))
            .Should().Be(expected);
    }

    [Fact]
    public void Format_WithoutAnInstant_UsesTodaysIndianYear()
    {
        DocumentNumber.Format("INV", 1).Should().Be($"INV-{HospitalTimeZone.Today.Year}-000001");
    }
}
