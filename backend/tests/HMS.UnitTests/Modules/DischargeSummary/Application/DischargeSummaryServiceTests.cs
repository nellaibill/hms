using FluentAssertions;
using HMS.Modules.DischargeSummary.Application;
using HMS.Modules.DischargeSummary.Application.Abstractions;
using HMS.Modules.DischargeSummary.Application.Mapping;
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
    private readonly IDischargeSummaryPrefillService _prefillService = Substitute.For<IDischargeSummaryPrefillService>();
    private readonly ILogger<DischargeSummaryService> _logger = Substitute.For<ILogger<DischargeSummaryService>>();
    private readonly DischargeSummaryService _sut;

    private readonly Guid _admissionId = Guid.NewGuid();
    private readonly Guid _patientId = Guid.NewGuid();

    public DischargeSummaryServiceTests()
    {
        _sut = new DischargeSummaryService(_repository, _admissionService, _patientService, _templateResolver, _prefillService, _logger);
        DepartmentUses(DischargeSummaryTemplate.Standard);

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

    private void DepartmentUses(params DischargeSummaryTemplate[] forms)
    {
        _templateResolver.GetFormsForDepartmentAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(forms);
        _templateResolver.GetFormsForAdmissionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(forms);
    }

    private HMS.Modules.DischargeSummary.Domain.DischargeSummary ExistingDraft()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Initial", null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);
        return summary;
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
    public async Task CreateDraftAsync_ForAnotherDepartment_IsStandardAndTakesNoPrefill()
    {
        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.Value!.Template.Should().Be(DischargeSummaryTemplate.Standard);
        result.Value.ChiefComplaints.Should().BeNull();
        await _prefillService.DidNotReceive().BuildOrthopaedicAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>());
        await _prefillService.DidNotReceive().BuildObstetricsGynaecologyAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateDraftAsync_ForOrthopaedics_FillsTheDraftFromTheRecords()
    {
        DepartmentUses(DischargeSummaryTemplate.Orthopaedic);
        _prefillService.BuildOrthopaedicAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>()).Returns(new DischargeSummaryPrefill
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
        result.Value.ReportHeader.Consultant.Should().BeNull();
        result.Value.UpdatedAt.Should().BeNull("a prefilled draft hasn't been edited yet");
    }

    [Fact]
    public async Task UpdateAsync_KeepsTheOrthopaedicFields()
    {
        var summary = ExistingDraft();
        DepartmentUses(DischargeSummaryTemplate.Orthopaedic);

        var result = await _sut.UpdateAsync(
            summary.Id,
            new UpdateDischargeSummaryRequest
            {
                ReportHeader = new DischargeSummaryReportHeader { WardBed = " Deluxe / 204 ", DischargeStatus = "" },
                ProceduresDone = "Right hemiarthroplasty",
                DevelopmentalHistory = "Normal",
                ImmunizationHistory = "Up to date",
                HeadToFootExamination = "No other injury",
                ScrubNurse = "Muthulakshmi",
                Medications = [new DischargeMedicationRequest { DrugName = "Aceclofenac", Dose = "100mg", Route = "Oral", Frequency = " BD " }],
            },
            actorId: null,
            canEditAnyDay: false,
            CancellationToken.None);

        var saved = result.Value!;
        saved.Template.Should().Be(DischargeSummaryTemplate.Orthopaedic);
        saved.ReportHeader.WardBed.Should().Be("Deluxe / 204");
        saved.ReportHeader.DischargeStatus.Should().Be("", "a detail the doctor cleared stays cleared");
        saved.ReportHeader.Consultant.Should().BeNull("it still follows the admission");
        saved.ProceduresDone.Should().Be("Right hemiarthroplasty");
        saved.DevelopmentalHistory.Should().Be("Normal");
        saved.ImmunizationHistory.Should().Be("Up to date");
        saved.HeadToFootExamination.Should().Be("No other injury");
        saved.ScrubNurse.Should().Be("Muthulakshmi");
        saved.Medications.Single().Frequency.Should().Be("BD");
    }

    [Theory]
    [InlineData(DischargeSummaryTemplate.Obstetrics)]
    [InlineData(DischargeSummaryTemplate.Gynaecology)]
    public async Task CreateDraftAsync_ForOneOfTheTwo_OpensItsOwnFormFilledFromTheRecords(DischargeSummaryTemplate form)
    {
        DepartmentUses(form);
        _prefillService.BuildObstetricsGynaecologyAsync(Arg.Any<AdmissionResponse>(), Arg.Any<CancellationToken>()).Returns(new DischargeSummaryPrefill
        {
            ObstetricsGynaecologyJson = """{"treatmentGiven":"1. Inj. Paracetamol 1g IV","hbAtDischarge":"10.8"}""",
            HistoryOfPresentingIllness = "Pain in the lower abdomen",
        });

        var result = await _sut.CreateDraftAsync(_admissionId, actorId: null, CancellationToken.None);

        result.Value!.Template.Should().Be(form);
        result.Value.TemplateChoices.Should().BeEmpty("the department's name decides");
        result.Value.HistoryOfPresentingIllness.Should().Be("Pain in the lower abdomen");
        result.Value.ObstetricsGynaecology.TreatmentGiven.Should().Be("1. Inj. Paracetamol 1g IV");
        result.Value.ObstetricsGynaecology.HbAtDischarge.Should().Be("10.8");
        result.Value.ObstetricsGynaecology.PreviousDeliveries.Should().BeEmpty();
    }

    [Fact]
    public async Task ObsAndGyn_LeavesTheFormToBeChosen_AndKeepsTheChoice()
    {
        DepartmentUses(DischargeSummaryTemplate.Obstetrics, DischargeSummaryTemplate.Gynaecology);
        var summary = ExistingDraft();

        var opened = await _sut.GetByIdAsync(summary.Id, canEditAnyDay: false, CancellationToken.None);
        opened.Value!.Template.Should().Be(DischargeSummaryTemplate.Standard);
        opened.Value.TemplateChoices.Should().Equal(DischargeSummaryTemplate.Obstetrics, DischargeSummaryTemplate.Gynaecology);

        var early = await _sut.FinalizeAsync(summary.Id, new FinalizeDischargeSummaryRequest(), actorId: null, CancellationToken.None);
        early.ErrorCode.Should().Be(DischargeSummaryErrorCodes.FormNotChosen);
        summary.Status.Should().Be(DischargeSummaryStatus.Draft);

        var saved = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest { Template = DischargeSummaryTemplate.Gynaecology }, null, canEditAnyDay: false, CancellationToken.None);
        saved.Value!.Template.Should().Be(DischargeSummaryTemplate.Gynaecology);

        var savedAgain = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest(), null, canEditAnyDay: false, CancellationToken.None);
        savedAgain.Value!.Template.Should().Be(DischargeSummaryTemplate.Gynaecology, "a save that doesn't mention the form keeps it");

        var switched = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest { Template = DischargeSummaryTemplate.Obstetrics }, null, canEditAnyDay: false, CancellationToken.None);
        switched.Value!.Template.Should().Be(DischargeSummaryTemplate.Obstetrics);

        (await _sut.FinalizeAsync(summary.Id, new FinalizeDischargeSummaryRequest(), null, CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(DischargeSummaryTemplate.Orthopaedic)]
    [InlineData(DischargeSummaryTemplate.Standard)]
    public async Task UpdateAsync_IgnoresAFormTheDepartmentDoesNotUse(DischargeSummaryTemplate departments)
    {
        DepartmentUses(departments);
        var summary = ExistingDraft();

        var result = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest { Template = DischargeSummaryTemplate.Obstetrics }, null, canEditAnyDay: false, CancellationToken.None);

        result.Value!.Template.Should().Be(departments);
        summary.ChosenTemplate.Should().BeNull();
    }

    [Fact]
    public void ReportHeader_IgnoresPatientDetailsSavedBeforeTheyBecameReadOnly()
    {
        var header = ReportHeaderSerializer.Deserialize("""{"patientName":"Typed over","drugAllergy":"","wardBed":"Deluxe / 204"}""");

        header.Should().Be(new DischargeSummaryReportHeader { WardBed = "Deluxe / 204" });
    }

    [Fact]
    public async Task UpdateAsync_KeepsTheObstetricsAndGynaecologyFields()
    {
        DepartmentUses(DischargeSummaryTemplate.Obstetrics);
        var summary = ExistingDraft();

        var result = await _sut.UpdateAsync(
            summary.Id,
            new UpdateDischargeSummaryRequest
            {
                ObstetricsGynaecology = new ObstetricsGynaecologyDetails
                {
                    Indication = " Previous LSCS ",
                    Edc = "12/01/2027",
                    PsFindings = "   ",
                    PreviousDeliveries =
                    [
                        new PreviousDelivery { Year = "2022", ModeOfDelivery = "LSCS", BabyDetails = " Girl, 2.9 kg " },
                        new PreviousDelivery { Year = " " },
                    ],
                },
                Medications = [new DischargeMedicationRequest { DrugName = "Tab. Iron", Dose = "100mg", Route = "Oral", Quantity = " 30 " }],
            },
            actorId: null,
            canEditAnyDay: false,
            CancellationToken.None);

        var saved = result.Value!;
        saved.ObstetricsGynaecology.Indication.Should().Be("Previous LSCS");
        saved.ObstetricsGynaecology.Edc.Should().Be("12/01/2027");
        saved.ObstetricsGynaecology.PsFindings.Should().BeNull();
        saved.ObstetricsGynaecology.PreviousDeliveries.Should().ContainSingle("an empty row isn't a delivery")
            .Which.BabyDetails.Should().Be("Girl, 2.9 kg");
        saved.Medications.Single().Quantity.Should().Be("30");

        await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest { ObstetricsGynaecology = new ObstetricsGynaecologyDetails() }, null, canEditAnyDay: false, CancellationToken.None);
        summary.ObstetricsGynaecologyJson.Should().BeNull("nothing is stored for a blank form");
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

        var result = await _sut.GetByIdAsync(Guid.NewGuid(), canEditAnyDay: false, CancellationToken.None);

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
            canEditAnyDay: false,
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
            canEditAnyDay: false,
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

        var result = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest(), actorId: null, canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Medications.Should().BeEmpty();
    }

    private HMS.Modules.DischargeSummary.Domain.DischargeSummary ExistingFinalized(
        DateTime finalizedAt, DischargeSummaryTemplate? chosen = null)
    {
        var summary = ExistingDraft();
        summary.UpdateObstetricsGynaecologyDetails(chosen, null, null);
        summary.Finalize(Guid.NewGuid(), null, null, finalizedAt, Guid.NewGuid());
        return summary;
    }

    [Theory]
    [InlineData(DischargeSummaryTemplate.Standard)]
    [InlineData(DischargeSummaryTemplate.Orthopaedic)]
    [InlineData(DischargeSummaryTemplate.Obstetrics)]
    [InlineData(DischargeSummaryTemplate.Gynaecology)]
    public async Task UpdateAsync_FinalizedToday_SavesForAnyone_AndStaysFinalized(DischargeSummaryTemplate form)
    {
        DepartmentUses(form);
        var finalizedAt = DateTime.UtcNow;
        var summary = ExistingFinalized(finalizedAt);
        var (preparedBy, finalizedBy) = (summary.PreparedByUserId, summary.FinalizedByUserId);

        var result = await _sut.UpdateAsync(
            summary.Id, new UpdateDischargeSummaryRequest { FinalDiagnosis = "Corrected" }, Guid.NewGuid(), canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.FinalDiagnosis.Should().Be("Corrected");
        result.Value.CanEdit.Should().BeTrue();
        // Correcting it doesn't finalize it anew, so it can't be kept open day after day.
        result.Value.Status.Should().Be(DischargeSummaryStatus.Finalized);
        result.Value.FinalizedAt.Should().Be(finalizedAt);
        result.Value.PreparedByUserId.Should().Be(preparedBy);
        result.Value.FinalizedByUserId.Should().Be(finalizedBy);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(DischargeSummaryTemplate.Standard)]
    [InlineData(DischargeSummaryTemplate.Orthopaedic)]
    [InlineData(DischargeSummaryTemplate.Obstetrics)]
    [InlineData(DischargeSummaryTemplate.Gynaecology)]
    public async Task UpdateAsync_FinalizedEarlier_SavesOnlyForAdmins(DischargeSummaryTemplate form)
    {
        DepartmentUses(form);
        var summary = ExistingFinalized(DateTime.UtcNow.AddDays(-3));
        var request = new UpdateDischargeSummaryRequest { FinalDiagnosis = "Corrected" };

        var refused = await _sut.UpdateAsync(summary.Id, request, null, canEditAnyDay: false, CancellationToken.None);

        refused.IsSuccess.Should().BeFalse();
        refused.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotDraft);
        refused.Error.Should().Contain("Only an Admin or Super Admin");
        summary.FinalDiagnosis.Should().Be("Initial");
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());

        var saved = await _sut.UpdateAsync(summary.Id, request, null, canEditAnyDay: true, CancellationToken.None);

        saved.IsSuccess.Should().BeTrue();
        saved.Value!.FinalDiagnosis.Should().Be("Corrected");
        saved.Value.CanEdit.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_AfterFinalizing_KeepsTheChosenForm()
    {
        DepartmentUses(DischargeSummaryTemplate.Obstetrics, DischargeSummaryTemplate.Gynaecology);
        var summary = ExistingFinalized(DateTime.UtcNow, DischargeSummaryTemplate.Obstetrics);

        var result = await _sut.UpdateAsync(
            summary.Id, new UpdateDischargeSummaryRequest { Template = DischargeSummaryTemplate.Gynaecology }, null, canEditAnyDay: true, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Template.Should().Be(DischargeSummaryTemplate.Obstetrics);
    }

    [Theory]
    [InlineData(0, false, true)]
    [InlineData(0, true, true)]
    [InlineData(-3, false, false)]
    [InlineData(-3, true, true)]
    public async Task GetAsync_SaysWhetherTheCallerCanStillEdit(int finalizedDaysAgo, bool canEditAnyDay, bool expected)
    {
        DepartmentUses(DischargeSummaryTemplate.Orthopaedic);
        var summary = ExistingFinalized(DateTime.UtcNow.AddDays(finalizedDaysAgo));
        _repository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(summary);

        (await _sut.GetByIdAsync(summary.Id, canEditAnyDay, CancellationToken.None)).Value!.CanEdit.Should().Be(expected);
        (await _sut.GetByAdmissionIdAsync(_admissionId, canEditAnyDay, CancellationToken.None)).Value!.CanEdit.Should().Be(expected);
    }

    [Fact]
    public async Task UpdateAsync_WhenFinalizedYesterday_ReturnsNotDraftFailure()
    {
        var summary = HMS.Modules.DischargeSummary.Domain.DischargeSummary.Create(_admissionId, _patientId, "Diagnosis", null);
        summary.Finalize(null, null, null, DateTime.UtcNow.AddDays(-1), null);
        _repository.GetByIdAsync(summary.Id, Arg.Any<CancellationToken>()).Returns(summary);

        var result = await _sut.UpdateAsync(summary.Id, new UpdateDischargeSummaryRequest(), actorId: null, canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(DischargeSummaryErrorCodes.NotDraft);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((HMS.Modules.DischargeSummary.Domain.DischargeSummary?)null);

        var result = await _sut.UpdateAsync(Guid.NewGuid(), new UpdateDischargeSummaryRequest(), actorId: null, canEditAnyDay: false, CancellationToken.None);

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
