using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.DischargeSummary.Application;

public class DischargeSummaryTemplateResolverTests
{
    private readonly IAdmissionService _admissionService = Substitute.For<IAdmissionService>();
    private readonly IDepartmentService _departmentService = Substitute.For<IDepartmentService>();
    private readonly DischargeSummaryTemplateResolver _sut;
    private readonly Guid _departmentId = Guid.NewGuid();

    public DischargeSummaryTemplateResolverTests() => _sut = new DischargeSummaryTemplateResolver(_admissionService, _departmentService);

    private void DepartmentIs(string code, string name)
        => _departmentService.GetByIdAsync(_departmentId, Arg.Any<CancellationToken>())
            .Returns(Result<DepartmentResponse>.Success(new DepartmentResponse { Id = _departmentId, Code = code, Name = name }));

    [Theory]
    [InlineData("ORTHO", "Orthopaedics", DischargeSummaryTemplate.Orthopaedic)]
    [InlineData("D07", "Orthopedic Surgery", DischargeSummaryTemplate.Orthopaedic)]
    [InlineData("D08", "Paediatric orthopaedics", DischargeSummaryTemplate.Orthopaedic)]
    [InlineData("ORTHO", "Bone & Joint", DischargeSummaryTemplate.Orthopaedic)]
    [InlineData("DENT", "Orthodontics", DischargeSummaryTemplate.Standard)]
    [InlineData("GENSURG", "General Surgery", DischargeSummaryTemplate.Standard)]
    [InlineData("OBS", "Obstetrics", DischargeSummaryTemplate.Obstetrics)]
    [InlineData("OBGYN", "Obstetrics", DischargeSummaryTemplate.Obstetrics)]
    [InlineData("OBGYN", "Gynaecology", DischargeSummaryTemplate.Gynaecology)]
    [InlineData("D09", "Gynecology", DischargeSummaryTemplate.Gynaecology)]
    [InlineData("D10", "Gynae Oncology", DischargeSummaryTemplate.Gynaecology)]
    [InlineData("OBS", "Observation Ward", DischargeSummaryTemplate.Standard)]
    [InlineData("OBS", "Obs", DischargeSummaryTemplate.Standard)]
    [InlineData("BAR", "Obesity Clinic", DischargeSummaryTemplate.Standard)]
    [InlineData("GYM", "Physiotherapy & Gym", DischargeSummaryTemplate.Standard)]
    public async Task GetFormsForDepartmentAsync_GoesByTheDepartment(string code, string name, DischargeSummaryTemplate expected)
    {
        DepartmentIs(code, name);

        (await _sut.GetFormsForDepartmentAsync(_departmentId, CancellationToken.None)).Should().Equal(expected);
    }

    [Theory]
    [InlineData("OBGYN", "Obs & Gyn")]
    [InlineData("D11", "Obstetrics & Gynaecology")]
    [InlineData("D11", "Obstetrics and Gynecology")]
    [InlineData("D11", "OB/GYN")]
    [InlineData("D11", "OBG")]
    [InlineData("D11", "O & G")]
    [InlineData("OBGYN", "Women's Health")]
    public async Task GetFormsForDepartmentAsync_ForAJointDepartment_OffersBoth(string code, string name)
    {
        DepartmentIs(code, name);

        (await _sut.GetFormsForDepartmentAsync(_departmentId, CancellationToken.None))
            .Should().Equal(DischargeSummaryTemplate.Obstetrics, DischargeSummaryTemplate.Gynaecology);
    }

    [Fact]
    public async Task GetFormsForAdmissionAsync_UsesTheAdmissionsDepartment()
    {
        var admissionId = Guid.NewGuid();
        DepartmentIs("ORTHO", "Orthopaedics");
        _admissionService.GetByIdAsync(admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<AdmissionResponse>.Success(new AdmissionResponse { Id = admissionId, DepartmentId = _departmentId }));

        (await _sut.GetFormsForAdmissionAsync(admissionId, CancellationToken.None)).Should().Equal(DischargeSummaryTemplate.Orthopaedic);
    }

    [Fact]
    public async Task GetForms_WhenTheRecordIsGone_FallsBackToStandard()
    {
        _departmentService.GetByIdAsync(_departmentId, Arg.Any<CancellationToken>()).Returns(Result<DepartmentResponse>.Failure("MASTERS.NOT_FOUND", "gone"));
        _admissionService.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Result<AdmissionResponse>.Failure("IPD.NOT_FOUND", "gone"));

        (await _sut.GetFormsForDepartmentAsync(_departmentId, CancellationToken.None)).Should().Equal(DischargeSummaryTemplate.Standard);
        (await _sut.GetFormsForAdmissionAsync(Guid.NewGuid(), CancellationToken.None)).Should().Equal(DischargeSummaryTemplate.Standard);
    }
}
