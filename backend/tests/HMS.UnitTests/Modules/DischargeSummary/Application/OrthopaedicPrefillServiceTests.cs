using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Application.Mapping;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.OpdConsultation.Application;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.DischargeSummary.Application;

public class OrthopaedicPrefillServiceTests
{
    private static readonly DateTime AdmittedAt = new(2026, 12, 20, 5, 0, 0, DateTimeKind.Utc);

    private readonly IVitalsReadingService _vitals = Substitute.For<IVitalsReadingService>();
    private readonly IDoctorOrderService _orders = Substitute.For<IDoctorOrderService>();
    private readonly IOpdConsultationService _opd = Substitute.For<IOpdConsultationService>();
    private readonly IPatientVisitService _visits = Substitute.For<IPatientVisitService>();
    private readonly OrthopaedicPrefillService _sut;

    private readonly AdmissionResponse _admission = new()
    {
        Id = Guid.NewGuid(),
        PatientId = Guid.NewGuid(),
        DepartmentId = Guid.NewGuid(),
        VisitId = Guid.NewGuid(),
        AdmissionDateTime = AdmittedAt,
        ReasonForAdmission = "Fall at home",
        DischargeNotes = "Mobilised with a walker from day 2",
        FollowUpAdvice = "Review after 2 weeks",
    };

    public OrthopaedicPrefillServiceTests()
    {
        _sut = new OrthopaedicPrefillService(_vitals, _orders, _opd, _visits);
        VitalsAre();
        OrdersAre();
        ConsultationsAre();
        VisitIs(new PatientVisitResponse());
    }

