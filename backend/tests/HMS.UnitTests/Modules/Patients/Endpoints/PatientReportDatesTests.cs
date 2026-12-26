using System.Security.Claims;
using FluentAssertions;
using FluentValidation;
using HMS.Modules.Masters.Application;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Endpoints;
using HMS.Shared.Kernel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Endpoints;

/// <summary>ADR-281: Patient Reports' table, summary and Excel export show days before yesterday to an
/// Admin or a Super Admin only.</summary>
public class PatientReportDatesTests
{
    private static readonly DateTime TodayStart = HospitalTimeZone.TodayStartUtc;

    private readonly IPatientService _service = Substitute.For<IPatientService>();
    private readonly PatientsController _sut;
    private readonly List<PatientListQuery> _asked = [];

    public PatientReportDatesTests()
    {
        _service.GetReportPagedAsync(Arg.Do<PatientListQuery>(_asked.Add), Arg.Any<CancellationToken>()).Returns(new PagedResult<PatientReportRowResponse>([], 1, 50, 0));
        _service.GetReportSummaryAsync(Arg.Do<PatientListQuery>(_asked.Add), Arg.Any<CancellationToken>()).Returns(new PatientReportSummaryResponse());
        _service.GetReportExportRowsAsync(Arg.Do<PatientListQuery>(_asked.Add), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _sut = new PatientsController(
            _service,
            Substitute.For<IDepartmentService>(),
            Substitute.For<IValidator<CreatePatientRequest>>(),
            Substitute.For<IValidator<UpdatePatientRequest>>(),
            Substitute.For<IValidator<AddAllergyRequest>>(),
            Substitute.For<IValidator<AddEmergencyContactRequest>>(),
            NullLogger<PatientsController>.Instance);
    }

    private void SignInAs(string loginType, string roleName)
        => _sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("LoginType", loginType), new Claim("RoleName", roleName)], "Test")) },
        };

    private async Task AskAllThreeAsync(DateTime? from, DateTime? to)
    {
        await _sut.GetReportPaged(new PatientListQuery { From = from, To = to }, CancellationToken.None);
        await _sut.GetReportSummary(new PatientListQuery { From = from, To = to }, CancellationToken.None);
        await _sut.ExportReport(new PatientListQuery { From = from, To = to }, CancellationToken.None);
        _asked.Should().HaveCount(3);
    }

    [Fact]
    public async Task AReceptionistsMonth_StartsYesterday()
    {
        SignInAs("receptionist", "Receptionist");
        var to = TodayStart.AddDays(1).AddMilliseconds(-1);

        await AskAllThreeAsync(TodayStart.AddDays(-25), to);

        _asked.Should().OnlyContain(q => q.From == TodayStart.AddDays(-1) && q.To == to);
    }

    [Fact]
    public async Task AReceptionistsYesterdayAlone_StaysAsAsked()
    {
        SignInAs("receptionist", "Receptionist");
        var to = TodayStart.AddMilliseconds(-1);

        await AskAllThreeAsync(TodayStart.AddDays(-1), to);

        _asked.Should().OnlyContain(q => q.From == TodayStart.AddDays(-1) && q.To == to);
    }

    [Fact]
    public async Task AReceptionistsReportWithNoDates_IsYesterdayAndToday()
    {
        SignInAs("receptionist", "Receptionist");

        await AskAllThreeAsync(null, null);

        _asked.Should().OnlyContain(q => q.From == TodayStart.AddDays(-1) && q.To == TodayStart.AddDays(1));
    }

    [Theory]
    [InlineData("staff", "Admin")]
    [InlineData("superAdmin", "Super Admin")]
    public async Task AnAdminAndASuperAdmin_KeepTheDatesTheyAskFor(string loginType, string roleName)
    {
        SignInAs(loginType, roleName);

        await AskAllThreeAsync(TodayStart.AddDays(-25), TodayStart.AddDays(-5));

        _asked.Should().OnlyContain(q => q.From == TodayStart.AddDays(-25) && q.To == TodayStart.AddDays(-5));
    }
}
