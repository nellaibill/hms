using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Application.Mapping;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.OpdConsultation.Application;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.DischargeSummary.Application;

public class DischargeSummaryPrefillServiceTests
{
    private static readonly DateTime AdmittedAt = new(2026, 12, 20, 5, 0, 0, DateTimeKind.Utc);

    private readonly IVitalsReadingService _vitals = Substitute.For<IVitalsReadingService>();
    private readonly IDoctorOrderService _orders = Substitute.For<IDoctorOrderService>();
    private readonly IOpdConsultationService _opd = Substitute.For<IOpdConsultationService>();
    private readonly IPatientVisitService _visits = Substitute.For<IPatientVisitService>();
    private readonly IMedicationOrderService _medications = Substitute.For<IMedicationOrderService>();
    private readonly IIPDLabOrderService _labOrders = Substitute.For<IIPDLabOrderService>();
    private readonly DischargeSummaryPrefillService _sut;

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

    public DischargeSummaryPrefillServiceTests()
    {
        _sut = new DischargeSummaryPrefillService(_vitals, _orders, _opd, _visits, _medications, _labOrders);
        VitalsAre();
        OrdersAre();
        ConsultationsAre();
        MedicationsAre();
        TestsAre();
        VisitIs(new PatientVisitResponse());
    }

