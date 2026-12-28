using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Application.Abstractions;
using HMS.Modules.DischargeSummary.Contracts;
using HMS.Modules.DischargeSummary.Domain;
using HMS.Modules.IPD.Application;
using HMS.Modules.Patients.Application;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;
using AdmissionResponse = HMS.Modules.IPD.Contracts.AdmissionResponse;
using AdmissionStatus = HMS.Modules.IPD.Contracts.AdmissionStatus;
using PatientResponse = HMS.Modules.Patients.Contracts.PatientResponse;

namespace HMS.UnitTests.Modules.DischargeSummary.Application;

public class DischargeSummaryServiceTests
{
    private readonly IDischargeSummaryRepository _repository = Substitute.For<IDischargeSummaryRepository>();
    private readonly IAdmissionService _admissionService = Substitute.For<IAdmissionService>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IDischargeSummaryTemplateResolver _templateResolver = Substitute.For<IDischargeSummaryTemplateResolver>();
    private readonly IOrthopaedicPrefillService _orthopaedicPrefillService = Substitute.For<IOrthopaedicPrefillService>();
    private readonly ILogger<DischargeSummaryService> _logger = Substitute.For<ILogger<DischargeSummaryService>>();
    private readonly DischargeSummaryService _sut;

    private readonly Guid _admissionId = Guid.NewGuid();
    private readonly Guid _patientId = Guid.NewGuid();

