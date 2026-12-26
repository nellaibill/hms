using FluentAssertions;
using HMS.Modules.Masters.Domain;
using Xunit;

namespace HMS.UnitTests.Modules.Masters.Domain;

/// <summary>ADR-277: the hospital's rule for a consultant's default short name.</summary>
public class ConsultantShortNameTests
{
    [Theory]
    // An initial: the initial, then the first letter of the first name.
    [InlineData("Dr. S. Meena", "SM")]
    [InlineData("Dr. S. Meena, M.D (OBG)", "SM")]
    [InlineData("Dr. S. Karthikeyan (Ortho)", "SK")]
    [InlineData("Dr. K. Bala Ganesh, M.D., D.M (Cardio)", "KB")]
    [InlineData("Dr.S.Meena", "SM")]
    [InlineData("Dr S Meena", "SM")]
    [InlineData("S. Meena", "SM")]
    [InlineData("Prof. Dr. C. Ravikumar, M.S (ENT)", "CR")]
    [InlineData("dr. l. madhavi", "LM")]
    // More than one: the first initial, so it is still two letters.
    [InlineData("Dr. K.S. Ramesh", "KR")]
    [InlineData("Dr. K. S. Ramesh", "KR")]
    // Written after the name.
    [InlineData("Dr. Meena S", "SM")]
    [InlineData("Dr. Meena S.", "SM")]
    // No initial: the first two letters of the first name.
    [InlineData("Dr. Arun Kumar", "AR")]
    [InlineData("Dr.Balaganesh", "BA")]
    [InlineData("Dr. Vinolin Nivetha", "VI")]
    [InlineData("  Govindarajan  ", "GO")]
    // A degree with no comma before it is not an initial.
    [InlineData("Dr. Arun Kumar M.D", "AR")]
    [InlineData("Dr. Arun Kumar M.B.B.S.", "AR")]
    [InlineData("Dr. S. Arun Kumar M.D", "SA")]
    // Nothing else to go by.
    [InlineData("Dr. A", "A")]
    [InlineData("Dr. A. K", "AK")]
    [InlineData("Dr.", "")]
    public void DefaultFor_FollowsTheHospitalsRule(string name, string expected)
        => ConsultantShortName.DefaultFor(name).Should().Be(expected);
}