    private void VitalsAre(params VitalsReadingResponse[] readings)
        => _vitals.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<VitalsReadingResponse>>.Success(readings));

    private void OrdersAre(params DoctorOrderResponse[] orders)
        => _orders.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<DoctorOrderResponse>>.Success(orders));

    private void ConsultationsAre(params OpdConsultationDetailResponse[] consultations)
        => _opd.GetByPatientIdAsync(_admission.PatientId, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<OpdConsultationDetailResponse>>.Success(consultations));

    private void MedicationsAre(params MedicationOrderResponse[] orders)
        => _medications.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>()).Returns(Result<IReadOnlyList<MedicationOrderResponse>>.Success(orders));

    private void TestsAre(params LabOrderItemResponse[] items)
        => _labOrders.GetByAdmissionIdAsync(_admission.Id, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<LabOrderResponse>>.Success([new LabOrderResponse { Items = items }]));

    private static LabOrderItemResponse Test(string name, LabOrderItemStatus status, DateTime? verifiedAt = null, params (string Name, string Value)[] results) => new()
    {
        TestName = name,
        Status = status,
        VerifiedAt = verifiedAt,
        Parameters = results.Select(r => new ResultParameterResponse { ParameterName = r.Name, ResultValue = r.Value }).ToList(),
    };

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
    public async Task BuildOrthopaedicAsync_WithOnlyTheAdmission_LeavesTheRestBlank()
    {
        var prefill = await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None);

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
    public async Task BuildOrthopaedicAsync_TakesTheLatestOpdConsultationBeforeTheAdmissionInTheSameDepartment()
    {
        ConsultationsAre(
            Consultation(AdmittedAt.AddDays(-30), "Older complaint"),
            Consultation(AdmittedAt.AddDays(-1), "Pain in the right hip"),
            Consultation(AdmittedAt.AddHours(-2), "Chest pain", departmentId: Guid.NewGuid()),
            Consultation(AdmittedAt.AddDays(5), "Follow-up"));

        var prefill = await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None);

        prefill.ChiefComplaints.Should().Be("Pain in the right hip");
        prefill.HistoryOfPresentingIllness.Should().Be("Slipped in the bathroom");
        prefill.GeneralExamination.Should().Be("Right hip tender");
        prefill.HeightCm.Should().Be(158);
        prefill.PulseRate.Should().Be(90);
        prefill.BloodPressure.Should().Be("140/90");
    }

    [Fact]
    public async Task BuildOrthopaedicAsync_IgnoresAnOldConsultation()
    {
        ConsultationsAre(Consultation(AdmittedAt.AddDays(-DischargeSummaryPrefillService.OpdConsultationMaxAgeDays - 1), "Old knee pain"));

        (await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None)).ChiefComplaints.Should().Be("Fall at home");
    }

    [Fact]
    public async Task BuildOrthopaedicAsync_TakesVitalsFromOneReading_AndHeightAndWeightFromAny()
    {
        ConsultationsAre(Consultation(AdmittedAt.AddDays(-1), "Pain"));
        VitalsAre(
            new VitalsReadingResponse { RecordedAt = AdmittedAt, HeightCm = 160, WeightKg = 62, PulseRate = 96, BloodPressureSystolic = 150, BloodPressureDiastolic = 90 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(3), PulseRate = 78, RespiratoryRate = 18, TemperatureF = 98.4m, SpO2Percent = 99 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(4), Notes = "Patient asleep" });

        var prefill = await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None);

        prefill.HeightCm.Should().Be(160);
        prefill.WeightKg.Should().Be(62);
        prefill.PulseRate.Should().Be(78);
        prefill.RespiratoryRate.Should().Be(18);
        prefill.TemperatureF.Should().Be(98.4m);
        prefill.SpO2Percent.Should().Be(99);
        prefill.BloodPressure.Should().BeNull("that reading had none, and another day's isn't mixed in");
    }

    [Fact]
    public async Task BuildOrthopaedicAsync_ListsOnlyCompletedProcedures()
    {
        OrdersAre(
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Completed, Description = "Closed reduction", CompletedAt = AdmittedAt.AddDays(2) },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Completed, Description = "Skin traction", CompletedAt = AdmittedAt },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Procedure, Status = DoctorOrderStatus.Ordered, Description = "Arthroscopy" },
            new DoctorOrderResponse { OrderType = DoctorOrderType.Radiology, Status = DoctorOrderStatus.Completed, Description = "X-ray hip" });

        (await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None)).ProceduresDone.Should().Be("Skin traction\nClosed reduction");
    }

    [Theory]
    [InlineData(ReferralSource.Doctor, "Dr. Selvakumar")]
    [InlineData(ReferralSource.Ambulance, null)]
    public async Task BuildOrthopaedicAsync_NamesTheReferrerOnlyWhenADoctor(ReferralSource referredBy, string? expected)
    {
        VisitIs(new PatientVisitResponse { IsReferred = true, ReferredBy = referredBy, ReferralName = "Dr. Selvakumar" });

        var prefill = await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None);

        ReportHeaderSerializer.Deserialize(prefill.ReportHeaderJson).ReferralDoctor.Should().Be(expected);
    }

    [Fact]
    public async Task BuildOrthopaedicAsync_LeavesOutTextTooLongForItsField_RatherThanCuttingIt()
    {
        var consultation = Consultation(AdmittedAt.AddDays(-1), "Pain");
        ConsultationsAre(consultation with { Note = consultation.Note with { ExaminationFindings = new string('x', 2001) } });

        (await _sut.BuildOrthopaedicAsync(_admission, CancellationToken.None)).GeneralExamination.Should().BeNull();
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_WithOnlyTheAdmission_LeavesTheRestBlank()
    {
        var prefill = await _sut.BuildObstetricsGynaecologyAsync(_admission, CancellationToken.None);

        prefill.HistoryOfPresentingIllness.Should().Be("Fall at home", "it is the reason for admission");
        prefill.CourseInHospital.Should().Be("Mobilised with a walker from day 2");
        prefill.ReviewInstructions.Should().Be("Review after 2 weeks");
        prefill.ObstetricsGynaecologyJson.Should().BeNull();
        prefill.ChiefComplaints.Should().BeNull("these forms have no such box");
        prefill.BloodPressure.Should().BeNull();
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_PutsComplaintsAndHistoryInTheOneHistoryBox()
    {
        ConsultationsAre(Consultation(AdmittedAt.AddDays(-1), "Heavy bleeding for 3 months"));

        var prefill = await _sut.BuildObstetricsGynaecologyAsync(_admission, CancellationToken.None);

        prefill.HistoryOfPresentingIllness.Should().Be("Heavy bleeding for 3 months\nSlipped in the bathroom");
        prefill.GeneralExamination.Should().Be("Right hip tender");
        prefill.PulseRate.Should().Be(90);
        prefill.BloodPressure.Should().Be("140/90");
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_TakesTheFirstReadingForExaminationAndTheLastForDischarge()
    {
        VitalsAre(
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(3), PulseRate = 78, BloodPressureSystolic = 118, BloodPressureDiastolic = 76 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddHours(1), PulseRate = 96, BloodPressureSystolic = 136, BloodPressureDiastolic = 88 },
            new VitalsReadingResponse { RecordedAt = AdmittedAt.AddDays(4), TemperatureF = 98.6m });

        var prefill = await _sut.BuildObstetricsGynaecologyAsync(_admission, CancellationToken.None);

        prefill.PulseRate.Should().Be(96);
        prefill.BloodPressure.Should().Be("136/88");
        ObstetricsGynaecologySerializer.Deserialize(prefill.ObstetricsGynaecologyJson).BpAtDischarge.Should().Be("118/76");
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_WithOneReading_DoesNotRepeatItAtDischarge()
    {
        VitalsAre(new VitalsReadingResponse { RecordedAt = AdmittedAt, PulseRate = 96, BloodPressureSystolic = 136, BloodPressureDiastolic = 88 });

        var prefill = await _sut.BuildObstetricsGynaecologyAsync(_admission, CancellationToken.None);

        prefill.BloodPressure.Should().Be("136/88");
        prefill.ObstetricsGynaecologyJson.Should().BeNull();
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_ListsTheMedicationOrdersAsTreatmentGiven()
    {
        var admission = _admission with { DischargeDateTime = AdmittedAt.AddDays(4) };
        MedicationsAre(
            new MedicationOrderResponse { DrugName = "Inj. Paracetamol", Dose = "1g", Route = "IV", Frequency = "1-1-1", StartDate = AdmittedAt.AddDays(1), DiscontinuedAt = AdmittedAt.AddDays(1) },
            new MedicationOrderResponse { DrugName = "Inj. Cefoperazone", Dose = "1g", Route = "IV", Frequency = "1-0-1", StartDate = AdmittedAt, EndDate = AdmittedAt.AddDays(9) },
            new MedicationOrderResponse { DrugName = "IV Fluids", StartDate = AdmittedAt.AddDays(2) });

        var prefill = await _sut.BuildObstetricsGynaecologyAsync(admission, CancellationToken.None);

        ObstetricsGynaecologySerializer.Deserialize(prefill.ObstetricsGynaecologyJson).TreatmentGiven.Should().Be(
            "1. Inj. Cefoperazone 1g IV 1-0-1 x 5 days\n2. Inj. Paracetamol 1g IV 1-1-1 x 1 day\n3. IV Fluids",
            "a course written past the discharge ended there, and one with no end on record has no number of days");
    }

    [Fact]
    public async Task BuildObstetricsGynaecologyAsync_TakesVerifiedTestsAndTheLatestHaemoglobin()
    {
        TestsAre(
            Test("Complete Blood Count", LabOrderItemStatus.Verified, AdmittedAt, ("Haemoglobin", "11.2")),
            Test("Haemoglobin", LabOrderItemStatus.Verified, AdmittedAt.AddDays(3), ("Hemoglobin (Hb)", " 9.8 ")),
            Test("HbA1c", LabOrderItemStatus.Verified, AdmittedAt.AddDays(4), ("HbA1c", "5.6"), ("HBsAg", "Negative"), ("Mean Corpuscular Haemoglobin", "29")),
            Test("complete blood count", LabOrderItemStatus.Verified, AdmittedAt.AddDays(1)),
            Test("Urine Routine", LabOrderItemStatus.Processing));

        var prefill = await _sut.BuildObstetricsGynaecologyAsync(_admission, CancellationToken.None);

        var details = ObstetricsGynaecologySerializer.Deserialize(prefill.ObstetricsGynaecologyJson);
        details.Investigations.Should().Be("Complete Blood Count, Haemoglobin, HbA1c");
        details.HbAtDischarge.Should().Be("9.8");
    }
}