    public DischargeSummaryServiceTests()
    {
        _sut = new DischargeSummaryService(_repository, _admissionService, _patientService, _templateResolver, _orthopaedicPrefillService, _logger);

        // Happy-path defaults: a Discharged admission with no existing summary, and a valid
        // patient. Each failure-path test overrides the relevant substitute.
        _admissionService.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<AdmissionResponse>.Success(new AdmissionResponse
            {
                Id = _admissionId,
                PatientId = _patientId,
                Status = AdmissionStatus.Discharged,
                FinalDiagnosis = "Acute appendicitis",
            }));
        _repository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns((HMS.Modules.DischargeSummary.Domain.DischargeSummary?)null);
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { FirstName = "John", LastName = "Doe" }));
    }

    [Fact]
    public async Task CreateDraftAsync_WithDischargedAdmissionAndNoExisting_CreatesDraftWithPrefilledFinalDiagnosis()
    {
        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(DischargeSummaryStatus.Draft);
        result.Value.FinalDiagnosis.Should().Be("Acute appendicitis");
        result.Value.AdmissionId.Should().Be(_admissionId);
        result.Value.PatientId.Should().Be(_patientId);
        await _repository.Received(1).AddAsync(Arg.Any<HMS.Modules.DischargeSummary.Domain.DischargeSummary>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_ForAnotherDepartment_IsStandardAndTakesNoOrthopaedicPrefill()
    {
        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.Value!.Template.Should().Be(DischargeSummaryTemplate.Standard);
        result.Value.ChiefComplaints.Should().BeNull();
        await _orthopaedicPrefillService.DidNotReceive().BuildAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_ForOrthopaedics_FillsTheDraftFromTheRecords()
    {
        _templateResolver.ResolveForDepartmentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(DischargeSummaryTemplate.Orthopaedic);
        _orthopaedicPrefillService.BuildAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>()).Returns(new DischargeSummaryPrefill
        {
            ReportHeaderJson = """{"referralDoctor":"Dr. Selvakumar"}""",
            ChiefComplaints = "Pain in the right hip",
            PulseRate = 82,
        });

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.Value!.Template.Should().Be(DischargeSummaryTemplate.Orthopaedic);
        result.Value.FinalDiagnosis.Should().Be("Acute appendicitis");
        result.Value.ChiefComplaints.Should().Be("Pain in the right hip");
        result.Value.PulseRate.Should().Be(82);
        result.Value.ReportHeader.ReferralDoctor.Should().Be("Dr. Selvakumar");
        result.Value.ReportHeader.PatientName.Should().BeNull();
        result.Value.UpdatedAt.Should().BeNull("a prefilled draft hasn't been edited yet");
    }

    [Fact]
    public async Task UpdateAsync_KeepsTheOrthopaedicFields()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Initial", null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);
        _templateResolver.ResolveForAdmissionAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(DischargeSummaryTemplate.Orthopaedic);

        var result = await _sut.UpdateAsync(
            summary.Id,
            new UpdateDischargeSummaryRequest
            {
                ReportHeader = new DischargeSummaryReportHeader { WardBed = " Deluxe / 204 ", DrugAllergy = "" },
                ProceduresDone = "Right hemiarthroplasty",
                DevelopmentalHistory = "Normal",
                ImmunizationHistory = "Up to date",
                HeadToFootExamination = "No other injury",
                ScrubNurse = "Muthulakshmi",
                Medications = [new DischargeMedicationRequest { DrugName = "Aceclofenac", Dose = "100mg", Route = "Oral", Frequency = " BD " }],
            },
            actorId: null,
            CancellationToken.None);

        var saved = result.Value!;
        saved.Template.Should().Be(DischargeSummaryTemplate.Orthopaedic);
        saved.ReportHeader.WardBed.Should().Be("Deluxe / 204");
        saved.ReportHeader.DrugAllergy.Should().Be("", "a detail the doctor cleared stays cleared");
        saved.ReportHeader.PatientName.Should().BeNull("it still follows the patient's record");
        saved.ProceduresDone.Should().Be("Right hemiarthroplasty");
        saved.DevelopmentalHistory.Should().Be("Normal");
        saved.ImmunizationHistory.Should().Be("Up to date");
        saved.HeadToFootExamination.Should().Be("No other injury");
        saved.ScrubNurse.Should().Be("Muthulakshmi");
        saved.Medications.Single().Frequency.Should().Be("BD");
    }

    [Fact]
    public async Task CreateDraftAsync_WhenAdmissionDoesNotExist_ReturnsInvalidAdmissionFailure()
    {
        _admissionService.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<AdmissionResponse>.Failure("IPD.NOT_FOUND", "not found"));

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.InvalidAdmission);
        await _repository.DidNotReceive().AddAsync(Arg.Any<HMS.Modules.DischargeSummary.Domain.DischargeSummary>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_WhenAdmissionNotDischarged_ReturnsAdmissionNotDischargedFailure()
    {
        _admissionService.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<AdmissionResponse>.Success(new AdmissionResponse
            {
                Id = _admissionId,
                PatientId = _patientId,
                Status = AdmissionStatus.Admitted,
            }));

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.AdmissionNotDischarged);
        await _repository.DidNotReceive().AddAsync(Arg.Any<HMS.Modules.DischargeSummary.Domain.DischargeSummary>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_WhenSummaryAlreadyExistsForAdmission_ReturnsAlreadyExistsFailure()
    {
        var existing = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, null, null);
        _repository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(existing);

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.AlreadyExists);
        await _repository.DidNotReceive().AddAsync(Arg.Any<HMS.Modules.DischargeSummary.Domain.DischargeSummary>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_WhenPatientDoesNotExist_ReturnsInvalidPatientFailure()
    {
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Failure("PATIENTS.NOT_FOUND", "not found"));

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.InvalidPatient);
        await _repository.DidNotReceive().AddAsync(Arg.Any<HMS.Modules.DischargeSummary.Domain.DischargeSummary>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByIdAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((HMS.Modules.DischargeSummary.Domain.DischargeSummary?)null);

        var result = await _sut.GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotFound);
    }

    [Fact]
    public async Task UpdateAsync_WhenDraft_AppliesClinicalDetails()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Initial", null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.UpdateAsync(
            summary.Id,
            new UpdateDischargeSummaryRequest
            {
                FinalDiagnosis = "Updated diagnosis",
                ChiefComplaints = "Fever",
                BloodPressure = "118/76",
                ConditionAtDischarge = "Stable",
            },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.FinalDiagnosis.Should().Be("Updated diagnosis");
        result.Value.ChiefComplaints.Should().Be("Fever");
        result.Value.BloodPressure.Should().Be("118/76");
        result.Value.ConditionAtDischarge.Should().Be("Stable");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ReplacesTheFullMedicationList()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Initial", null);
        var existingLine = HMS.Modules.DischargeSummary.Domain.DischargeMedication.Create(
            summary.Id, 1, "OldDrug", "10mg", "Oral", 1, 1, 1, 1, 3, FoodInstruction.BeforeFood, null);
        summary.ReplaceMedications([existingLine], updatedBy: null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.UpdateAsync(
            summary.Id,
            new UpdateDischargeSummaryRequest
            {
                Medications =
                [
                    new DischargeMedicationRequest
                    {
                        SortOrder = 1,
                        DrugName = "Paracetamol",
                        Dose = "500mg",
                        Route = "Oral",
                        MorningQty = 1,
                        NoonQty = 0,
                        EveningQty = 1,
                        NightQty = 1,
                        DurationDays = 5,
                        FoodInstruction = FoodInstruction.AfterFood,
                    },
                    new DischargeMedicationRequest
                    {
                        SortOrder = 2,
                        DrugName = "Amoxicillin",
                        Dose = "250mg",
                        Route = "Oral",
                        MorningQty = 1,
                        NoonQty = 1,
                        EveningQty = 1,
                        NightQty = 0,
                        DurationDays = 7,
                        FoodInstruction = FoodInstruction.BeforeFood,
                    },
                ],
            },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Medications.Should().HaveCount(2);
        result.Value.Medications.Should().NotContain(m => m.DrugName == "OldDrug");
        result.Value.Medications.Should().Contain(m => m.DrugName == "Paracetamol" && m.FoodInstruction == FoodInstruction.AfterFood);
        result.Value.Medications.Should().Contain(m => m.DrugName == "Amoxicillin" && m.DurationDays == 7);
    }

    [Fact]
    public async Task UpdateAsync_WithEmptyMedicationsList_ClearsExistingMedications()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Initial", null);
        var existingLine = HMS.Modules.DischargeSummary.Domain.DischargeMedication.Create(
            summary.Id, 1, "OldDrug", "10mg", "Oral", 1, 1, 1, 1, 3, FoodInstruction.BeforeFood, null);
        summary.ReplaceMedications([existingLine], updatedBy: null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Medications.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_WhenAlreadyFinalized_ReturnsNotDraftFailure()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Diagnosis", null);
        summary.Finalize(null, null, null, DateTime.UtcNow, null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotDraft);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((HMS.Modules.DischargeSummary.Domain.DischargeSummary?)null);

        var result = await _sut.UpdateAsync(Guid.NewGuid(), new UpdateDischargeSummaryRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotFound);
    }

    [Fact]
    public async Task FinalizeAsync_WhenDraft_TransitionsToFinalizedAndStampsFields()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Diagnosis", null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);
        var actorId = Guid.NewGuid();
        var preparedBy = Guid.NewGuid();

        var result = await _sut.FinalizeAsync(
            summary.Id,
            new FinalizeDischargeSummaryRequest { PreparedByUserId = preparedBy },
            actorId,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(DischargeSummaryStatus.Finalized);
        result.Value.PreparedByUserId.Should().Be(preparedBy);
        result.Value.FinalizedByUserId.Should().Be(actorId);
        result.Value.FinalizedAt.Should().NotBeNull();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FinalizeAsync_WhenAlreadyFinalized_ReturnsAlreadyFinalizedFailure()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Diagnosis", null);
        summary.Finalize(null, null, null, DateTime.UtcNow, null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.FinalizeAsync(summary.Id, new FinalizeDischargeSummaryRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.AlreadyFinalized);
    }

    [Fact]
    public async Task FinalizeAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((HMS.Modules.DischargeSummary.Domain.DischargeSummary?)null);

        var result = await _sut.FinalizeAsync(Guid.NewGuid(), new FinalizeDischargeSummaryRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotFound);
    }
}
