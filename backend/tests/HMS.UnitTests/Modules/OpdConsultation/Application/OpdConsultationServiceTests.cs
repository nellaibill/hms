using FluentAssertions;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.OpdConsultation.Application;
using HMS.Modules.OpdConsultation.Application.Abstractions;
using HMS.Modules.OpdConsultation.Contracts;
using HMS.Modules.OpdConsultation.Domain;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.OpdConsultation.Application;

public class OpdConsultationServiceTests
{
    private readonly IOpdConsultationRepository _repository = Substitute.For<IOpdConsultationRepository>();
    private readonly IOpdQueryService _opdQueryService = Substitute.For<IOpdQueryService>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IPatientVisitService _patientVisitService = Substitute.For<IPatientVisitService>();
    private readonly IDiagnosisService _diagnosisService = Substitute.For<IDiagnosisService>();
    private readonly IDiagnosticServiceService _diagnosticServiceService = Substitute.For<IDiagnosticServiceService>();
    private readonly IDepartmentService _departmentService = Substitute.For<IDepartmentService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IClinicalNoteAiClient _clinicalNoteAiClient = Substitute.For<IClinicalNoteAiClient>();

    // Noon IST on 22 Oct 2026 — the hospital's "today" for the Scheduled Visits tests.
    private readonly FakeClock _clock = new() { UtcNow = new DateTimeOffset(2026, 10, 22, 6, 30, 0, TimeSpan.Zero) };
    private readonly IOpdConsultationService _sut;

    public OpdConsultationServiceTests()
    {
        _sut = new OpdConsultationService(_repository, _opdQueryService, _patientService, _patientVisitService, _diagnosisService, _diagnosticServiceService, _departmentService, _consultantService, _clinicalNoteAiClient, _clock);
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private static OpdPatientListItem NewListItem(Guid consultationId, Guid patientId, Guid visitId) => new()
    {
        ConsultationId = consultationId,
        VisitId = visitId,
        PatientId = patientId,
        Uhid = "P-2026-000001",
        PatientName = "Test Patient",
        PhoneNumber = "9000000000",
        Age = 30,
        Gender = Gender.Female,
        AppointmentTime = DateTime.UtcNow,
        DepartmentId = Guid.NewGuid(),
        DepartmentName = "General Medicine",
        ConsultantId = Guid.NewGuid(),
        ConsultantName = "Dr. Test",
        Status = OpdConsultationStatus.InConsultation,
    };

    [Fact]
    public async Task GetOrCreateByConsultationIdAsync_WhenConsultationDoesNotExist_ReturnsFailure()
    {
        var consultationId = Guid.NewGuid();
        _opdQueryService.GetConsultationDetailAsync(consultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Failure(PatientErrorCodes.ConsultationNotFound, "not found"));

        var result = await _sut.GetOrCreateByConsultationIdAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.InvalidConsultation);
    }

    [Fact]
    public async Task GetOrCreateByConsultationIdAsync_WhenNoNoteExistsYet_CreatesAndPersistsAnEmptyDraft()
    {
        var consultationId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        _opdQueryService.GetConsultationDetailAsync(consultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(consultationId, patientId, visitId)));
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns((OpdConsultationNote?)null);

        var result = await _sut.GetOrCreateByConsultationIdAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Note.Status.Should().Be(OpdConsultationNoteStatus.Draft);
        result.Value!.Header.PatientName.Should().Be("Test Patient");
        await _repository.Received(1).AddAsync(Arg.Any<OpdConsultationNote>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOrCreateByConsultationIdAsync_WhenNoteAlreadyExists_DoesNotCreateAnother()
    {
        var consultationId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        _opdQueryService.GetConsultationDetailAsync(consultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(consultationId, patientId, visitId)));
        var existing = OpdConsultationNote.Create(consultationId, patientId, visitId, createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(existing);

        var result = await _sut.GetOrCreateByConsultationIdAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.DidNotReceive().AddAsync(Arg.Any<OpdConsultationNote>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveDraftAsync_WhenNoNoteExists_ReturnsNotFound()
    {
        var consultationId = Guid.NewGuid();
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns((OpdConsultationNote?)null);

        var result = await _sut.SaveDraftAsync(consultationId, new SaveOpdConsultationRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotFound);
    }

    [Fact]
    public async Task SaveDraftAsync_WhenAlreadyCompleted_ReturnsNotDraft()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.SaveDraftAsync(consultationId, new SaveOpdConsultationRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotDraft);
    }

    [Fact]
    public async Task SaveDraftAsync_WithAnInvalidDiagnosisId_ReturnsFailure()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var diagnosisId = Guid.NewGuid();
        _diagnosisService.GetByIdAsync(diagnosisId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosisResponse>.Failure(MastersErrorCodes.NotFound, "not found"));

        var request = new SaveOpdConsultationRequest
        {
            Diagnoses = [new OpdConsultationDiagnosisRequest { DiagnosisId = diagnosisId, Type = OpdDiagnosisType.Primary }],
        };

        var result = await _sut.SaveDraftAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.InvalidDiagnosis);
    }

    [Fact]
    public async Task SaveDraftAsync_WithValidData_PersistsVitalsAndDiagnosesAndInvestigations()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var diagnosisId = Guid.NewGuid();
        _diagnosisService.GetByIdAsync(diagnosisId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosisResponse>.Success(new DiagnosisResponse { Id = diagnosisId, Name = "Osteoarthritis of knee" }));

