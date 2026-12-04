using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Application.Abstractions;
using HMS.Modules.Patients.Contracts;
using HMS.Modules.Patients.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Patients.Application;

public class PatientServiceTests
{
    private static readonly Guid StateId = Guid.NewGuid();
    private static readonly Guid DistrictId = Guid.NewGuid();

    private readonly IPatientRepository _repository = Substitute.For<IPatientRepository>();
    private readonly IPatientIdentifierGenerator _identifierGenerator = Substitute.For<IPatientIdentifierGenerator>();
    private readonly IStateService _stateService = Substitute.For<IStateService>();
    private readonly IDistrictService _districtService = Substitute.For<IDistrictService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly IPatientFieldSettingsService _fieldSettings = Substitute.For<IPatientFieldSettingsService>();
    private readonly PatientService _sut;

    public PatientServiceTests()
    {
        _sut = new PatientService(_repository, _identifierGenerator, _stateService, _districtService, _activityLog, _fieldSettings, NullLogger<PatientService>.Instance);
        _fieldSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(PatientFieldRequirements.Default);

        _identifierGenerator.NextUhidAsync(Arg.Any<CancellationToken>()).Returns("P-2026-000001");

        // Happy-path defaults: the state/district exist and belong to each other.
        // Failure-path tests override these per-test.
        _stateService.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<StateResponse> { new() { Id = StateId } });
        _districtService.GetByStateIdAsync(StateId, Arg.Any<CancellationToken>())
            .Returns(new List<DistrictResponse> { new() { Id = DistrictId } });
    }

    private static AddressRequest NewAddressRequest() => new()
    {
        AddressLine1 = "123 Main St",
        StateId = StateId,
        DistrictId = DistrictId,
        Pincode = "560001",
    };

    private static CreatePatientRequest NewCreateRequest() => new()
    {
        Title = Title.Mr,
        FirstName = "John",
        LastName = "Doe",
        DateOfBirth = new DateOnly(1990, 1, 1),
        Gender = Gender.Male,
        BloodGroup = BloodGroup.Unknown,
        MaritalStatus = MaritalStatus.Married,
        PrimaryPhone = "9876543210",
        ModeOfArrivalSource = ModeOfArrivalSource.DoctorReferral,
        Address = NewAddressRequest(),
        EmergencyContacts = [new EmergencyContactRequest { Relationship = Relationship.Spouse, Name = "Jane Doe", Phone = "9876500000" }],
    };

    private static Patient NewPersistedPatient()
    {
        var patient = Patient.Create(
            "P-2026-000001", Title.Mr, "John", "Doe", new DateOnly(1990, 1, 1), Gender.Male, BloodGroup.Unknown, MaritalStatus.Married,
            "9876543210", null, null, null, null, null, ModeOfArrivalSource.DoctorReferral, null, null, createdBy: null);
        patient.SetAddress(Address.Create(patient.Id, "123 Main St", null, null, StateId, DistrictId, "560001"));
        patient.AddEmergencyContact(EmergencyContact.Create(patient.Id, Relationship.Spouse, "Jane Doe", "9876500000"), updatedBy: null);
        return patient;
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_CreatesPatientAndReturnsSuccess()
    {
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Uhid.Should().Be("P-2026-000001");
        result.Value.EmergencyContacts.Should().ContainSingle(c => c.Name == "Jane Doe");
        await _repository.Received(1).AddAsync(Arg.Any<Patient>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_WritesACreateActivityLogEntry()
    {
        var actorId = Guid.NewGuid();

        var result = await _sut.CreateAsync(NewCreateRequest(), actorId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r =>
                r.Action == ActivityLogActions.Create
                && r.Module == ActivityLogModules.Patients
                && r.EntityType == "Patient"
                && r.EntityId == result.Value!.Id.ToString()
                && r.UserId == actorId
                && r.OldValues == null
                && r.NewValues != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenDuplicate_DoesNotWriteAnActivityLogEntry()
    {
        var existing = NewPersistedPatient();
        _repository.FindDuplicateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(existing);

        var result = await _sut.CreateAsync(NewCreateRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        await _activityLog.DidNotReceive().LogAsync(Arg.Any<ActivityLogRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithUhidOverride_UsesTheSuppliedUhid_AndNeverCallsTheIdentifierGenerator()
    {
        // Bulk import supplies a pre-generated UHID drawn from the reserved 1-40000 range
        // (see PatientImportCommitBackgroundService) — this must win over the standard
        // 40001+ sequence, which must not be touched at all in that case.
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None, uhidOverride: "P-2026-000123");

        result.IsSuccess.Should().BeTrue();
        result.Value!.Uhid.Should().Be("P-2026-000123");
        await _identifierGenerator.DidNotReceive().NextUhidAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithRequiresDataVerificationTrue_FlagsTheCreatedPatient()
    {
        // Bulk import passes this for every row it creates, since required fields routinely
        // get filled with placeholder values that pass validation but aren't real data.
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None, requiresDataVerification: true);

        result.IsSuccess.Should().BeTrue();
        result.Value!.RequiresDataVerification.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_WithoutRequiresDataVerification_LeavesTheFlagFalse()
    {
        // Manual registration never passes this — the default must stay false.
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.RequiresDataVerification.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WithAllergiesSupplied_AddsThemToTheAggregate()
    {
        var request = NewCreateRequest() with
        {
            Allergies = [new AllergyRequest { AllergyType = AllergyType.Drug, Specify = "Penicillin", Severity = AllergySeverity.Severe }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Allergies.Should().ContainSingle(a => a.Specify == "Penicillin" && a.Severity == AllergySeverity.Severe);
    }

    [Fact]
    public async Task CreateAsync_WhenStateDoesNotExist_ReturnsInvalidStateFailureAndDoesNotCreate()
    {
        _stateService.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new List<StateResponse>());
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.InvalidState);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Patient>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenDistrictDoesNotBelongToState_ReturnsInvalidDistrictFailureAndDoesNotCreate()
    {
        _districtService.GetByStateIdAsync(StateId, Arg.Any<CancellationToken>()).Returns(new List<DistrictResponse>());
        var request = NewCreateRequest();

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.InvalidDistrict);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Patient>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenSamePhoneAndNameAlreadyRegistered_ReturnsDuplicateFailureAndDoesNotCreate()
    {
        var request = NewCreateRequest();
        var existing = NewPersistedPatient();
        _repository.FindDuplicateAsync(request.PrimaryPhone, request.FirstName, request.LastName, request.IdProofNumber, Arg.Any<CancellationToken>())
            .Returns(existing);

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.DuplicatePatient);
        result.Error.Should().Contain(existing.Uhid);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Patient>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Patient?)null);

        var result = await _sut.UpdateAsync(Guid.NewGuid(), new UpdatePatientRequest { Address = NewAddressRequest() }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.NotFound);
    }

    [Fact]
    public async Task UpdateAsync_WhenRowVersionDoesNotMatchLoadedPatient_ReturnsConcurrencyConflictAndDoesNotSave()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);
        _repository.GetRowVersion(patient).Returns("42");

        var request = new UpdatePatientRequest
        {
            Title = Title.Dr,
            FirstName = "Johnny",
            LastName = "Doe",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Gender = Gender.Male,
            BloodGroup = BloodGroup.Unknown,
            MaritalStatus = MaritalStatus.Married,
            PrimaryPhone = "9876543210",
            ModeOfArrivalSource = ModeOfArrivalSource.DoctorReferral,
            Address = NewAddressRequest(),
            // Stale — someone else's edit moved the row to version "42" after this client loaded "1".
            RowVersion = "1",
        };

        var result = await _sut.UpdateAsync(patient.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.ConcurrencyConflict);
        patient.FirstName.Should().Be("John", "a conflicting update must not be applied to the entity at all");
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_WhenRowVersionMatchesLoadedPatient_UpdatesAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);
        _repository.GetRowVersion(patient).Returns("42");

        var request = new UpdatePatientRequest
        {
            Title = Title.Dr,
            FirstName = "Johnny",
            LastName = "Doe",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Gender = Gender.Male,
            BloodGroup = BloodGroup.Unknown,
            MaritalStatus = MaritalStatus.Married,
            PrimaryPhone = "9876543210",
            ModeOfArrivalSource = ModeOfArrivalSource.DoctorReferral,
            Address = NewAddressRequest(),
            RowVersion = "42",
        };

        var result = await _sut.UpdateAsync(patient.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.FirstName.Should().Be("Johnny");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPatientFlaggedForDataVerification_ClearsTheFlag()
    {
        // A full save through the Edit Patient screen counts as the receptionist having
        // re-confirmed the patient's details with them — see
        // Patient.ClearDataVerificationFlag's own doc comment.
        var patient = Patient.Create(
            "P-2026-000001", Title.Mr, "John", "Doe", new DateOnly(1990, 1, 1), Gender.Male, BloodGroup.Unknown, MaritalStatus.Married,
            "9876543210", null, null, null, null, null, ModeOfArrivalSource.DoctorReferral, null, null,
            createdBy: null, requiresDataVerification: true);
        patient.SetAddress(Address.Create(patient.Id, "123 Main St", null, null, StateId, DistrictId, "560001"));
        patient.AddEmergencyContact(EmergencyContact.Create(patient.Id, Relationship.Spouse, "Jane Doe", "9876500000"), updatedBy: null);
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);
        _repository.GetRowVersion(patient).Returns("42");

        var request = new UpdatePatientRequest
        {
            Title = Title.Dr,
            FirstName = "Johnny",
            LastName = "Doe",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Gender = Gender.Male,
            BloodGroup = BloodGroup.Unknown,
            MaritalStatus = MaritalStatus.Married,
            PrimaryPhone = "9876543210",
            ModeOfArrivalSource = ModeOfArrivalSource.DoctorReferral,
            Address = NewAddressRequest(),
            RowVersion = "42",
        };

        var result = await _sut.UpdateAsync(patient.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.RequiresDataVerification.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAsync_WhenFound_SoftDeletesAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.DeleteAsync(patient.Id, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        patient.IsDeleted.Should().BeTrue();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Patient?)null);

        var result = await _sut.DeleteAsync(Guid.NewGuid(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.NotFound);
    }

    [Fact]
    public async Task GetByIdAsync_WhenFound_ReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.GetByIdAsync(patient.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Id.Should().Be(patient.Id);
    }

    [Fact]
    public async Task GetByIdAsync_WhenNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Patient?)null);

        var result = await _sut.GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.NotFound);
    }

    [Fact]
    public async Task GetPagedAsync_ReturnsMappedPagedResult()
    {
        var patient = NewPersistedPatient();
        _repository.GetPagedAsync(Arg.Any<PatientListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Patient> { patient }, 1));

        var result = await _sut.GetPagedAsync(new PatientListQuery(), CancellationToken.None);

        result.Items.Should().ContainSingle(p => p.Id == patient.Id);
        result.TotalCount.Should().Be(1);
    }

    // ADR-181: OPD Billing Entry's patient list shows the last visit's Billing Status, so it
    // needs that visit's id.
    [Fact]
    public async Task GetPagedAsync_WithIncludeLastVisit_ReturnsTheLastVisitId()
    {
        var patient = NewPersistedPatient();
        var visit = PatientVisit.Create(patient.Id, VisitType.OP, appointmentTypeId: null, createdBy: null);
        _repository.GetPagedAsync(Arg.Any<PatientListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Patient> { patient }, 1));
        _repository.GetLastVisitsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, PatientVisit> { [patient.Id] = visit });

        var result = await _sut.GetPagedAsync(new PatientListQuery { IncludeLastVisit = true }, CancellationToken.None);

        result.Items.Single().LastVisitId.Should().Be(visit.Id);
    }

    [Fact]
    public async Task GetPagedAsync_WithoutIncludeLastVisit_LeavesTheLastVisitIdEmpty()
    {
        var patient = NewPersistedPatient();
        _repository.GetPagedAsync(Arg.Any<PatientListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Patient> { patient }, 1));

        var result = await _sut.GetPagedAsync(new PatientListQuery(), CancellationToken.None);

        result.Items.Single().LastVisitId.Should().BeNull();
        await _repository.DidNotReceive().GetLastVisitsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAllergyAsync_WhenPatientFound_AddsAllergyAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);
        var request = new AddAllergyRequest { AllergyType = AllergyType.Food, Specify = "Peanuts", Severity = AllergySeverity.Moderate };

        var result = await _sut.AddAllergyAsync(patient.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Allergies.Should().ContainSingle(a => a.Specify == "Peanuts");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAllergyAsync_WhenPatientNotFound_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Patient?)null);

        var result = await _sut.AddAllergyAsync(Guid.NewGuid(), new AddAllergyRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.NotFound);
    }

    [Fact]
    public async Task RemoveAllergyAsync_WhenAllergyExists_RemovesItAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        var allergy = Allergy.Create(patient.Id, AllergyType.Food, "Peanuts", AllergySeverity.Moderate);
        patient.AddAllergy(allergy, updatedBy: null);
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveAllergyAsync(patient.Id, allergy.Id, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Allergies.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveAllergyAsync_WhenAllergyDoesNotExist_ReturnsAllergyNotFoundFailure()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveAllergyAsync(patient.Id, Guid.NewGuid(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.AllergyNotFound);
    }

    [Fact]
    public async Task AddEmergencyContactAsync_WhenPatientFound_AddsContactAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);
        var request = new AddEmergencyContactRequest { Relationship = Relationship.Friend, Name = "Sam", Phone = "9123456780" };

        var result = await _sut.AddEmergencyContactAsync(patient.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.EmergencyContacts.Should().Contain(c => c.Name == "Sam");
        result.Value.EmergencyContacts.Should().HaveCount(2);
    }

    [Fact]
    public async Task RemoveEmergencyContactAsync_WhenMoreThanOneRemains_RemovesItAndReturnsSuccess()
    {
        var patient = NewPersistedPatient();
        var second = EmergencyContact.Create(patient.Id, Relationship.Friend, "Sam", "9123456780");
        patient.AddEmergencyContact(second, updatedBy: null);
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveEmergencyContactAsync(patient.Id, second.Id, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.EmergencyContacts.Should().ContainSingle();
    }

    [Fact]
    public async Task RemoveEmergencyContactAsync_WhenItIsTheOnlyOne_ReturnsCannotRemoveLastFailure()
    {
        var patient = NewPersistedPatient();
        var onlyContact = patient.EmergencyContacts.Single();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveEmergencyContactAsync(patient.Id, onlyContact.Id, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.CannotRemoveLastEmergencyContact);
        patient.EmergencyContacts.Should().ContainSingle("the only emergency contact must not actually be removed from the entity");
    }

    [Fact]
    public async Task RemoveEmergencyContactAsync_WhenTheHospitalMakesItOptional_RemovesTheOnlyOne()
    {
        _fieldSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new PatientFieldRequirements { EmergencyContact = false });
        var patient = NewPersistedPatient();
        var onlyContact = patient.EmergencyContacts.Single();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveEmergencyContactAsync(patient.Id, onlyContact.Id, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.EmergencyContacts.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_WithoutStateDistrictOrLastName_SkipsTheAddressLookupAndSavesBlanks()
    {
        var request = NewCreateRequest() with
        {
            LastName = string.Empty,
            Address = new AddressRequest { AddressLine1 = string.Empty, StateId = null, DistrictId = null, Pincode = string.Empty },
            EmergencyContacts = [],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.LastName.Should().BeEmpty();
        result.Value.Address.StateId.Should().BeNull();
        result.Value.Address.DistrictId.Should().BeNull();
        result.Value.Address.Pincode.Should().BeEmpty();
        await _stateService.DidNotReceive().GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAStateButNoDistrict_StillChecksTheState()
    {
        var request = NewCreateRequest() with { Address = NewAddressRequest() with { StateId = Guid.NewGuid(), DistrictId = null } };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.InvalidState);
    }

    [Fact]
    public async Task RemoveEmergencyContactAsync_WhenContactDoesNotExist_ReturnsEmergencyContactNotFoundFailure()
    {
        var patient = NewPersistedPatient();
        _repository.GetByIdAsync(patient.Id, Arg.Any<CancellationToken>()).Returns(patient);

        var result = await _sut.RemoveEmergencyContactAsync(patient.Id, Guid.NewGuid(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(PatientErrorCodes.EmergencyContactNotFound);
    }

    [Fact]
    public async Task GetReportPagedAsync_EnrichesRowsWithLastVisitAndDepartment()
    {
        var patient = NewPersistedPatient();
        var departmentId = Guid.NewGuid();
        var visit = PatientVisit.Create(patient.Id, VisitType.OP, appointmentTypeId: null, createdBy: null);
        visit.AddConsultation(PatientVisitConsultation.Create(visit.Id, departmentId, Guid.NewGuid(), consultationTypeId: null), updatedBy: null);

        var query = new PatientListQuery();
        _repository.GetPagedAsync(query, Arg.Any<CancellationToken>()).Returns((new List<Patient> { patient }, 1));
        _repository.GetLastVisitsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(patient.Id)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, PatientVisit> { [patient.Id] = visit });

        var result = await _sut.GetReportPagedAsync(query, CancellationToken.None);

        result.TotalCount.Should().Be(1);
        result.Items.Should().ContainSingle(r => r.Patient.Id == patient.Id && r.LastVisitAt == visit.CreatedAt && r.LastVisitDepartmentId == departmentId);
    }

    [Fact]
    public async Task GetReportPagedAsync_WhenPatientHasNoVisits_LeavesLastVisitFieldsNull()
    {
        var patient = NewPersistedPatient();
        var query = new PatientListQuery();
        _repository.GetPagedAsync(query, Arg.Any<CancellationToken>()).Returns((new List<Patient> { patient }, 1));
        _repository.GetLastVisitsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, PatientVisit>());

        var result = await _sut.GetReportPagedAsync(query, CancellationToken.None);

        result.Items.Should().ContainSingle(r => r.LastVisitAt == null && r.LastVisitDepartmentId == null);
    }

    [Fact]
    public async Task GetReportSummaryAsync_ComputesReturningAsTotalMinusNew()
    {
        var query = new PatientListQuery { From = new DateTime(2026, 1, 1), To = new DateTime(2026, 1, 31) };
        _repository.GetReportSummaryAsync(query, Arg.Any<CancellationToken>()).Returns((TotalPatients: 100, NewPatients: 30, TotalVisits: 140));

        var result = await _sut.GetReportSummaryAsync(query, CancellationToken.None);

        result.TotalPatients.Should().Be(100);
        result.NewPatients.Should().Be(30);
        result.ReturningPatients.Should().Be(70);
        result.TotalVisits.Should().Be(140);
    }

    [Fact]
    public async Task GetReportSummaryAsync_WithNoRegisteredPatients_ReturnsAllZeros()
    {
        var query = new PatientListQuery { From = new DateTime(2026, 1, 1), To = new DateTime(2026, 1, 31) };
        _repository.GetReportSummaryAsync(query, Arg.Any<CancellationToken>()).Returns((TotalPatients: 0, NewPatients: 0, TotalVisits: 0));

        var result = await _sut.GetReportSummaryAsync(query, CancellationToken.None);

        result.TotalPatients.Should().Be(0);
        result.NewPatients.Should().Be(0);
        result.ReturningPatients.Should().Be(0);
        result.TotalVisits.Should().Be(0);
    }

    [Fact]
    public async Task GetReportExportRowsAsync_PassesMaxRowsThroughAndMapsEveryRow()
    {
        var first = NewPersistedPatient();
        var query = new PatientListQuery();
        _repository.GetExportRowsAsync(query, 5000, Arg.Any<CancellationToken>()).Returns(new List<Patient> { first });
        _repository.GetLastVisitsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, PatientVisit>());

        var result = await _sut.GetReportExportRowsAsync(query, 5000, CancellationToken.None);

        result.Should().ContainSingle(r => r.Patient.Id == first.Id);
        await _repository.Received(1).GetExportRowsAsync(query, 5000, Arg.Any<CancellationToken>());
    }
}
