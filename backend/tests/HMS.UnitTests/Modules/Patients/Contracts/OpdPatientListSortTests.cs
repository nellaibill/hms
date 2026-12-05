using FluentAssertions;
using HMS.Modules.Patients.Contracts;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Contracts;

public class OpdPatientListSortTests
{
    [Theory]
    [InlineData("appointmentTime")]
    [InlineData("AppointmentTime")]
    [InlineData(" appointmenttime ")]
    public void IsOldestFirst_is_true_for_the_ascending_appointment_sort(string sort)
    {
        OpdPatientListSort.IsOldestFirst(sort).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-appointmentTime")]
    [InlineData("patientName")]
    public void IsOldestFirst_keeps_newest_first_for_anything_else(string? sort)
    {
        OpdPatientListSort.IsOldestFirst(sort).Should().BeFalse();
    }
}