        var request = new SaveOpdConsultationRequest
        {
            HeightCm = 165,
            WeightKg = 62,
            PresentingComplaints = "Knee pain since 2 weeks.",
            Diagnoses = [new OpdConsultationDiagnosisRequest { DiagnosisId = diagnosisId, Type = OpdDiagnosisType.Primary }],
            Investigations = [new OpdConsultationInvestigationRequest { Name = "CBC", Department = OpdInvestigationDepartment.Laboratory, Priority = OpdInvestigationPriority.Routine }],
        };

        var result = await _sut.SaveDraftAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(OpdConsultationNoteStatus.Draft);
        result.Value!.HeightCm.Should().Be(165);
        result.Value!.Diagnoses.Should().ContainSingle().Which.DiagnosisId.Should().Be(diagnosisId);
        result.Value!.Investigations.Should().ContainSingle().Which.Name.Should().Be("CBC");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CompleteAsync_WithNothingFilledIn_Completes()
    {
        // ADR-192: no field is required to complete — not presenting complaints, height or weight.
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _opdQueryService.TransitionAsync(consultationId, "complete", Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<VisitConsultationResponse>.Success(new VisitConsultationResponse()));

        var result = await _sut.CompleteAsync(consultationId, new SaveOpdConsultationRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(OpdConsultationNoteStatus.Completed);
        result.Value!.PresentingComplaints.Should().BeNull();
        result.Value!.HeightCm.Should().BeNull();
        result.Value!.WeightKg.Should().BeNull();
    }

    [Fact]
    public async Task CompleteAsync_WhenAlreadyCompleted_ReturnsAlreadyCompleted()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);

