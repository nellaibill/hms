using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Application.Abstractions;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Application;

/// <summary>ADR-204: a consultation billed at the counter (OPD Billing Entry) is put on a visit
/// with its doctor, so its paid fee gets an OPD token and an OP No, as when the visit was recorded
/// first.</summary>
public class PatientVisitServiceCounterConsultationTests
{
    private static readonly Guid PatientId = Guid.NewGuid();
    private static readonly Guid DepartmentId = Guid.NewGuid();
    private static readonly Guid DrKarthikeyan = Guid.NewGuid();
    private static readonly Guid DrMadhavi = Guid.NewGuid();
    private static readonly Guid RegularType = Guid.NewGuid();
    private static readonly Guid PriorityType = Guid.NewGuid();

    private readonly IPatientVisitRepository _repository = Substitute.For<IPatientVisitRepository>();
    private readonly IPatientRepository _patientRepository = Substitute.For<IPatientRepository>();
    private readonly IDepartmentService _departmentService = Substitute.For<IDepartmentService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IConsultationTypeService _consultationTypeService = Substitute.For<IConsultationTypeService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly Dictionary<Guid, PatientVisit> _visits = [];
    private readonly PatientVisitService _sut;

    public PatientVisitServiceCounterConsultationTests()
    {
        _sut = new PatientVisitService(
            _repository,
            _patientRepository,
            Substitute.For<IPatientIdentifierGenerator>(),
            _departmentService,
            _consultantService,
            Substitute.For<IAppointmentTypeService>(),
            _consultationTypeService,
            _activityLog,
            NullLogger<PatientVisitService>.Instance);

        _patientRepository.ExistsAsync(PatientId, Arg.Any<CancellationToken>()).Returns(true);
        _departmentService.GetByIdAsync(DepartmentId, Arg.Any<CancellationToken>())
            .Returns(Result<DepartmentResponse>.Success(new DepartmentResponse { Id = DepartmentId }));
        _consultationTypeService.GetByIdAsync(RegularType, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultationTypeResponse>.Success(new ConsultationTypeResponse { Id = RegularType, Name = "Regular" }));
        _consultationTypeService.GetByIdAsync(PriorityType, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultationTypeResponse>.Success(new ConsultationTypeResponse { Id = PriorityType, Name = "Priority" }));
        GivenConsultant(DrKarthikeyan, "Dr. S. Karthikeyan", RegularType);
        GivenConsultant(DrMadhavi, "Dr. L. Madhavi", RegularType);

        // The visits table: saved visits are found again by id, and the row lock runs the change.
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => _visits.GetValueOrDefault(call.ArgAt<Guid>(0)));
        _repository.When(r => r.AddAsync(Arg.Any<PatientVisit>(), Arg.Any<CancellationToken>()))
            .Do(call => _visits[call.Arg<PatientVisit>().Id] = call.Arg<PatientVisit>());
        _repository.GetByPatientIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => _visits.Values.Where(v => v.PatientId == call.ArgAt<Guid>(0)).OrderByDescending(v => v.CreatedAt).ToList());
        _repository.LockAndUpdateAsync(Arg.Any<Guid>(), Arg.Any<Func<PatientVisit, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                if (!_visits.TryGetValue(call.ArgAt<Guid>(0), out var visit))
                {
                    return null;
                }

                await call.Arg<Func<PatientVisit, Task>>()(visit);
                return (PatientVisit?)visit;
            });
    }

    private void GivenConsultant(Guid id, string name, params Guid[] offeredTypes) =>
        _consultantService.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse
            {
                Id = id,
                Name = name,
                ConsultationTypeCharges = offeredTypes.Select(t => new ConsultationTypeChargeDto(t, null)).ToList(),
            }));

    private PatientVisit GivenVisit(VisitType visitType, params (Guid Consultant, DateTime At)[] lines)
    {
        var visit = PatientVisit.Create(PatientId, visitType, appointmentTypeId: null, createdBy: null);
        foreach (var (consultant, at) in lines)
        {
            visit.AddConsultation(PatientVisitConsultation.Create(visit.Id, DepartmentId, consultant, RegularType, at), null);
        }

        _visits[visit.Id] = visit;
        return visit;
    }

    private static VisitConsultationRequest Billed(Guid consultantId, Guid? typeId = null) =>
        new() { DepartmentId = DepartmentId, ConsultantId = consultantId, ConsultationTypeId = typeId ?? RegularType };

    private Task<Result<Guid>> Ensure(Guid? visitId, params VisitConsultationRequest[] billed) =>
        _sut.EnsureCounterConsultationsAsync(PatientId, visitId, billed, actorId: null, CancellationToken.None);

    [Fact]
    public async Task TheDoctorAlreadyOnTheVisit_LeavesItAsItIs()
    {
        var visit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow));

        var result = await Ensure(visit.Id, Billed(DrKarthikeyan));

        result.Value.Should().Be(visit.Id);
        visit.Consultations.Should().ContainSingle();
        await _repository.DidNotReceiveWithAnyArgs().LockAndUpdateAsync(default, default!, default);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task TodaysVisitWithoutTheDoctor_GetsTheDoctorsLine()
    {
        // Registered for Dr. Karthikeyan, then billed for Dr. Madhavi at the counter as well.
        var visit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddMinutes(-30)));

        var result = await Ensure(visit.Id, Billed(DrKarthikeyan), Billed(DrMadhavi));

        result.Value.Should().Be(visit.Id);
        var added = visit.Consultations.Single(c => c.ConsultantId == DrMadhavi);
        added.DepartmentId.Should().Be(DepartmentId);
        added.ConsultationTypeId.Should().Be(RegularType);
        HospitalTimeZone.DateAt(added.AppointmentTime).Should().Be(HospitalTimeZone.Today);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Description == "Added Dr. L. Madhavi to this visit when their consultation was billed"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AVisitBookedForALaterDay_GetsTheDoctorOnThatDay()
    {
        var bookedFor = DateTime.UtcNow.AddDays(2);
        var visit = GivenVisit(VisitType.OP, (DrKarthikeyan, bookedFor));

        var result = await Ensure(visit.Id, Billed(DrMadhavi));

        result.Value.Should().Be(visit.Id);
        visit.Consultations.Single(c => c.ConsultantId == DrMadhavi).AppointmentTime.Should().Be(bookedFor);
    }

    [Fact]
    public async Task AnEarlierDaysVisitWithoutTheDoctor_GetsTodaysVisitRecorded()
    {
        // The billing page falls back to the patient's newest visit, here one from three days ago.
        var oldVisit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddDays(-3)));

        var result = await Ensure(oldVisit.Id, Billed(DrMadhavi));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBe(oldVisit.Id);
        var today = _visits[result.Value];
        today.VisitType.Should().Be(VisitType.OP);
        today.Consultations.Should().ContainSingle().Which.ConsultantId.Should().Be(DrMadhavi);
        oldVisit.Consultations.Should().ContainSingle();
    }

    [Fact]
    public async Task AReturningPatientBilledForTheSameDoctor_GetsTodaysVisitNotTheOldOne()
    {
        // Seen by Dr. Karthikeyan last week; back today and billed for him again at the counter.
        // The old visit's line already had that day's token, so the bill can't stay on it.
        var oldVisit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddDays(-7)));

        var result = await Ensure(oldVisit.Id, Billed(DrKarthikeyan));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBe(oldVisit.Id);
        var today = _visits[result.Value];
        today.Consultations.Should().ContainSingle().Which.ConsultantId.Should().Be(DrKarthikeyan);
        HospitalTimeZone.DateAt(today.Consultations.Single().AppointmentTime).Should().Be(HospitalTimeZone.Today);
        oldVisit.Consultations.Should().ContainSingle();
    }

    [Fact]
    public async Task NoVisit_RecordsTodaysOpVisitWithEveryBilledDoctor()
    {
        var result = await Ensure(null, Billed(DrKarthikeyan), Billed(DrMadhavi), Billed(DrMadhavi));

        result.IsSuccess.Should().BeTrue();
        var visit = _visits[result.Value];
        visit.PatientId.Should().Be(PatientId);
        visit.VisitType.Should().Be(VisitType.OP);
        visit.Consultations.Select(c => c.ConsultantId).Should().BeEquivalentTo([DrKarthikeyan, DrMadhavi]);
        visit.Consultations.Should().OnlyContain(c => HospitalTimeZone.DateAt(c.AppointmentTime) == HospitalTimeZone.Today);
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Action == ActivityLogActions.Create
                && r.Description == "Recorded an OP visit with Dr. S. Karthikeyan, Dr. L. Madhavi when their consultation was billed without one"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnEmergencyVisit_IsLeftAsItIs()
    {
        var visit = GivenVisit(VisitType.Emergency, (DrKarthikeyan, DateTime.UtcNow));

        var result = await Ensure(visit.Id, Billed(DrMadhavi));

        result.Value.Should().Be(visit.Id);
        visit.Consultations.Should().ContainSingle();
    }

    [Fact]
    public async Task ATypeTheDoctorDoesNotOffer_IsRefusedAndNothingIsAdded()
    {
        var visit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow));

        var result = await Ensure(visit.Id, Billed(DrMadhavi, PriorityType));

        result.ErrorCode.Should().Be(PatientErrorCodes.ConsultationTypeNotOffered);
        visit.Consultations.Should().ContainSingle();
    }

    [Fact]
    public async Task AnotherPatientsVisit_IsNotFound()
    {
        var visit = PatientVisit.Create(Guid.NewGuid(), VisitType.OP, appointmentTypeId: null, createdBy: null);
        _visits[visit.Id] = visit;

        var result = await Ensure(visit.Id, Billed(DrKarthikeyan));

        result.ErrorCode.Should().Be(PatientErrorCodes.VisitNotFound);
    }

    // ADR-229: a billing screen opened before Add Visit (or before another desk billed the visit)
    // sends no visit, or the patient's older one. The consultation still belongs on today's visit
    // with that doctor — not on a second visit with a second token.
    [Fact]
    public async Task NoVisitSent_WhileTodaysVisitHasTheDoctor_UsesTodaysVisit()
    {
        var todays = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddMinutes(-5)));

        var result = await Ensure(null, Billed(DrKarthikeyan));

        result.Value.Should().Be(todays.Id);
        _visits.Should().ContainSingle();
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task AnEarlierDaysVisitSent_WhileTodaysVisitHasTheDoctor_UsesTodaysVisitAndAddsTheOtherDoctor()
    {
        var oldVisit = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddDays(-7)));
        var todays = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddMinutes(-5)));

        var result = await Ensure(oldVisit.Id, Billed(DrKarthikeyan), Billed(DrMadhavi));

        result.Value.Should().Be(todays.Id);
        todays.Consultations.Select(c => c.ConsultantId).Should().BeEquivalentTo([DrKarthikeyan, DrMadhavi]);
        oldVisit.Consultations.Should().ContainSingle();
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task NoVisitSent_WhileTodaysVisitIsWithAnotherDoctor_RecordsANewVisit()
    {
        var todays = GivenVisit(VisitType.OP, (DrMadhavi, DateTime.UtcNow.AddMinutes(-5)));

        var result = await Ensure(null, Billed(DrKarthikeyan));

        result.Value.Should().NotBe(todays.Id);
        _visits[result.Value].Consultations.Should().ContainSingle().Which.ConsultantId.Should().Be(DrKarthikeyan);
    }

    [Fact]
    public async Task FindCounterVisit_NamesTheVisitEnsureWouldUse_AndChangesNothing()
    {
        var todays = GivenVisit(VisitType.OP, (DrKarthikeyan, DateTime.UtcNow.AddMinutes(-5)));

        var onToday = await _sut.FindCounterVisitAsync(PatientId, null, [Billed(DrKarthikeyan), Billed(DrMadhavi)], CancellationToken.None);
        var onNew = await _sut.FindCounterVisitAsync(PatientId, null, [Billed(DrMadhavi)], CancellationToken.None);
        var onAsked = await _sut.FindCounterVisitAsync(PatientId, todays.Id, [Billed(DrMadhavi)], CancellationToken.None);

        onToday.Value.Should().Be(todays.Id);
        onNew.IsSuccess.Should().BeTrue();
        onNew.Value.Should().BeNull("a new visit would be recorded");
        onAsked.Value.Should().Be(todays.Id);
        todays.Consultations.Should().ContainSingle();
        await _repository.DidNotReceiveWithAnyArgs().LockAndUpdateAsync(default, default!, default);
        await _repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
