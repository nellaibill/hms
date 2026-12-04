using FluentAssertions;
using HMS.Shared.Kernel;
using Xunit;

namespace HMS.UnitTests.Shared;

// ADR-182: a patient's name is kept with each word's first letter capital and the rest small.
// The expected values are what PostgreSQL's initcap returns for the same input (checked on
// PostgreSQL 18), since the NameCasePatientNames migrations rewrite stored names with it.
public class NameCaseTests
{
    [Theory]
    [InlineData("SUDALAIAMMAL", "Sudalaiammal")]
    [InlineData("esakki MUTHU", "Esakki Muthu")]
    [InlineData("s.KARTHIKEYAN", "S.Karthikeyan")]
    [InlineData("B/O MARIAMMAL", "B/O Mariammal")]
    [InlineData("o'BRIEN", "O'Brien")]
    [InlineData("mary-ANN", "Mary-Ann")]
    [InlineData("Mrs PETCHIAMMAL", "Mrs Petchiammal")]
    [InlineData("ravi2KUMAR", "Ravi2kumar")]
    [InlineData("ram/KUMAR(late)", "Ram/Kumar(Late)")]
    [InlineData("Kalaiselvi", "Kalaiselvi")]
    [InlineData("முருகன் KUMAR", "முருகன் Kumar")]
    [InlineData("", "")]
    public void Format_CapitalisesEachWordAndLowersTheRest(string input, string expected)
    {
        NameCase.Format(input).Should().Be(expected);
    }
}
