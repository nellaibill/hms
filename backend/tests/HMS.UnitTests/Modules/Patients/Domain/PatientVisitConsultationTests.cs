using FluentAssertions;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Domain;

public class PatientVisitConsultationTests
{
    private static readonly Guid VisitId = Guid.NewGuid();
    private static readonly Guid DepartmentId = Guid.NewGuid();
    private static readonly Guid ConsultantId = Guid.NewGuid();

    private static PatientVisitConsultation NewConsultation(DateTime? appointmentTime = null)
        => PatientVisitConsultation.Create(VisitId, DepartmentId, ConsultantId, consultationTypeId: null, appointmentTime);

    [Fact]
    public void Create_WithoutAppointmentTime_DefaultsToNowAndWaiting()
    {
        var consultation = NewConsultation();

        consultation.Status.Should().Be(OpdConsultationStatus.Waiting);
        consultation.AppointmentTime.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Create_WithExplicitAppointmentTime_UsesIt()
    {
        var appointmentTime = new DateTime(2026, 1, 1, 9, 30, 0, DateTimeKind.Utc);

        var consultation = NewConsultation(appointmentTime);

        consultation.AppointmentTime.Should().Be(appointmentTime);
    }

    [Fact]
    public void CheckIn_FromWaiting_TransitionsToCheckedIn()
    {
        var consultation = NewConsultation();

        consultation.CheckIn();

        consultation.Status.Should().Be(OpdConsultationStatus.CheckedIn);
    }

    [Fact]
    public void CheckIn_WhenNotWaiting_Throws()
    {
        var consultation = NewConsultation();
        consultation.CheckIn();

        var act = () => consultation.CheckIn();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartConsultation_FromWaitingOrCheckedIn_TransitionsToInConsultation(bool checkInFirst)
    {
        var consultation = NewConsultation();
        if (checkInFirst)
        {
            consultation.CheckIn();
        }

        consultation.StartConsultation();

        consultation.Status.Should().Be(OpdConsultationStatus.InConsultation);
    }

    [Fact]
    public void StartConsultation_WhenAlreadyCompleted_Throws()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();
        consultation.Complete();

        var act = () => consultation.StartConsultation();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Complete_FromInConsultation_TransitionsToCompleted()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();

        consultation.Complete();

        consultation.Status.Should().Be(OpdConsultationStatus.Completed);
    }

    [Fact]
    public void Complete_WhenWaiting_Throws()
    {
        var consultation = NewConsultation();

        var act = () => consultation.Complete();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(OpdConsultationStatus.Waiting)]
    [InlineData(OpdConsultationStatus.CheckedIn)]
    [InlineData(OpdConsultationStatus.InConsultation)]
    public void Cancel_FromAnyNonTerminalState_TransitionsToCancelled(OpdConsultationStatus fromStatus)
    {
        var consultation = NewConsultation();
        MoveTo(consultation, fromStatus);

        consultation.Cancel();

        consultation.Status.Should().Be(OpdConsultationStatus.Cancelled);
    }

    [Fact]
    public void Cancel_WhenAlreadyCompleted_Throws()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();
        consultation.Complete();

        var act = () => consultation.Cancel();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MarkNoShow_FromWaitingOrCheckedIn_TransitionsToNoShow(bool checkInFirst)
    {
        var consultation = NewConsultation();
        if (checkInFirst)
        {
            consultation.CheckIn();
        }

        consultation.MarkNoShow();

        consultation.Status.Should().Be(OpdConsultationStatus.NoShow);
    }

    [Fact]
    public void MarkNoShow_WhenInConsultation_Throws()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();

        var act = () => consultation.MarkNoShow();

        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(OpdConsultationStatus.Waiting)]
    [InlineData(OpdConsultationStatus.CheckedIn)]
    [InlineData(OpdConsultationStatus.InConsultation)]
    public void AutoComplete_FromOpenState_RecordsWhereItWasClosedFrom(OpdConsultationStatus fromStatus)
    {
        var consultation = NewConsultation();
        MoveTo(consultation, fromStatus);
        var at = new DateTime(2026, 11, 1, 21, 30, 0, DateTimeKind.Utc);

        consultation.AutoComplete(at);

        consultation.Status.Should().Be(OpdConsultationStatus.AutoCompleted);
        consultation.AutoCompletedFrom.Should().Be(fromStatus);
        consultation.AutoCompletedAt.Should().Be(at);
    }

    [Theory]
    [InlineData(OpdConsultationStatus.Completed)]
    [InlineData(OpdConsultationStatus.Cancelled)]
    [InlineData(OpdConsultationStatus.NoShow)]
    public void AutoComplete_FromClosedState_Throws(OpdConsultationStatus fromStatus)
    {
        var consultation = NewConsultation();
        MoveToClosed(consultation, fromStatus);

        var act = () => consultation.AutoComplete(DateTime.UtcNow);

        act.Should().Throw<InvalidOperationException>();
        consultation.Status.Should().Be(fromStatus);
        consultation.AutoCompletedFrom.Should().BeNull();
    }