        var request = new SaveOpdConsultationRequest { PresentingComplaints = "x", HeightCm = 1, WeightKg = 1 };
        var result = await _sut.CompleteAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.AlreadyCompleted);
    }

    [Fact]
    public async Task CompleteAsync_WithANote_CompletesAndTransitionsTheOwningConsultation()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _opdQueryService.TransitionAsync(consultationId, "complete", Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<VisitConsultationResponse>.Success(new VisitConsultationResponse()));

        var request = new SaveOpdConsultationRequest { PresentingComplaints = "Knee pain.", HeightCm = 165, WeightKg = 62 };
        var result = await _sut.CompleteAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(OpdConsultationNoteStatus.Completed);
        await _opdQueryService.Received(1).TransitionAsync(consultationId, "complete", Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CompleteAsync_WhenTheOwningConsultationTransitionFails_ReturnsThatFailure()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _opdQueryService.TransitionAsync(consultationId, "complete", Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<VisitConsultationResponse>.Failure(PatientErrorCodes.InvalidStatusTransition, "already completed"));

        var request = new SaveOpdConsultationRequest { PresentingComplaints = "Knee pain.", HeightCm = 165, WeightKg = 62 };
        var result = await _sut.CompleteAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.InvalidStatusTransition);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReopenAsync_WhenNoteDoesNotExist_ReturnsNotFound()
    {
        var consultationId = Guid.NewGuid();
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns((OpdConsultationNote?)null);

        var result = await _sut.ReopenAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotFound);
    }

    [Fact]
    public async Task ReopenAsync_WhenNoteIsStillDraft_ReturnsNotCompleted()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.ReopenAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotCompleted);
    }

    [Fact]
    public async Task ReopenAsync_WhenCompleted_MovesBackToDraftAndTransitionsTheOwningConsultation()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _opdQueryService.TransitionAsync(consultationId, "reopen", Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<VisitConsultationResponse>.Success(new VisitConsultationResponse()));

        var result = await _sut.ReopenAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(OpdConsultationNoteStatus.Draft);
        await _opdQueryService.Received(1).TransitionAsync(consultationId, "reopen", Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReopenAsync_WhenTheOwningConsultationTransitionFails_ReturnsThatFailure()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _opdQueryService.TransitionAsync(consultationId, "reopen", Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<VisitConsultationResponse>.Failure(PatientErrorCodes.InvalidStatusTransition, "not completed"));

        var result = await _sut.ReopenAsync(consultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.InvalidStatusTransition);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StructureNoteFromTranscriptAsync_WhenNoNoteExists_ReturnsNotFound()
    {
        var consultationId = Guid.NewGuid();
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns((OpdConsultationNote?)null);

        var result = await _sut.StructureNoteFromTranscriptAsync(consultationId, "Patient reports knee pain.", CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotFound);
        await _clinicalNoteAiClient.DidNotReceive().StructureAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StructureNoteFromTranscriptAsync_WhenAlreadyCompleted_ReturnsNotDraft()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.StructureNoteFromTranscriptAsync(consultationId, "Patient reports knee pain.", CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotDraft);
        await _clinicalNoteAiClient.DidNotReceive().StructureAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StructureNoteFromTranscriptAsync_WhenDraft_DelegatesToTheAiClientAndReturnsItsResult()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var structured = new StructuredConsultationNoteResponse { PresentingComplaints = "Knee pain since 2 weeks." };
        _clinicalNoteAiClient.StructureAsync("Patient reports knee pain.", Arg.Any<CancellationToken>())
            .Returns(Result<StructuredConsultationNoteResponse>.Success(structured));

        var result = await _sut.StructureNoteFromTranscriptAsync(consultationId, "Patient reports knee pain.", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PresentingComplaints.Should().Be("Knee pain since 2 weeks.");
    }

    [Fact]
    public async Task StructureNoteFromTranscriptAsync_WhenTheAiClientFails_ReturnsThatFailure()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        _clinicalNoteAiClient.StructureAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result<StructuredConsultationNoteResponse>.Failure(OpdConsultationErrorCodes.AiNotConfigured, "not configured"));

        var result = await _sut.StructureNoteFromTranscriptAsync(consultationId, "Patient reports knee pain.", CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.AiNotConfigured);
    }

    [Fact]
    public async Task GetByPatientIdAsync_ReturnsEachExistingNoteWithItsHeader_AndNeverCreatesOne()
    {
        var patientId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var first = OpdConsultationNote.Create(Guid.NewGuid(), patientId, visitId, createdBy: null);
        var second = OpdConsultationNote.Create(Guid.NewGuid(), patientId, visitId, createdBy: null);
        _repository.GetByPatientIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(new[] { first, second });
        _opdQueryService.GetConsultationDetailAsync(first.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(first.ConsultationId, patientId, visitId)));
        _opdQueryService.GetConsultationDetailAsync(second.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(second.ConsultationId, patientId, visitId)));

        var result = await _sut.GetByPatientIdAsync(patientId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Select(d => d.Header.ConsultationId).Should().Equal(first.ConsultationId, second.ConsultationId);
        result.Value!.Should().OnlyContain(d => d.Header.PatientId == patientId && d.Header.ConsultantName == "Dr. Test");
        await _repository.DidNotReceive().AddAsync(Arg.Any<OpdConsultationNote>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByPatientIdAsync_SkipsANoteWhoseConsultationCanNoLongerBeResolved()
    {
        var patientId = Guid.NewGuid();
        var resolvable = OpdConsultationNote.Create(Guid.NewGuid(), patientId, Guid.NewGuid(), createdBy: null);
        var orphaned = OpdConsultationNote.Create(Guid.NewGuid(), patientId, Guid.NewGuid(), createdBy: null);
        _repository.GetByPatientIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(new[] { resolvable, orphaned });
        _opdQueryService.GetConsultationDetailAsync(resolvable.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(resolvable.ConsultationId, patientId, resolvable.VisitId)));
        _opdQueryService.GetConsultationDetailAsync(orphaned.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Failure(PatientErrorCodes.ConsultationNotFound, "not found"));

        var result = await _sut.GetByPatientIdAsync(patientId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Should().ContainSingle().Which.Header.ConsultationId.Should().Be(resolvable.ConsultationId);
    }

    private void GivenCatalogService(Guid id, DiagnosticTestServiceType type, bool isActive = true) =>
        _diagnosticServiceService.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = id, Name = "Complete Blood Count", ServiceType = type, IsActive = isActive }));

    // OPD-02 (prescriptions) + OPD-01 (catalog-linked investigation) + OPD-03 (diagnosis name in
    // the response, so the UI never needs the admin-only Masters endpoints).
    [Fact]
    public async Task SaveDraftAsync_WithPrescriptionsAndACatalogInvestigation_PersistsThemAndResolvesTheDiagnosisName()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var diagnosisId = Guid.NewGuid();
        _diagnosisService.GetByIdAsync(diagnosisId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosisResponse>.Success(new DiagnosisResponse { Id = diagnosisId, Name = "Acute otitis media", IcdCode = "H66.9" }));
        var serviceId = Guid.NewGuid();
        GivenCatalogService(serviceId, DiagnosticTestServiceType.Laboratory);

        var request = new SaveOpdConsultationRequest
        {
            Diagnoses = [new OpdConsultationDiagnosisRequest { DiagnosisId = diagnosisId, Type = OpdDiagnosisType.Primary }],
            Investigations = [new OpdConsultationInvestigationRequest { Name = "Complete Blood Count", Department = OpdInvestigationDepartment.Laboratory, Priority = OpdInvestigationPriority.Routine, ServiceId = serviceId }],
            Prescriptions =
            [
                new OpdConsultationPrescriptionRequest { DrugName = " Amoxicillin 500 mg ", Dose = "1 cap", Route = "Oral", Frequency = "1-1-1", DurationDays = 5, Instructions = "After food" },
            ],
        };

        var result = await _sut.SaveDraftAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var diagnosis = result.Value!.Diagnoses.Should().ContainSingle().Subject;
        diagnosis.DiagnosisName.Should().Be("Acute otitis media");
        diagnosis.IcdCode.Should().Be("H66.9");
        result.Value.Investigations.Should().ContainSingle().Which.ServiceId.Should().Be(serviceId);
        var prescription = result.Value.Prescriptions.Should().ContainSingle().Subject;
        prescription.DrugName.Should().Be("Amoxicillin 500 mg");
        prescription.Frequency.Should().Be("1-1-1");
        prescription.DurationDays.Should().Be(5);
    }

    [Fact]
    public async Task SaveDraftAsync_WithAnInvestigationServiceIdThatDoesNotExist_ReturnsInvalidInvestigation()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var serviceId = Guid.NewGuid();
        _diagnosticServiceService.GetByIdAsync(serviceId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Failure(MastersErrorCodes.NotFound, "not found"));

        var request = new SaveOpdConsultationRequest
        {
            Investigations = [new OpdConsultationInvestigationRequest { Name = "CBC", Department = OpdInvestigationDepartment.Laboratory, ServiceId = serviceId }],
        };

        var result = await _sut.SaveDraftAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.InvalidInvestigation);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaveDraftAsync_WithARadiologyServiceOnALaboratoryLine_ReturnsInvalidInvestigation()
    {
        var consultationId = Guid.NewGuid();
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
        var serviceId = Guid.NewGuid();
        GivenCatalogService(serviceId, DiagnosticTestServiceType.Radiology);

        var request = new SaveOpdConsultationRequest
        {
            Investigations = [new OpdConsultationInvestigationRequest { Name = "X-Ray Chest", Department = OpdInvestigationDepartment.Laboratory, ServiceId = serviceId }],
        };

        var result = await _sut.SaveDraftAsync(consultationId, request, actorId: null, CancellationToken.None);

        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.InvalidInvestigation);
    }

    [Fact]
    public async Task CreateDiagnosisAsync_WhenTheNameAlreadyExists_ReturnsTheExistingEntryWithoutCreating()
    {
        var existingId = Guid.NewGuid();
        _diagnosisService.GetPagedAsync(Arg.Any<DiagnosisListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<DiagnosisResponse>([new DiagnosisResponse { Id = existingId, Name = "Acute Otitis Media", IcdCode = "H66.9" }], 1, 100, 1));

        var result = await _sut.CreateDiagnosisAsync(new CreateOpdDiagnosisRequest { Name = "  acute otitis media " }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Id.Should().Be(existingId);
        await _diagnosisService.DidNotReceive().CreateAsync(Arg.Any<CreateDiagnosisRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDiagnosisAsync_WhenNoMatchExists_CreatesAnActiveCatalogEntry()
    {
        _diagnosisService.GetPagedAsync(Arg.Any<DiagnosisListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<DiagnosisResponse>([], 1, 100, 0));
        var createdId = Guid.NewGuid();
        _diagnosisService.CreateAsync(Arg.Any<CreateDiagnosisRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosisResponse>.Success(new DiagnosisResponse { Id = createdId, Name = "Impacted cerumen", IcdCode = "H61.2" }));

        var result = await _sut.CreateDiagnosisAsync(new CreateOpdDiagnosisRequest { Name = "Impacted cerumen", IcdCode = " H61.2 " }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Id.Should().Be(createdId);
        await _diagnosisService.Received(1).CreateAsync(
            Arg.Is<CreateDiagnosisRequest>(r => r.Name == "Impacted cerumen" && r.IcdCode == "H61.2" && r.IsActive),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SearchDiagnosesAsync_QueriesOnlyActiveEntriesWithTheSearchTerm()
    {
        _diagnosisService.GetPagedAsync(Arg.Any<DiagnosisListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<DiagnosisResponse>([new DiagnosisResponse { Id = Guid.NewGuid(), Name = "Acute otitis media", IcdCode = "H66.9" }], 1, 100, 1));

        var result = await _sut.SearchDiagnosesAsync(" H66 ", CancellationToken.None);

        result.Should().ContainSingle().Which.IcdCode.Should().Be("H66.9");
        await _diagnosisService.Received(1).GetPagedAsync(Arg.Is<DiagnosisListQuery>(q => q.IsActive == true && q.Search == "H66"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetBillableInvestigationsAsync_ReturnsEachCatalogLinkedServiceOnceWithTheOrderingConsultant()
    {
        var visitId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();
        var first = OpdConsultationNote.Create(Guid.NewGuid(), patientId, visitId, createdBy: null);
        first.ReplaceInvestigations(
            [
                OpdConsultationInvestigation.Create(first.Id, "Complete Blood Count", OpdInvestigationDepartment.Laboratory, OpdInvestigationPriority.Urgent, serviceId),
                OpdConsultationInvestigation.Create(first.Id, "Free-text test", OpdInvestigationDepartment.Laboratory, OpdInvestigationPriority.Routine),
            ],
            updatedBy: null);
        var second = OpdConsultationNote.Create(Guid.NewGuid(), patientId, visitId, createdBy: null);
        second.ReplaceInvestigations([OpdConsultationInvestigation.Create(second.Id, "Complete Blood Count", OpdInvestigationDepartment.Laboratory, OpdInvestigationPriority.Routine, serviceId)], updatedBy: null);
        _repository.GetByVisitIdAsync(visitId, Arg.Any<CancellationToken>()).Returns(new[] { first, second });
        var firstItem = NewListItem(first.ConsultationId, patientId, visitId);
        _opdQueryService.GetConsultationDetailAsync(first.ConsultationId, Arg.Any<CancellationToken>()).Returns(Result<OpdPatientListItem>.Success(firstItem));
        _opdQueryService.GetConsultationDetailAsync(second.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Success(NewListItem(second.ConsultationId, patientId, visitId)));

        var result = await _sut.GetBillableInvestigationsAsync(visitId, CancellationToken.None);

        var line = result.Should().ContainSingle().Subject;
        line.ServiceId.Should().Be(serviceId);
        line.ConsultantId.Should().Be(firstItem.ConsultantId);
        line.Priority.Should().Be(OpdInvestigationPriority.Urgent);
    }

    /* ------------------------------------------------------------ OP test done label (ADR-273) */

    private static readonly DateTime VisitTime = new(2026, 12, 25, 4, 45, 0, DateTimeKind.Utc);

    private static VisitConsultationResponse VisitLine(Guid consultantId, int? token = null, OpdConsultationStatus status = OpdConsultationStatus.Waiting) => new()
    {
        Id = Guid.NewGuid(),
        ConsultantId = consultantId,
        AppointmentTime = VisitTime,
        Status = status,
        TokenNumber = token,
        TokenLabel = token is null ? null : $"R-{token}",
    };

    private (Guid PatientId, Guid VisitId) GivenVisit(VisitType visitType, string? visitNumber, params VisitConsultationResponse[] lines)
    {
        var (patientId, visitId) = (Guid.NewGuid(), Guid.NewGuid());
        _patientService.GetByIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(Result<PatientResponse>.Success(
            new PatientResponse { Id = patientId, Title = Title.Mrs, FirstName = "Kala", LastName = "Devi", Age = 56, Gender = Gender.Female }));
        _patientVisitService.GetByIdAsync(patientId, visitId, Arg.Any<CancellationToken>()).Returns(Result<PatientVisitResponse>.Success(
            new PatientVisitResponse { VisitId = visitId, PatientId = patientId, VisitType = visitType, VisitNumber = visitNumber, Consultations = lines, CreatedAt = VisitTime.AddHours(-1) }));
        return (patientId, visitId);
    }

    private Guid GivenConsultant(string name)
    {
        var id = Guid.NewGuid();
        _consultantService.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = id, Name = name }));
        return id;
    }

    private Guid GivenDiagnosis(string name)
    {
        var id = Guid.NewGuid();
        _diagnosisService.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns(Result<DiagnosisResponse>.Success(new DiagnosisResponse { Id = id, Name = name }));
        return id;
    }

    private void GivenNote(Guid consultationId, string? complaints, params (Guid Id, OpdDiagnosisType Type)[] diagnoses)
    {
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.SaveDetails(
            heightCm: null, weightKg: null, pulseRate: null, bloodPressure: null, temperatureF: null, spO2Percent: null,
            presentingComplaints: complaints, clinicalHistory: null, examinationFindings: null, planOfManagement: null,
            reviewDate: null, followUpInstructions: null, emergencyReviewInstructions: null,
            referralDepartmentId: null, referralConsultantId: null, referralReason: null, updatedBy: null);
        note.ReplaceDiagnoses(diagnoses.Select(d => OpdConsultationDiagnosis.Create(note.Id, d.Id, d.Type)).ToList(), updatedBy: null);
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns(note);
    }

    [Fact]
    public async Task GetVisitLabelAsync_TakesTheTokenAndCaseFromTheBilledDoctorsConsultation()
    {
        var other = VisitLine(GivenConsultant("Dr. S. Meena"), token: 1);
        var billedDoctor = GivenConsultant("Dr. Arun Kumar");
        var billed = VisitLine(billedDoctor, token: 3);
        var (patientId, visitId) = GivenVisit(VisitType.OP, "OP-2026-12", other, billed);
        GivenNote(other.Id, complaints: "Knee pain");
        GivenNote(billed.Id, "Fever for three days", (GivenDiagnosis("Anaemia"), OpdDiagnosisType.Secondary), (GivenDiagnosis("Fever"), OpdDiagnosisType.Primary));

        var label = await _sut.GetVisitLabelAsync(patientId, visitId, billedDoctor, CancellationToken.None);

        label.Should().Be(new VisitLabelResponse
        {
            PatientName = "Kala Devi",
            Age = 56,
            Gender = Gender.Female,
            VisitType = VisitType.OP,
            VisitNumber = "OP-2026-12",
            TokenLabel = "R-3",
            VisitedAt = VisitTime,
            ConsultantName = "Dr. Arun Kumar",
            Case = "Fever",
        });
    }

    [Fact]
    public async Task GetVisitLabelAsync_WithNoDiagnosis_GivesTheComplaintsOnOneLine()
    {
        var line = VisitLine(GivenConsultant("Dr. Arun Kumar"));
        var (patientId, visitId) = GivenVisit(VisitType.OP, "OP-2026-12", line);
        GivenNote(line.Id, complaints: " Fever\r\n  and cough ");

        var label = await _sut.GetVisitLabelAsync(patientId, visitId, line.ConsultantId, CancellationToken.None);

        label.Case.Should().Be("Fever and cough");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetVisitLabelAsync_BeforeTheDoctorEntersAnything_LeavesTheCaseBlankAndCreatesNoNote(bool emptyNote)
    {
        var line = VisitLine(GivenConsultant("Dr. Arun Kumar"));
        var (patientId, visitId) = GivenVisit(VisitType.OP, visitNumber: null, line);
        if (emptyNote) GivenNote(line.Id, complaints: "  ");

        var label = await _sut.GetVisitLabelAsync(patientId, visitId, line.ConsultantId, CancellationToken.None);

        label.Case.Should().BeNull();
        label.VisitNumber.Should().BeNull();
        label.TokenLabel.Should().BeNull();
        label.PatientName.Should().Be("Kala Devi");
        await _repository.DidNotReceive().AddAsync(Arg.Any<OpdConsultationNote>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetVisitLabelAsync_WhenTheBilledDoctorIsntOnTheVisit_UsesTheVisitsLiveConsultationButNamesTheBilledDoctor()
    {
        var cancelled = VisitLine(Guid.NewGuid(), token: 1, status: OpdConsultationStatus.Cancelled);
        var seen = VisitLine(Guid.NewGuid(), token: 2);
        var (patientId, visitId) = GivenVisit(VisitType.OP, "OP-2026-12", cancelled, seen);

        var label = await _sut.GetVisitLabelAsync(patientId, visitId, GivenConsultant("Dr. S. Meena"), CancellationToken.None);

        label.TokenLabel.Should().Be("R-2");
        label.ConsultantName.Should().Be("Dr. S. Meena");
    }

    [Fact]
    public async Task GetVisitLabelAsync_ForAnIpVisitWithNoConsultation_GivesItsIpNoAndTheDayItWasRecorded()
    {
        var (patientId, visitId) = GivenVisit(VisitType.IP, "IP-2026-13");

        var label = await _sut.GetVisitLabelAsync(patientId, visitId, consultantId: null, CancellationToken.None);

        label.VisitType.Should().Be(VisitType.IP);
        label.VisitNumber.Should().Be("IP-2026-13");
        label.VisitedAt.Should().Be(VisitTime.AddHours(-1));
        label.ConsultantName.Should().BeNull();
    }

    [Fact]
    public async Task GetVisitLabelAsync_ForABillWithNoVisitBehindIt_StillNamesThePatient()
    {
        // Such a bill holds the patient's own id as its visit.
        var (patientId, _) = GivenVisit(VisitType.OP, "OP-2026-12");
        _patientVisitService.GetByIdAsync(patientId, patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Failure(PatientErrorCodes.VisitNotFound, "not found"));

        var label = await _sut.GetVisitLabelAsync(patientId, patientId, consultantId: null, CancellationToken.None);

        label.Should().Be(new VisitLabelResponse { PatientName = "Kala Devi", Age = 56, Gender = Gender.Female });
    }

    /* ------------------------------------------------------------ Scheduled visits */

    /// <summary>A note whose consultation has a review date, as the doctor's follow-up sets it.</summary>
    private static OpdConsultationNote ScheduledNote(Guid consultationId, DateOnly reviewDate, string? followUp = null)
    {
        var note = OpdConsultationNote.Create(consultationId, Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.SaveDetails(
            heightCm: null, weightKg: null, pulseRate: null, bloodPressure: null, temperatureF: null, spO2Percent: null,
            presentingComplaints: null, clinicalHistory: null, examinationFindings: null, planOfManagement: null,
            reviewDate: reviewDate, followUpInstructions: followUp, emergencyReviewInstructions: null,
            referralDepartmentId: null, referralConsultantId: null, referralReason: null, updatedBy: null);
        return note;
    }

    private OpdPatientListItem GivenHeader(OpdConsultationNote note, string patientName = "Test Patient", string uhid = "P-2026-000001", Guid? consultantId = null)
    {
        var item = NewListItem(note.ConsultationId, note.PatientId, note.VisitId) with { PatientName = patientName, Uhid = uhid };
        if (consultantId is { } id)
        {
            item = item with { ConsultantId = id };
        }

        _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(Result<OpdPatientListItem>.Success(item));
        return item;
    }

    [Fact]
    public async Task GetScheduledVisitsAsync_ReturnsEachReviewDateWithItsPatientConsultantAndNotes()
    {
        var from = new DateOnly(2026, 10, 22);
        var note = ScheduledNote(Guid.NewGuid(), new DateOnly(2026, 10, 25), followUp: "Review with CBC report");
        _repository.GetWithReviewDateFromAsync(from, Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([note]);
        var header = GivenHeader(note, patientName: "Anitha R");

        var result = await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = from }, CancellationToken.None);

        var visit = result.Should().ContainSingle().Subject;
        visit.ScheduledDate.Should().Be(new DateOnly(2026, 10, 25));
        visit.PatientName.Should().Be("Anitha R");
        visit.Age.Should().Be(header.Age);
        visit.Gender.Should().Be("Female");
        visit.Uhid.Should().Be(header.Uhid);
        visit.DepartmentName.Should().Be(header.DepartmentName);
        visit.ConsultantName.Should().Be(header.ConsultantName);
        visit.Notes.Should().Be("Review with CBC report");
    }

    // A Consultant's own list: the controller forces their ConsultantId into the query.
    [Fact]
    public async Task GetScheduledVisitsAsync_WithAConsultant_ReturnsOnlyThatConsultantsVisits()
    {
        var from = new DateOnly(2026, 10, 22);
        var mine = ScheduledNote(Guid.NewGuid(), from);
        var theirs = ScheduledNote(Guid.NewGuid(), from);
        _repository.GetWithReviewDateFromAsync(from, Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([mine, theirs]);
        var consultantId = Guid.NewGuid();
        GivenHeader(mine, consultantId: consultantId);
        GivenHeader(theirs);

        var result = await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = from, ConsultantId = consultantId }, CancellationToken.None);

        result.Should().ContainSingle().Which.ConsultationId.Should().Be(mine.ConsultationId);
    }

    [Fact]
    public async Task GetScheduledVisitsAsync_WithASearch_MatchesUhid()
    {
        var from = new DateOnly(2026, 10, 22);
        var match = ScheduledNote(Guid.NewGuid(), from);
        var other = ScheduledNote(Guid.NewGuid(), from);
        _repository.GetWithReviewDateFromAsync(from, Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([match, other]);
        GivenHeader(match, uhid: "P-2026-040121");
        GivenHeader(other, uhid: "P-2026-000777");

        var result = await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = from, Search = "040121" }, CancellationToken.None);

        result.Should().ContainSingle().Which.ConsultationId.Should().Be(match.ConsultationId);
    }

    [Fact]
    public async Task GetScheduledVisitsAsync_SkipsAConsultationThatCanNoLongerBeFound()
    {
        var from = new DateOnly(2026, 10, 22);
        var note = ScheduledNote(Guid.NewGuid(), from);
        _repository.GetWithReviewDateFromAsync(from, Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([note]);
        _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Failure(PatientErrorCodes.ConsultationNotFound, "not found"));

        var result = await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = from }, CancellationToken.None);

        result.Should().BeEmpty();
    }

    // Only today onward: a past From can't pull visits whose day has already gone.
    [Fact]
    public async Task GetScheduledVisitsAsync_WithAPastFrom_StartsFromTheHospitalsToday()
    {
        _repository.GetWithReviewDateFromAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = new DateOnly(2026, 10, 1) }, CancellationToken.None);

        await _repository.Received(1).GetWithReviewDateFromAsync(new DateOnly(2026, 10, 22), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // 01:30 IST on 22 Oct is still 21 Oct in UTC (the VPS's zone) — the list must start on 22 Oct.
    [Fact]
    public async Task GetScheduledVisitsAsync_WithNoFrom_StartsFromTodayInIndiaNotUtc()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 10, 21, 20, 0, 0, TimeSpan.Zero);
        _repository.GetWithReviewDateFromAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery(), CancellationToken.None);

        await _repository.Received(1).GetWithReviewDateFromAsync(new DateOnly(2026, 10, 22), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetScheduledVisitsAsync_WithAFutureFrom_KeepsIt()
    {
        var from = new DateOnly(2026, 10, 30);
        _repository.GetWithReviewDateFromAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = from }, CancellationToken.None);

        await _repository.Received(1).GetWithReviewDateFromAsync(from, Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // The filter bar's To Date ends the list there.
    [Fact]
    public async Task GetScheduledVisitsAsync_WithATo_PassesItAsTheLastDate()
    {
        var to = new DateOnly(2026, 10, 29);
        _repository.GetWithReviewDateFromAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetScheduledVisitsAsync(new ScheduledVisitQuery { From = new DateOnly(2026, 10, 22), To = to }, CancellationToken.None);

        await _repository.Received(1).GetWithReviewDateFromAsync(new DateOnly(2026, 10, 22), to, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // A range that ended before today has no upcoming visits — and isn't widened to today on.
    [Fact]
    public async Task GetScheduledVisitsAsync_WithAToBeforeToday_ReturnsNothing()
    {
        var result = await _sut.GetScheduledVisitsAsync(
            new ScheduledVisitQuery { From = new DateOnly(2026, 10, 1), To = new DateOnly(2026, 10, 21) },
            CancellationToken.None);

        result.Should().BeEmpty();
        await _repository.DidNotReceive().GetWithReviewDateFromAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    /* ------------------------------------------------------------ Mark patient */

    [Fact]
    public async Task MarkPatientAsync_SetsTheMarkAndReason()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);
        var actorId = Guid.NewGuid();

        var result = await _sut.MarkPatientAsync(note.ConsultationId, new MarkPatientRequest { Reason = "  Needs a cardiology review  " }, actorId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.MarkedAt.Should().NotBeNull();
        result.Value.MarkedBy.Should().Be(actorId);
        result.Value.MarkReason.Should().Be("Needs a cardiology review");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MarkPatientAsync_WithNoReason_StillMarks()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.MarkPatientAsync(note.ConsultationId, new MarkPatientRequest { Reason = "   " }, actorId: null, CancellationToken.None);

        result.Value!.MarkedAt.Should().NotBeNull();
        result.Value.MarkReason.Should().BeNull();
    }

    // The mark isn't clinical content, so a Completed consultation can still be marked.
    [Fact]
    public async Task MarkPatientAsync_OnACompletedNote_Marks()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Complete(updatedBy: null);
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.MarkPatientAsync(note.ConsultationId, new MarkPatientRequest { Reason = "Defaulter" }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(OpdConsultationNoteStatus.Completed);
        result.Value.MarkReason.Should().Be("Defaulter");
    }

    [Fact]
    public async Task MarkPatientAsync_WhenAlreadyMarked_UpdatesTheReasonAndKeepsTheFirstMark()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        var firstActor = Guid.NewGuid();
        note.Mark("First reason", firstActor);
        var firstMarkedAt = note.MarkedAt;
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.MarkPatientAsync(note.ConsultationId, new MarkPatientRequest { Reason = "Second reason" }, Guid.NewGuid(), CancellationToken.None);

        result.Value!.MarkedAt.Should().Be(firstMarkedAt);
        result.Value.MarkedBy.Should().Be(firstActor);
        result.Value.MarkReason.Should().Be("Second reason");
    }

    [Fact]
    public async Task MarkPatientAsync_WhenNoNoteExists_ReturnsNotFound()
    {
        var consultationId = Guid.NewGuid();
        _repository.GetByConsultationIdAsync(consultationId, Arg.Any<CancellationToken>()).Returns((OpdConsultationNote?)null);

        var result = await _sut.MarkPatientAsync(consultationId, new MarkPatientRequest(), actorId: null, CancellationToken.None);

        result.ErrorCode.Should().Be(OpdConsultationErrorCodes.NotFound);
    }

    [Fact]
    public async Task UnmarkPatientAsync_ClearsTheMarkAndReason()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Mark("Reason", Guid.NewGuid());
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.UnmarkPatientAsync(note.ConsultationId, actorId: null, CancellationToken.None);

        result.Value!.MarkedAt.Should().BeNull();
        result.Value.MarkedBy.Should().BeNull();
        result.Value.MarkReason.Should().BeNull();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnmarkPatientAsync_WhenNotMarked_SucceedsWithoutSaving()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.UnmarkPatientAsync(note.ConsultationId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // SaveDraft's full-record update must not wipe a mark set from the same page.
    [Fact]
    public async Task SaveDraftAsync_KeepsAnExistingMark()
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Mark("Reason", Guid.NewGuid());
        _repository.GetByConsultationIdAsync(note.ConsultationId, Arg.Any<CancellationToken>()).Returns(note);

        var result = await _sut.SaveDraftAsync(note.ConsultationId, new SaveOpdConsultationRequest { PresentingComplaints = "Fever" }, actorId: null, CancellationToken.None);

        result.Value!.MarkedAt.Should().NotBeNull();
        result.Value.MarkReason.Should().Be("Reason");
    }

    /* ------------------------------------------------------------ Marked patients */

    private static OpdConsultationNote MarkedNote(string? reason = null)
    {
        var note = OpdConsultationNote.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), createdBy: null);
        note.Mark(reason, markedBy: null);
        return note;
    }

    [Fact]
    public async Task GetMarkedPatientsAsync_ReturnsEachMarkWithItsPatientConsultantAndReason()
    {
        var note = MarkedNote("Needs a cardiology review");
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([note]);
        var header = GivenHeader(note, patientName: "Anitha R");

        var result = await _sut.GetMarkedPatientsAsync(new MarkedPatientQuery(), CancellationToken.None);

        var row = result.Should().ContainSingle().Subject;
        row.ConsultationId.Should().Be(note.ConsultationId);
        row.MarkedAt.Should().Be(note.MarkedAt!.Value);
        row.Reason.Should().Be("Needs a cardiology review");
        row.PatientName.Should().Be("Anitha R");
        row.Gender.Should().Be("Female");
        row.Uhid.Should().Be(header.Uhid);
        row.DepartmentName.Should().Be(header.DepartmentName);
        row.ConsultantName.Should().Be(header.ConsultantName);
        row.AppointmentTime.Should().Be(header.AppointmentTime);
    }

    // A Consultant's own list: the controller forces their ConsultantId into the query.
    [Fact]
    public async Task GetMarkedPatientsAsync_WithAConsultant_ReturnsOnlyThatConsultantsPatients()
    {
        var mine = MarkedNote();
        var theirs = MarkedNote();
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([mine, theirs]);
        var consultantId = Guid.NewGuid();
        GivenHeader(mine, consultantId: consultantId);
        GivenHeader(theirs);

        var result = await _sut.GetMarkedPatientsAsync(new MarkedPatientQuery { ConsultantId = consultantId }, CancellationToken.None);

        result.Should().ContainSingle().Which.ConsultationId.Should().Be(mine.ConsultationId);
    }

    [Fact]
    public async Task GetMarkedPatientsAsync_WithASearch_MatchesPatientName()
    {
        var match = MarkedNote();
        var other = MarkedNote();
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([match, other]);
        GivenHeader(match, patientName: "Murugan S");
        GivenHeader(other, patientName: "Lakshmi K");

        var result = await _sut.GetMarkedPatientsAsync(new MarkedPatientQuery { Search = "murugan" }, CancellationToken.None);

        result.Should().ContainSingle().Which.ConsultationId.Should().Be(match.ConsultationId);
    }

    [Fact]
    public async Task GetMarkedPatientsAsync_SkipsAConsultationThatCanNoLongerBeFound()
    {
        var note = MarkedNote();
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([note]);
        _opdQueryService.GetConsultationDetailAsync(note.ConsultationId, Arg.Any<CancellationToken>())
            .Returns(Result<OpdPatientListItem>.Failure(PatientErrorCodes.ConsultationNotFound, "not found"));

        var result = await _sut.GetMarkedPatientsAsync(new MarkedPatientQuery(), CancellationToken.None);

        result.Should().BeEmpty();
    }

    // From/To are India calendar days: 20 Oct IST starts at 18:30 UTC on 19 Oct, and To 22 Oct
    // runs up to (not including) the start of 23 Oct IST — 18:30 UTC on 22 Oct.
    [Fact]
    public async Task GetMarkedPatientsAsync_WithFromAndTo_FiltersByTheIndiaDaysTheMarksWereMade()
    {
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetMarkedPatientsAsync(
            new MarkedPatientQuery { From = new DateOnly(2026, 10, 20), To = new DateOnly(2026, 10, 22) },
            CancellationToken.None);

        await _repository.Received(1).GetMarkedAsync(
            new DateTime(2026, 10, 19, 18, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 10, 22, 18, 30, 0, DateTimeKind.Utc),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMarkedPatientsAsync_WithNoDates_HasNoDateBounds()
    {
        _repository.GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);

        await _sut.GetMarkedPatientsAsync(new MarkedPatientQuery(), CancellationToken.None);

        await _repository.Received(1).GetMarkedAsync(null, null, Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMarkedPatientsAsync_WithAToBeforeTheFrom_ReturnsNothing()
    {
        var result = await _sut.GetMarkedPatientsAsync(
            new MarkedPatientQuery { From = new DateOnly(2026, 10, 22), To = new DateOnly(2026, 10, 20) },
            CancellationToken.None);

        result.Should().BeEmpty();
        await _repository.DidNotReceive().GetMarkedAsync(Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }
}
