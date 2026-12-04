using FluentAssertions;
using HMS.Modules.Patients.Infrastructure;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Infrastructure;

/// <summary>ADR-187: where a new hospital's patient registrations start.</summary>
public class FirstRegisteredUhidTests
{
    [Theory]
    [InlineData(40000, 41001)] // the default imported range: registrations start at 41001
    [InlineData(10000, 41001)] // a smaller imported range still starts at 41001
    [InlineData(41000, 41001)] // the range ends at 41000: 41001 either way
    [InlineData(41001, 41002)] // the range goes past 41000: right after it
    [InlineData(50000, 50001)] // a larger range: right after it
    public void Starts_at_41001_or_right_after_the_imported_range(int importedPatientCapacity, long expected)
    {
        PatientsDbContext.FirstRegisteredUhidFor(importedPatientCapacity).Should().Be(expected);
    }
}