    [Fact]
    public void AutoComplete_WhenAlreadyAutoCompleted_Throws()
    {
        var consultation = NewConsultation();
        consultation.AutoComplete(DateTime.UtcNow);

        var act = () => consultation.AutoComplete(DateTime.UtcNow);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Complete_WhenAutoCompletedMidConsultation_FinishesTheDraft()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();
        consultation.AutoComplete(DateTime.UtcNow);

        consultation.Complete();

        consultation.Status.Should().Be(OpdConsultationStatus.Completed);
        consultation.AutoCompletedFrom.Should().Be(OpdConsultationStatus.InConsultation);
    }

    [Theory]
    [InlineData(OpdConsultationStatus.Waiting)]
    [InlineData(OpdConsultationStatus.CheckedIn)]
    public void Complete_WhenAutoCompletedBeforeBeingSeen_Throws(OpdConsultationStatus fromStatus)
    {
        var consultation = NewConsultation();
        MoveTo(consultation, fromStatus);
        consultation.AutoComplete(DateTime.UtcNow);

        var act = () => consultation.Complete();

        act.Should().Throw<InvalidOperationException>();
        consultation.Status.Should().Be(OpdConsultationStatus.AutoCompleted);
    }

    [Fact]
    public void Cancel_WhenAutoCompleted_Throws()
    {
        var consultation = NewConsultation();
        consultation.AutoComplete(DateTime.UtcNow);

        var act = () => consultation.Cancel();

        act.Should().Throw<InvalidOperationException>();
    }

    private static void MoveToClosed(PatientVisitConsultation consultation, OpdConsultationStatus status)
    {
        switch (status)
        {
            case OpdConsultationStatus.Completed:
                consultation.StartConsultation();
                consultation.Complete();
                break;
            case OpdConsultationStatus.Cancelled:
                consultation.Cancel();
                break;
            case OpdConsultationStatus.NoShow:
                consultation.MarkNoShow();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
    }

    private static void MoveTo(PatientVisitConsultation consultation, OpdConsultationStatus status)
    {
        switch (status)
        {
            case OpdConsultationStatus.Waiting:
                break;
            case OpdConsultationStatus.CheckedIn:
                consultation.CheckIn();
                break;
            case OpdConsultationStatus.InConsultation:
                consultation.StartConsultation();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
    }

    // ADR-199: the OPD token.
    [Fact]
    public void AssignToken_SetsDayQueueAndNumber_AndHasTokenMatchesOnlyThatDayAndQueue()
    {
        var consultation = NewConsultation();
        var day = new DateOnly(2026, 12, 6);

        consultation.AssignToken(day, OpdTokenQueue.Priority, 2);

        consultation.TokenDate.Should().Be(day);
        consultation.TokenQueue.Should().Be(OpdTokenQueue.Priority);
        consultation.TokenNumber.Should().Be(2);
        consultation.HasToken(day, OpdTokenQueue.Priority).Should().BeTrue();
        consultation.HasToken(day, OpdTokenQueue.Regular).Should().BeFalse();
        consultation.HasToken(day.AddDays(1), OpdTokenQueue.Priority).Should().BeFalse();
    }

    [Fact]
    public void AssignToken_RefusesANumberBelowOne()
    {
        var act = () => NewConsultation().AssignToken(new DateOnly(2026, 12, 6), OpdTokenQueue.Regular, 0);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ChangeConsultant_MovesAWaitingLine_AndGivesUpItsToken()
    {
        var consultation = NewConsultation();
        consultation.AssignToken(new DateOnly(2026, 12, 6), OpdTokenQueue.Regular, 4);
        var newDepartment = Guid.NewGuid();
        var newConsultant = Guid.NewGuid();

        consultation.ChangeConsultant(newDepartment, newConsultant);

        consultation.DepartmentId.Should().Be(newDepartment);
        consultation.ConsultantId.Should().Be(newConsultant);
        consultation.TokenNumber.Should().BeNull();
        consultation.TokenQueue.Should().BeNull();
        consultation.TokenDate.Should().BeNull();
    }

    [Fact]
    public void ChangeConsultant_RefusesALineAlreadyInConsultation()
    {
        var consultation = NewConsultation();
        consultation.StartConsultation();

        var act = () => consultation.ChangeConsultant(Guid.NewGuid(), Guid.NewGuid());

        consultation.CanChangeConsultant.Should().BeFalse();
        act.Should().Throw<InvalidOperationException>();
    }
}
