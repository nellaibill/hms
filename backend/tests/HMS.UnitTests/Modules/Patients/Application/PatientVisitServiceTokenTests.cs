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

/// <summary>ADR-199: OPD tokens — one count per hospital day, consultant and queue (Regular or
/// Priority), given when the consultation fee is paid.</summary>
public class PatientVisitServiceTokenTests
{
    private static readonly Guid PatientId = Guid.NewGuid();
    private static readonly Guid DepartmentId = Guid.NewGuid();
    private static readonly Guid DrKarthikeyan = Guid.NewGuid();
    private static readonly Guid DrRamalakshmi = Guid.NewGuid();
    private static readonly Guid RegularType = Guid.NewGuid();
    private static readonly Guid PriorityType = Guid.NewGuid();

    // 06 Dec 2026, 10:15 IST.
    private static readonly DateTime TodayMorningUtc = new(2026, 12, 6, 4, 45, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 6);

    private readonly IPatientVisitRepository _repository = Substitute.For<IPatientVisitRepository>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IConsultationTypeService _consultationTypeService = Substitute.For<IConsultationTypeService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly Dictionary<(DateOnly, Guid, OpdTokenQueue), int> _counters = [];
    private readonly PatientVisitService _sut;

    public PatientVisitServiceTokenTests()
    {
        _sut = new PatientVisitService(
            _repository,
            Substitute.For<IPatientRepository>(),
            Substitute.For<IPatientIdentifierGenerator>(),
            Substitute.For<IDepartmentService>(),
            _consultantService,
            Substitute.For<IAppointmentTypeService>(),
            _consultationTypeService,
            _activityLog,
            NullLogger<PatientVisitService>.Instance);

        _consultationTypeService.GetByIdAsync(RegularType, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultationTypeResponse>.Success(new ConsultationTypeResponse { Id = RegularType, TokenQueue = ConsultationTokenQueue.Regular }));
        _consultationTypeService.GetByIdAsync(PriorityType, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultationTypeResponse>.Success(new ConsultationTypeResponse { Id = PriorityType, TokenQueue = ConsultationTokenQueue.Priority }));

        _consultantService.GetByIdAsync(DrKarthikeyan, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = DrKarthikeyan, Name = "Dr. Karthikeyan" }));
        _consultantService.GetByIdAsync(DrRamalakshmi, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = DrRamalakshmi, Name = "Dr. Ramalakshmi" }));

        // The counter table: next number per day, consultant and queue.
        _repository.NextTokenNumberAsync(Arg.Any<DateOnly>(), Arg.Any<Guid>(), Arg.Any<OpdTokenQueue>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var key = (call.ArgAt<DateOnly>(0), call.ArgAt<Guid>(1), call.ArgAt<OpdTokenQueue>(2));
                _counters[key] = _counters.GetValueOrDefault(key) + 1;
                return _counters[key];
            });
    }

    private PatientVisit LockedVisit(VisitType visitType = VisitType.OP, Guid? patientId = null, (Guid Consultant, Guid? Type, DateTime? At)[]? lines = null)
    {
        var visit = PatientVisit.Create(patientId ?? PatientId, visitType, appointmentTypeId: null, createdBy: null);
        foreach (var (consultant, type, at) in lines ?? [(DrKarthikeyan, RegularType, TodayMorningUtc)])
        {
            visit.AddConsultation(PatientVisitConsultation.Create(visit.Id, DepartmentId, consultant, type, at ?? TodayMorningUtc), null);
        }

        _repository.LockAndUpdateAsync(visit.Id, Arg.Any<Func<PatientVisit, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<PatientVisit, Task>>()(visit);
                return (PatientVisit?)visit;
            });
        return visit;
    }

    private Task<Result<IReadOnlyList<OpdTokenResponse>>> Pay(PatientVisit visit, params PaidConsultation[] paid)
        => _sut.AssignOpTokensAsync(PatientId, visit.Id, paid, actorId: null, CancellationToken.None);

    [Fact]
    public async Task Tokens_CountPerConsultantAndQueue_FromOneEachDay()
    {
        // The user's example: three Regular patients of one doctor, then a Priority one, then
        // another doctor's Regular patient.
        var labels = new List<string>();
        foreach (var (consultant, type) in new[]
        {
            (DrKarthikeyan, RegularType), (DrKarthikeyan, RegularType), (DrKarthikeyan, RegularType),
            (DrKarthikeyan, PriorityType), (DrRamalakshmi, RegularType),
        })
        {
            var visit = LockedVisit(lines: [(consultant, type, null)]);
            var result = await Pay(visit, new PaidConsultation(consultant, type));
            labels.Add(result.Value!.Single().TokenLabel);
        }

        labels.Should().Equal("R-1", "R-2", "R-3", "P-1", "R-1");
    }

    [Fact]
    public async Task AssignOpTokens_GivesTheLineItsToken_ForTheAppointmentsHospitalDay()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);

        var result = await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        var line = visit.Consultations.Single();
        line.TokenDate.Should().Be(Today);
        line.TokenQueue.Should().Be(OpdTokenQueue.Regular);
        line.TokenNumber.Should().Be(1);
        result.Value!.Single().Should().BeEquivalentTo(new { ConsultantId = DrKarthikeyan, TokenDate = Today, TokenLabel = "R-1" });
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description!.Contains("R-1")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignOpTokens_UsesTheBilledType_WhenItDiffersFromTheRegistration()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);

        var result = await Pay(visit, new PaidConsultation(DrKarthikeyan, PriorityType));

        result.Value!.Single().TokenLabel.Should().Be("P-1");
    }

    [Fact]
    public async Task AssignOpTokens_FallsBackToTheLinesType_AndToRegularWithNoTypeAtAll()
    {
        var priorityLine = LockedVisit(lines: [(DrKarthikeyan, PriorityType, null)]);
        (await Pay(priorityLine, new PaidConsultation(DrKarthikeyan, null))).Value!.Single().TokenLabel.Should().Be("P-1");

        var untyped = LockedVisit(lines: [(DrRamalakshmi, (Guid?)null, null)]);
        (await Pay(untyped, new PaidConsultation(DrRamalakshmi, null))).Value!.Single().TokenLabel.Should().Be("R-1");
    }

    [Fact]
    public async Task AssignOpTokens_KeepsATokenAlreadyGiven_WhenPaidAgain()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);
        await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));
        _repository.ClearReceivedCalls();

        var again = await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        again.Value!.Single().TokenLabel.Should().Be("R-1");
        await _repository.DidNotReceive().NextTokenNumberAsync(Arg.Any<DateOnly>(), Arg.Any<Guid>(), Arg.Any<OpdTokenQueue>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignOpTokens_GivesANewNumber_WhenTheLineMovesToTheOtherQueue()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);
        await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        var rebilled = await Pay(visit, new PaidConsultation(DrKarthikeyan, PriorityType));

        rebilled.Value!.Single().TokenLabel.Should().Be("P-1");
        visit.Consultations.Single().TokenQueue.Should().Be(OpdTokenQueue.Priority);
    }

    [Fact]
    public async Task AssignOpTokens_UsesTheAppointmentsDay_ForAVisitBookedAhead()
    {
        // 08 Dec 2026, 18:00 IST.
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, new DateTime(2026, 12, 8, 12, 30, 0, DateTimeKind.Utc))]);

        var result = await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        result.Value!.Single().TokenDate.Should().Be(new DateOnly(2026, 12, 8));
        _counters.Keys.Should().ContainSingle(k => k.Item1 == new DateOnly(2026, 12, 8));
    }

    [Fact]
    public async Task AssignOpTokens_GivesOnlyTheConsultantsWhoseFeeIsPaid()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null), (DrRamalakshmi, RegularType, null)]);

        var result = await Pay(visit, new PaidConsultation(DrRamalakshmi, RegularType));

        result.Value!.Should().ContainSingle(t => t.ConsultantId == DrRamalakshmi);
        visit.Consultations.Single(c => c.ConsultantId == DrKarthikeyan).TokenNumber.Should().BeNull();
    }

    [Theory]
    [InlineData(VisitType.Emergency)]
    [InlineData(VisitType.IP)]
    public async Task AssignOpTokens_GivesNoTokenOnAVisitThatIsNotOp(VisitType visitType)
    {
        var visit = LockedVisit(visitType);

        var result = await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        visit.Consultations.Single().TokenNumber.Should().BeNull();
    }

    [Fact]
    public async Task AssignOpTokens_ForAnotherPatientsVisit_FailsWithoutDrawingANumber()
    {
        var visit = LockedVisit(patientId: Guid.NewGuid());

        var result = await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));

        result.ErrorCode.Should().Be(PatientErrorCodes.VisitNotFound);
        _counters.Should().BeEmpty();
    }

    [Fact]
    public async Task MoveConsultation_MovesAWaitingLineToTheNewConsultant_AndClearsItsToken()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);
        await Pay(visit, new PaidConsultation(DrKarthikeyan, RegularType));
        var newDepartment = Guid.NewGuid();

        var moved = await _sut.MoveConsultationAsync(PatientId, visit.Id, DrKarthikeyan, DrRamalakshmi, newDepartment, actorId: null, CancellationToken.None);
        var tokens = await Pay(visit, new PaidConsultation(DrRamalakshmi, RegularType));

        moved.IsSuccess.Should().BeTrue();
        var line = visit.Consultations.Single();
        line.ConsultantId.Should().Be(DrRamalakshmi);
        line.DepartmentId.Should().Be(newDepartment);
        tokens.Value!.Single().Should().BeEquivalentTo(new { ConsultantId = DrRamalakshmi, TokenLabel = "R-1" });
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description!.Contains("from Dr. Karthikeyan to Dr. Ramalakshmi") && r.Description.Contains("token R-1 given up")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveConsultation_LeavesALineTheDoctorHasStarted()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);
        visit.Consultations.Single().StartConsultation();

        var moved = await _sut.MoveConsultationAsync(PatientId, visit.Id, DrKarthikeyan, DrRamalakshmi, DepartmentId, actorId: null, CancellationToken.None);

        moved.IsSuccess.Should().BeTrue();
        visit.Consultations.Single().ConsultantId.Should().Be(DrKarthikeyan);
    }

    [Fact]
    public async Task MoveConsultation_DoesNothing_WhenTheVisitAlreadyHasALineForTheNewConsultant()
    {
        var visit = LockedVisit(lines: [(DrKarthikeyan, RegularType, null), (DrRamalakshmi, RegularType, null)]);

        await _sut.MoveConsultationAsync(PatientId, visit.Id, DrKarthikeyan, DrRamalakshmi, DepartmentId, actorId: null, CancellationToken.None);

        visit.Consultations.Select(c => c.ConsultantId).Should().Equal(DrKarthikeyan, DrRamalakshmi);
    }

    // ADR-200: Billing reads a page of bills' tokens in one lookup, grouped by visit.
    [Fact]
    public async Task GetOpdTokensAsync_GroupsEachVisitsTokensByVisit()
    {
        var first = LockedVisit(lines: [(DrKarthikeyan, RegularType, null), (DrRamalakshmi, PriorityType, null)]);
        await Pay(first, new PaidConsultation(DrKarthikeyan, RegularType), new PaidConsultation(DrRamalakshmi, PriorityType));
        var second = LockedVisit(lines: [(DrKarthikeyan, RegularType, null)]);
        await Pay(second, new PaidConsultation(DrKarthikeyan, RegularType));
        _repository.GetTokenedConsultationsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([.. first.Consultations, .. second.Consultations]);

        var tokens = await _sut.GetOpdTokensAsync([first.Id, second.Id], CancellationToken.None);

        tokens[first.Id].Select(t => (t.ConsultantId, t.TokenLabel)).Should().Equal((DrKarthikeyan, "R-1"), (DrRamalakshmi, "P-1"));
        tokens[second.Id].Select(t => (t.ConsultantId, t.TokenLabel)).Should().Equal((DrKarthikeyan, "R-2"));
    }
}