    private void VitalsAre(params VitalsReadingResponse[] readings)
        => _vitals.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<VitalsReadingResponse>>.Success(readings));

    private void OrdersAre(params DoctorOrderResponse[] orders)
        => _orders.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<DoctorOrderResponse>>.Success(orders));

    private void ConsultationsAre(params OpdConsultationDetailResponse[] consultations)
        => _opd.GetByPatientIdAsync(_admission.PatientId, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<OpdConsultationDetailResponse>>.Success(consultations));

    private void VisitIs(PatientVisitResponse visit)
        => _visits.GetByIdAsync(_admission.PatientId, _admission.VisitId!.Value, Arg.Any<CancellationToken>()).Returns(Result<PatientVisitResponse>.Success(visit));

    private OpdConsultationDetailResponse Consultation(DateTime at, string complaints, Guid? departmentId = null) => new()
    {
        Header = new OpdConsultationHeader { AppointmentTime = at, DepartmentId = departmentId ?? _admission.DepartmentId },
        Note = new OpdConsultationNoteResponse
        {
            PresentingComplaints = complaints,
            ClinicalHistory = "Slipped in the bathroom",
            ExaminationFindings = "Right hip tender",
            HeightCm = 158,
            PulseRate = 90,
            BloodPressure = "140/90",
        },
    };

    [Fact]
    public async Task BuildAsync_WithOnlyTheAdmission_LeavesTheRestBlank()
    {
        var prefill = await _sut.BuildAsync(_admission, CancellationToken.None);

        prefill.ChiefComplaints.Should().Be("Fall at home");
        prefill.CourseInHospital.Should().Be("Mobilised with a walker from day 2");
        prefill.ReviewInstructions.Should().Be("Review after 2 weeks");
        prefill.ReportHeaderJson.Should().BeNull();
        prefill.ProceduresDone.Should().BeNull();
        prefill.HistoryOfPresentingIllness.Should().BeNull();
        prefill.GeneralExamination.Should().BeNull();
        prefill.PulseRate.Should().BeNull();
        prefill.BloodPressure.Should().BeNull();
    }

    [Fact]
    public async Task BuildAsync_TakesTheLatestOpdConsultationBeforeTheAdmissionInTheSameDepartment()
    {
        ConsultationsAre(
            Consultation(AdmittedAt.AddDays(-30), "Older complaint"),
            Consultation(AdmittedAt.AddDays(-1), "Pain in the right hip"),
            Consultation(AdmittedAt.AddHours(-2), "Chest pain", departmentId: Guid.NewGuid()),
            Consultation(AdmittedAt.AddDays(5), "Follow-up"));

        var prefill = await _sut.BuildAsync(_admission, CancellationToken.None);

        prefill.ChiefComplaints.Should().Be("Pain in the right hip");
        prefill.HistoryOfPresentingIllness.Should().Be("Slipped in the bathroom");
        prefill.GeneralExamination.Should().Be("Right hip tender");
        prefill.HeightCm.Should().Be(158);
        prefill.PulseRate.Should().Be(90);
        prefill.BloodPressure.Should().Be("140/90");
    }

    [Fact]
    public async Task BuildAsync_IgnoresAnOldConsultation()
    {
        ConsultationsAre(Consultation(AdmittedAt.AddDays(-OrthopaedicPrefillService.OpdConsultationMaxAgeDays - 1), "Old knee pain"));

        (await _sut.BuildAsync(_admission, CancellationToken.None)).ChiefComplaints.Should().Be("Fall at home");
    }

    [Fact]
    public async Task BuildAsync_TakesVitalsFromOneReading_AndHeightAndWeightFromAny()
    {
        ConsultationsAre(Consultation(AdmittedAt.AddDays(-1), "Pain"));
        VitalsAre(
            new VitalsReadingResponse { RecordedAt = AdmittedAt, HeightCm = 160, WeightKg = 62, PulseRate = 96, BloodPressureSystolic = 150, BloodPressureDiastolic = 90 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(3), PulseRate = 78, RespiratoryRate = 18, TemperatureF = 98.4m, SpO2Percent = 99 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(4), Notes = "Patient asleep" });

        var prefill = await _sut.BuildAsync(_admission, CancellationToken.None);

        prefill.HeightCm.Should().Be(160);
        prefill.WeightKg.Should().Be(62);
        prefill.PulseRate.Should().Be(78);
        prefill.RespiratoryRate.Should().Be(18);
        prefill.TemperatureF.Should().Be(98.4m);
        prefill.SpO2Percent.Should().Be(99);
        prefill.BloodPressure.Should().BeNull("that reading had none, and another day's isn't mixed in");
    }

    [Fact]
    public async Task BuildAsync_ListsOnlyCompletedProcedures()
    {
        OrdersAre(
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Completed, Description = "Closed reduction", CompletedAt = AdmittedAt.AddDays(2) },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Completed, Description = "Skin traction", CompletedAt = AdmittedAt },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Ordered, Description = "Arthroscopy" },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Radiology, Status = DoctorOrderStatus.Completed, Description = "X-ray hip" });

        (await _sut.BuildAsync(_admission, CancellationToken.None)).ProceduresDone.Should().Be("Skin traction\nClosed reduction");
    }

    [Theory]
    [InlineData(ReferralSource.Doctor, "Dr. Selvakumar")]
    [InlineData(ReferralSource.Ambulance, null)]
    public async Task BuildAsync_NamesTheReferrerOnlyWhenADoctor(ReferralSource referredBy, string? expected)
    {
        VisitIs(new PatientVisitResponse { IsReferred = true, ReferredBy = referredBy, ReferralName = "Dr. Selvakumar" });

        var prefill = await _sut.BuildAsync(_admission, CancellationToken.None);

        ReportHeaderSerializer.Deserialize(prefill.ReportHeaderJson).ReferralDoctor.Should().Be(expected);
    }

    [Fact]
    public async Task BuildAsync_LeavesOutTextTooLongForItsField_RatherThanCuttingIt()
    {
        var consultation = Consultation(AdmittedAt.AddDays(-1), "Pain");
        ConsultationsAre(consultation with { Note = consultation.Note with { ExaminationFindings = new string('x', 2001) } });

        (await _sut.BuildAsync(_admission, CancellationToken.None)).GeneralExamination.Should().BeNull();
    }
}
