using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Identity.Contracts;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

public class InvoiceServiceTests
{
    private readonly IInvoiceRepository _repository = Substitute.For<IInvoiceRepository>();
    private readonly IPaymentRepository _paymentRepository = Substitute.For<IPaymentRepository>();
    private readonly IInvoiceDiscountRequestRepository _discountRequestRepository = Substitute.For<IInvoiceDiscountRequestRepository>();
    private readonly IInvoiceRevertRequestRepository _revertRequestRepository = Substitute.For<IInvoiceRevertRequestRepository>();
    private readonly IInvoiceNumberGenerator _numberGenerator = Substitute.For<IInvoiceNumberGenerator>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IPatientVisitService _patientVisitService = Substitute.For<IPatientVisitService>();
    private readonly ILabOrderService _labOrderService = Substitute.For<ILabOrderService>();
    private readonly IDiagnosticTestService _diagnosticTestService = Substitute.For<IDiagnosticTestService>();
    private readonly IDiagnosticServiceService _diagnosticServiceService = Substitute.For<IDiagnosticServiceService>();
    private readonly IDiagnosticPackageService _diagnosticPackageService = Substitute.For<IDiagnosticPackageService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IDepartmentService _departmentService = Substitute.For<IDepartmentService>();
    private readonly IConsultationTypeService _consultationTypeService = Substitute.For<IConsultationTypeService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly IBillingSettingsService _billingSettings = Substitute.For<IBillingSettingsService>();
    private readonly IUserNameLookup _userNames = Substitute.For<IUserNameLookup>();
    private readonly ILogger<InvoiceService> _logger = Substitute.For<ILogger<InvoiceService>>();
    private readonly IIpAdvanceReceipts _ipAdvances = Substitute.For<IIpAdvanceReceipts>();
    private readonly InvoiceService _sut;
    private readonly Guid _patientId = Guid.NewGuid();
    private readonly Guid _visitId = Guid.NewGuid();

    public InvoiceServiceTests()
    {
        _sut = new InvoiceService(
            _repository,
            _paymentRepository,
            _discountRequestRepository,
            _revertRequestRepository,
            _numberGenerator,
            _patientService,
            _patientVisitService,
            _labOrderService,
            _diagnosticTestService,
            _diagnosticServiceService,
            _diagnosticPackageService,
            _consultantService,
            _departmentService,
            _consultationTypeService,
            _activityLog,
            _billingSettings,
            _userNames,
            _logger,
            ipAdvances: _ipAdvances);
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(BillingApprovalSettings.Default);
        _ipAdvances.GetTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([]);

        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse()));
        _numberGenerator.NextInvoiceNumberAsync(Arg.Any<CancellationToken>()).Returns("INV-2026-000001");
        _patientVisitService.GetByIdAsync(_patientId, _visitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = _visitId, PatientId = _patientId, VisitType = VisitType.OP }));
        // ADR-204: by default the bill stays on the visit it was sent for (its doctors already on it).
        _patientVisitService.EnsureCounterConsultationsAsync(default, default, default!, default, default)
            .ReturnsForAnyArgs(ci => Result<Guid>.Success(ci.ArgAt<Guid?>(1) ?? ci.ArgAt<Guid>(0)));
        // ADR-229: the same visit is the one checked for an already-billed consultation (null: a
        // new visit would be recorded), and the patient has no earlier bills.
        _patientVisitService.FindCounterVisitAsync(default, default, default!, default)
            .ReturnsForAnyArgs(ci => Result<Guid?>.Success(ci.ArgAt<Guid?>(1)));
        _repository.GetByPatientIdAsync(default, default).ReturnsForAnyArgs(Array.Empty<Invoice>());
    }

    private CreateInvoiceRequest ValidRequest() => new()
    {
        PatientId = _patientId,
        VisitId = _visitId,
        PatientName = "Aravind Nadar",
        PatientUhid = "NH20260001",
        Items =
        [
            new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 720m },
        ],
    };

    /// <summary>A consultation as OPD Billing Entry sends it: real consultant and department ids.</summary>
    private CreateInvoiceRequest CounterConsultation(Guid visitId, Guid consultantId, Guid departmentId) => ValidRequest() with
    {
        VisitId = visitId,
        Items =
        [
            new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = departmentId.ToString(), ConsultantId = consultantId.ToString(), Quantity = 1, UnitPrice = 300m },
        ],
    };

    // ADR-204: a patient picked in OPD Billing Entry with no visit got a consultation bill with no
    // visit, so its paid fee got no token, no OP No and no place in the doctor's OPD list.
    [Fact]
    public async Task CreateAsync_ForAConsultationWithNoVisit_BillsItOnTheVisitPatientsRecords()
    {
        var consultantId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var recordedVisitId = Guid.NewGuid();
        _patientVisitService.EnsureCounterConsultationsAsync(_patientId, Arg.Is<Guid?>(v => v == null), Arg.Any<IReadOnlyList<VisitConsultationRequest>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<Guid>.Success(recordedVisitId));
        Invoice? saved = null;
        await _repository.AddAsync(Arg.Do<Invoice>(i => saved = i), Arg.Any<CancellationToken>());

        var result = await _sut.CreateAsync(CounterConsultation(_patientId, consultantId, departmentId), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        saved!.VisitId.Should().Be(recordedVisitId);
        saved.EncounterType.Should().Be(VisitType.OP);
        await _patientVisitService.Received(1).EnsureCounterConsultationsAsync(
            _patientId,
            Arg.Is<Guid?>(v => v == null),
            Arg.Is<IReadOnlyList<VisitConsultationRequest>>(c => c.Count == 1 && c[0].ConsultantId == consultantId && c[0].DepartmentId == departmentId),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_ForAConsultationOnAVisit_LetsPatientsPutTheDoctorOnThatVisit()
    {
        var consultantId = Guid.NewGuid();

        var result = await _sut.CreateAsync(CounterConsultation(_visitId, consultantId, Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.VisitId.Should().Be(_visitId);
        await _patientVisitService.Received(1).EnsureCounterConsultationsAsync(
            _patientId, _visitId, Arg.Is<IReadOnlyList<VisitConsultationRequest>>(c => c.Single().ConsultantId == consultantId), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenTheVisitCantBeRecorded_RefusesTheBill()
    {
        _patientVisitService.EnsureCounterConsultationsAsync(default, default, default!, default, default)
            .ReturnsForAnyArgs(Result<Guid>.Failure("PATIENT_DATA_VERIFICATION_REQUIRED", "Edit and save the patient's details first."));

        var result = await _sut.CreateAsync(CounterConsultation(_patientId, Guid.NewGuid(), Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("PATIENT_DATA_VERIFICATION_REQUIRED");
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithNoConsultation_LeavesTheVisitAlone()
    {
        var request = ValidRequest() with
        {
            VisitId = _patientId,
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Injection, ConsultantId = Guid.NewGuid().ToString(), DepartmentId = Guid.NewGuid().ToString(), Quantity = 1, UnitPrice = 150m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.VisitId.Should().Be(_patientId);
        await _patientVisitService.DidNotReceiveWithAnyArgs().EnsureCounterConsultationsAsync(default, default, default!, default, default);
    }

    // ADR-229: Guna Malarvizhi's INV-2026-582 (consultation) and INV-2026-583 (the same
    // consultation again, with the File forgotten the first time) — both paid, both token R-19.

    /// <summary>A paid bill already saved for <paramref name="visitId"/> with
    /// <paramref name="consultantId"/>'s consultation, and the File when asked.</summary>
    private Invoice GivenPaidConsultationBill(string number, Guid visitId, Guid consultantId, bool voided = false)
    {
        var bill = Invoice.Create(number, _patientId, visitId, "Guna Malarvizhi", "P-2026-31481",
            [new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), consultantId.ToString(), null, null, 1, 250m, 0m, false, null)],
            createdBy: null, VisitType.OP);
        bill.MarkItemPaid(bill.Items.Single().Id, null);
        if (voided)
        {
            bill.Revert("Billed by mistake", null);
        }

        return bill;
    }

    private void GivenConsultant(Guid consultantId, string name) =>
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = consultantId, Name = name }));

    private void GivenPatientBills(params Invoice[] bills) =>
        _repository.GetByPatientIdAsync(_patientId, Arg.Any<CancellationToken>()).Returns(bills);

    [Fact]
    public async Task CreateAsync_WhenTheVisitAlreadyHasTheDoctorsConsultationBilled_RefusesTheBill()
    {
        var meena = Guid.NewGuid();
        GivenConsultant(meena, "Dr. S. Meena");
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-582", _visitId, meena));
        var request = CounterConsultation(_visitId, meena, Guid.NewGuid()) with
        {
            Items =
            [
                .. CounterConsultation(_visitId, meena, Guid.NewGuid()).Items,
                new CreateInvoiceLineItemRequest { BillingType = BillingType.File, ServiceId = Guid.NewGuid().ToString(), Quantity = 1, UnitPrice = 100m },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationAlreadyBilled);
        result.Error.Should().Contain("Dr. S. Meena").And.Contain("INV-2026-582");
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
        await _patientVisitService.DidNotReceiveWithAnyArgs().EnsureCounterConsultationsAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task CreateAsync_WhenTheEarlierConsultationBillWasCancelled_BillsItAgain()
    {
        var meena = Guid.NewGuid();
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-582", _visitId, meena, voided: true));

        var result = await _sut.CreateAsync(CounterConsultation(_visitId, meena, Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_ForAnotherDoctorOnTheSameVisit_BillsIt()
    {
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-582", _visitId, Guid.NewGuid()));

        var result = await _sut.CreateAsync(CounterConsultation(_visitId, Guid.NewGuid(), Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_ForTheSameDoctorOnAnEarlierVisit_BillsIt()
    {
        var meena = Guid.NewGuid();
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-102", Guid.NewGuid(), meena));

        var result = await _sut.CreateAsync(CounterConsultation(_visitId, meena, Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_WithTheSameDoctorTwiceOnOneBill_RefusesIt()
    {
        var meena = Guid.NewGuid();
        GivenConsultant(meena, "Dr. S. Meena");
        var line = CounterConsultation(_visitId, meena, Guid.NewGuid()).Items[0];

        var result = await _sut.CreateAsync(ValidRequest() with { Items = [line, line] }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationAlreadyBilled);
        result.Error.Should().Contain("twice");
    }

    // A billing screen opened before another desk billed the visit sends no visit (or an older
    // one); the check is on the visit Patients would put the bill on — today's, with the doctor.
    [Fact]
    public async Task CreateAsync_FromAScreenThatSentNoVisit_ChecksTheVisitTheBillWouldGoOn()
    {
        var meena = Guid.NewGuid();
        var todaysVisitId = Guid.NewGuid();
        GivenConsultant(meena, "Dr. S. Meena");
        _patientVisitService.FindCounterVisitAsync(_patientId, Arg.Is<Guid?>(v => v == null), Arg.Any<IReadOnlyList<VisitConsultationRequest>>(), Arg.Any<CancellationToken>())
            .Returns(Result<Guid?>.Success(todaysVisitId));
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-599", todaysVisitId, meena));

        var result = await _sut.CreateAsync(CounterConsultation(_patientId, meena, Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error.Should().Contain("INV-2026-599");
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OnAnEmergencyVisitWithTheDoctorBilled_RefusesTheBill()
    {
        var doctor = Guid.NewGuid();
        var emergencyVisitId = Guid.NewGuid();
        _patientVisitService.GetByIdAsync(_patientId, emergencyVisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = emergencyVisitId, PatientId = _patientId, VisitType = VisitType.Emergency }));
        GivenPatientBills(GivenPaidConsultationBill("INV-2026-590", emergencyVisitId, doctor));

        var result = await _sut.CreateAsync(CounterConsultation(emergencyVisitId, doctor, Guid.NewGuid()), actorId: null, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationAlreadyBilled);
        await _patientVisitService.DidNotReceiveWithAnyArgs().FindCounterVisitAsync(default, default, default!, default);
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_SavesInvoiceAndReturnsSuccess()
    {
        var result = await _sut.CreateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.InvoiceNumber.Should().Be("INV-2026-000001");
        result.Value.NetAmount.Should().Be(720m);
        result.Value.Items.Single().DepartmentId.Should().Be("cardiology");
        await _repository.Received(1).AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private CreateInvoiceRequest ConsultationRequest(Guid consultationTypeId, decimal unitPrice) => ValidRequest() with
    {
        Items =
        [
            new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "ent", ConsultantId = "dr-ravikumar", ServiceId = consultationTypeId.ToString(), Quantity = 1, UnitPrice = unitPrice },
        ],
    };

    private void GivenConsultationType(Guid id, decimal? amount) =>
        _consultationTypeService.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultationTypeResponse>.Success(new ConsultationTypeResponse { Id = id, Name = "Visiting - Regular", Amount = amount }));

    // BIL-01: a prefill race in the billing form sent ₹0 for a fixed-fee consultation type and
    // the invoice was saved (and marked Paid) with a free consultation.
    [Fact]
    public async Task CreateAsync_WithConsultationChargeBelowTheTypesFixedFee_ReturnsMismatchFailureAndSavesNothing()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);

        var result = await _sut.CreateAsync(ConsultationRequest(typeId, 0m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationChargeMismatch);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAConsultationTypeTheConsultantDoesNotOffer_FailsAndSavesNothing()
    {
        var typeId = Guid.NewGuid();
        var consultantId = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse
            {
                Id = consultantId,
                Name = "Dr. Karthikeyan",
                ConsultationTypeCharges = [new ConsultationTypeChargeDto(Guid.NewGuid(), null)],
            }));
        var request = ConsultationRequest(typeId, 250m);
        request = request with { Items = [request.Items[0] with { ConsultantId = consultantId.ToString() }] };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationTypeNotOffered);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAConsultationTypeTheConsultantOffers_Succeeds()
    {
        var typeId = Guid.NewGuid();
        var consultantId = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse
            {
                Id = consultantId,
                Name = "Dr. Karthikeyan",
                ConsultationTypeCharges = [new ConsultationTypeChargeDto(typeId, 150m)],
            }));
        var request = ConsultationRequest(typeId, 250m);
        request = request with { Items = [request.Items[0] with { ConsultantId = consultantId.ToString() }] };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    // ADR-201: a consultant's own hospital charge for a type replaces the type's fee.
    private void GivenConsultantFee(Guid consultantId, Guid typeId, decimal? hospitalCharge)
    {
        var charge = new ConsultationTypeChargeDto(typeId, 200m, hospitalCharge);
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = consultantId, Name = "Dr. K. Parimalam", ConsultationTypeCharges = [charge] }));
    }

    private CreateInvoiceRequest ConsultationRequest(Guid consultationTypeId, Guid consultantId, decimal unitPrice)
    {
        var request = ConsultationRequest(consultationTypeId, unitPrice);
        return request with { Items = [request.Items[0] with { ConsultantId = consultantId.ToString() }] };
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(250, false)]
    public async Task CreateAsync_WithTheConsultantsOwnHospitalCharge_BillsAtThatFeeNotTheTypes(int unitPrice, bool succeeds)
    {
        var typeId = Guid.NewGuid();
        var drParimalam = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);
        GivenConsultantFee(drParimalam, typeId, 300m);

        var result = await _sut.CreateAsync(ConsultationRequest(typeId, drParimalam, unitPrice), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().Be(succeeds);
        if (!succeeds)
        {
            result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationChargeMismatch);
            result.Error.Should().Contain("consultant's own fee");
        }
    }

    [Fact]
    public async Task CreateAsync_WithoutAHospitalChargeOfTheirOwn_StillBillsAtTheTypesFee()
    {
        var typeId = Guid.NewGuid();
        var drParimalam = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);
        GivenConsultantFee(drParimalam, typeId, hospitalCharge: null);

        var result = await _sut.CreateAsync(ConsultationRequest(typeId, drParimalam, 300m), actorId: null, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationChargeMismatch);
    }

    [Fact]
    public async Task CreateAsync_OnCallWithTheConsultantsOwnFee_FixesTheChargeThatHadNoFee()
    {
        var onCallType = Guid.NewGuid();
        var drParimalam = Guid.NewGuid();
        GivenConsultationType(onCallType, amount: null);
        GivenConsultantFee(drParimalam, onCallType, 500m);

        var wrong = await _sut.CreateAsync(ConsultationRequest(onCallType, drParimalam, 450m), actorId: null, CancellationToken.None);
        var right = await _sut.CreateAsync(ConsultationRequest(onCallType, drParimalam, 500m), actorId: null, CancellationToken.None);

        wrong.ErrorCode.Should().Be(BillingErrorCodes.ConsultationChargeMismatch);
        right.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_WithConsultationChargeEqualToTheTypesFixedFee_Succeeds()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 250m);

        var result = await _sut.CreateAsync(ConsultationRequest(typeId, 250m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(250m);
    }

    [Fact]
    public async Task CreateAsync_WithConsultationTypeWithoutAFixedFee_AcceptsAnyCharge()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, amount: null);

        var result = await _sut.CreateAsync(ConsultationRequest(typeId, 480m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(480m);
    }

    [Fact]
    public async Task CreateAsync_WithNoItems_ReturnsEmptyInvoiceFailure()
    {
        var request = ValidRequest() with { Items = [] };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.EmptyInvoice);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithNoPayment_LeavesEveryItemPending()
    {
        var result = await _sut.CreateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Pending);
        result.Value.Items.Single().PaymentStatus.Should().Be(PaymentStatus.Pending);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithPayment_MarksEveryItemPaidAndPostsOnePaymentPerItem()
    {
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 720m },
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = "dr-revathi", ServiceId = "svc-cbc", Quantity = 1, UnitPrice = 300m },
            ],
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 1020m, ReferenceNumber = "UPI-REF-12345" }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        result.Value.Items.Should().OnlyContain(i => i.PaymentStatus == PaymentStatus.Paid);
        await _paymentRepository.Received(2).AddAsync(
            Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi && p.ReferenceNumber == "UPI-REF-12345"),
            Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        result.Value.Items.Should().OnlyContain(i => i.ConsultantId == null);
    }

    [Fact]
    public async Task CreateAsync_WithOvertenderedSinglePayment_MarksEveryItemPaidAndIgnoresChange()
    {
        // 1200 tendered in cash against a 1020 bill — the 180 "change" is a front-desk
        // calculation only and must never be persisted as part of either item's Payment.
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 720m },
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = "dr-revathi", ServiceId = "svc-cbc", Quantity = 1, UnitPrice = 300m },
            ],
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 1200m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Amount == 720m), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Amount == 300m), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithSplitPaymentMatchingTotal_PostsOnePaymentPerMethodPerItemSplit()
    {
        // 1020 total, split 300 Upi + 720 Cash — the Upi row exactly covers the first item and
        // the Cash row exactly covers the second, so this is still one Payment per item, but a
        // 1:1 method-to-item split isn't guaranteed in general (see the next test for a split
        // that crosses an item boundary). Non-Cash rows are always applied before Cash ones
        // regardless of the order they're listed in the request (see InvoiceService.CreateAsync's
        // own comment on why), which is why this item order matches Upi-then-Cash rather than
        // the payments list's own order.
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 300m },
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = "dr-revathi", ServiceId = "svc-cbc", Quantity = 1, UnitPrice = 720m },
            ],
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 300m, ReferenceNumber = "UPI-REF-99" },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(2).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi && p.Amount == 300m && p.ReferenceNumber == "UPI-REF-99"), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Cash && p.Amount == 720m), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithSplitPaymentCrossingAnItemBoundary_AllocatesEachRowAcrossItemsAsNeeded()
    {
        // 1000 total across 2 items (600 + 400), split 300 Upi + 700 Cash — neither row lines up
        // with an item boundary, so the waterfall must produce: item1 gets 300 from Upi plus 300
        // from Cash; item2 gets the rest of Cash (400). Upi always applies before Cash (see
        // InvoiceService.CreateAsync), so this is Upi-first regardless of the payments list order.
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 600m },
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = "dr-revathi", ServiceId = "svc-cbc", Quantity = 1, UnitPrice = 400m },
            ],
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 700m },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 300m },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(3).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi && p.Amount == 300m), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Cash && p.Amount == 300m), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Cash && p.Amount == 400m), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithSplitPaymentOvertenderedInCash_TreatsTheExcessAsChangeFromCash()
    {
        // The real-world case this exists for: a 700 bill paid as 570 Upi + 200 Cash — 770
        // tendered, 70 over. Since only Cash can realistically hand back change at the counter,
        // the 70 must come out of the Cash row (130 of it applied, not the full 200), never out
        // of Upi — confirmed by asserting the Upi Payment is for the full 570 tendered, and Cash
        // for exactly 130 (not 200), with nothing persisted for the 70 unconsumed remainder.
        var request = ValidRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 700m }],
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 570m },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 200m },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(2).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi && p.Amount == 570m), Arg.Any<CancellationToken>());
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Cash && p.Amount == 130m), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithSplitPaymentNotAddingUpToTotal_ReturnsPaymentAmountMismatchFailure()
    {
        var request = ValidRequest() with
        {
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 500m },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 100m },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithSingleUnderpaidPayment_ReturnsPaymentAmountMismatchFailure()
    {
        var request = ValidRequest() with
        {
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 500m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithNonCashRowsAloneExceedingTotal_ReturnsPaymentAmountMismatchFailure()
    {
        // 700 bill, Upi 750 + Cash 100 — the Upi row alone already covers more than the whole
        // bill, and Upi can't hand back the 50 it's over by the way Cash could, so this must be
        // rejected even though the combined total (850) is more than enough.
        var request = ValidRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 700m }],
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 750m },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 100m },
            ],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ADR-103: an OP visit gets its OP No once its consultation fee is paid.
    private void GivenOpNumberIssued(Guid visitId, string opNumber) =>
        _patientVisitService.AssignOpNumberAsync(_patientId, visitId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = visitId, PatientId = _patientId, VisitType = VisitType.OP, VisitNumber = opNumber }));

    [Fact]
    public async Task CreateAsync_PayingTheConsultation_IssuesTheVisitsOpNumberAndReturnsIt()
    {
        var request = ValidRequest() with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] };
        GivenOpNumberIssued(request.VisitId, "OP-2026-000042");

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.OpNumber.Should().Be("OP-2026-000042");
        await _patientVisitService.Received(1).AssignOpNumberAsync(_patientId, request.VisitId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // ADR-199: the paid consultation's OPD token is given with the OP No and returned with it.
    [Fact]
    public async Task CreateAsync_PayingTheConsultation_GivesItsTokenForTheBilledConsultantAndType()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 500m);
        var consultantId = GivenConsultantCharging(typeId, share: 300m);
        var request = SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, ConsultantId = consultantId.ToString(), ServiceId = typeId.ToString(), Quantity = 1, UnitPrice = 500m })
            with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 500m }] };
        GivenOpNumberIssued(request.VisitId, "OP-2026-000044");
        var token = new OpdTokenResponse { ConsultantId = consultantId, TokenQueue = OpdTokenQueue.Priority, TokenNumber = 1, TokenLabel = "P-1" };
        _patientVisitService.AssignOpTokensAsync(_patientId, request.VisitId, Arg.Any<IReadOnlyList<PaidConsultation>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<OpdTokenResponse>>.Success([token]));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Tokens.Should().ContainSingle().Which.TokenLabel.Should().Be("P-1");
        await _patientVisitService.Received(1).AssignOpTokensAsync(
            _patientId,
            request.VisitId,
            Arg.Is<IReadOnlyList<PaidConsultation>>(paid => paid.Single() == new PaidConsultation(consultantId, typeId)),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenGivingTheTokenThrows_StillSucceedsWithTheOpNumber()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 500m);
        var consultantId = GivenConsultantCharging(typeId, share: 300m);
        var request = SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, ConsultantId = consultantId.ToString(), ServiceId = typeId.ToString(), Quantity = 1, UnitPrice = 500m })
            with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 500m }] };
        GivenOpNumberIssued(request.VisitId, "OP-2026-000045");
        _patientVisitService.AssignOpTokensAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IReadOnlyList<PaidConsultation>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<IReadOnlyList<OpdTokenResponse>>>>(_ => throw new InvalidOperationException("database down"));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.OpNumber.Should().Be("OP-2026-000045");
        result.Value.Tokens.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_LeavingTheConsultationUnpaid_IssuesNoOpNumber()
    {
        var result = await _sut.CreateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.OpNumber.Should().BeNull();
        await _patientVisitService.DidNotReceive().AssignOpNumberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // A ₹0 consultation has nothing to pay, so it counts as paid.
    [Fact]
    public async Task CreateAsync_WithAFreeConsultation_IssuesTheOpNumberWithoutAPayment()
    {
        var request = ValidRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "cardiology", ConsultantId = "dr-revathi", Quantity = 1, UnitPrice = 0m }],
        };
        GivenOpNumberIssued(request.VisitId, "OP-2026-000043");

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.OpNumber.Should().Be("OP-2026-000043");
    }

    [Fact]
    public async Task CreateAsync_PayingOnlyALaboratoryLine_IssuesNoOpNumber()
    {
        var request = ValidRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ServiceId = "svc-cbc", Quantity = 1, UnitPrice = 300m }],
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 300m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.DidNotReceive().AssignOpNumberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    // A bill with no registered visit carries the patient's own id as its VisitId.
    [Fact]
    public async Task CreateAsync_ForABillWithNoVisit_IssuesNoOpNumber()
    {
        var request = ValidRequest() with
        {
            VisitId = _patientId,
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.DidNotReceive().AssignOpNumberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenIssuingTheOpNumberThrows_StillSucceeds()
    {
        var request = ValidRequest() with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] };
        _patientVisitService.AssignOpNumberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<PatientVisitResponse>>>(_ => throw new InvalidOperationException("Patients module unavailable"));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        result.Value.OpNumber.Should().BeNull();
    }

    [Fact]
    public async Task RecordPaymentAsync_OnTheConsultationLine_IssuesTheVisitsOpNumberAndReturnsIt()
    {
        var visitId = Guid.NewGuid();
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            visitId,
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        GivenOpNumberIssued(visitId, "OP-2026-000044");

        var result = await _sut.RecordPaymentAsync(invoice.Id, invoice.Items.Single().Id, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.OpNumber.Should().Be("OP-2026-000044");
    }

    [Fact]
    public async Task CreateAsync_WhenPatientDoesNotExist_ReturnsInvalidPatientFailure()
    {
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Failure("PATIENT.NOT_FOUND", "not found"));

        var result = await _sut.CreateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.InvalidPatient);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WithValidLineItem_MarksItPaidAndPostsPayment()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var itemId = invoice.Items.Single().Id;
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.RecordPaymentAsync(invoice.Id, itemId, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(1).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PayLineFromAdvanceAsync_PaysTheLineByTheAdvancesModeAndLinksItToTheAdvance()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.InpatientCharge, null, null, "BedCharge: Bed charge", null, 1, 1000m, 0m, false, null)],
            createdBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var advanceId = Guid.NewGuid();

        var result = await _sut.PayLineFromAdvanceAsync(
            invoice.Id,
            invoice.Items.Single().Id,
            new AdvancePaymentRequest { AdvanceId = advanceId, Method = PaymentMethod.Upi, ReferenceNumber = " IP advance 13/12/2026 · UPI-4471 " },
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received(1).AddAsync(
            Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi && p.Amount == 1000m && p.ReferenceNumber == "IP advance 13/12/2026 · UPI-4471" && p.AdvanceId == advanceId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_AtTheCounter_IsNotLinkedToAnAdvance()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.InpatientCharge, null, null, "BedCharge: Bed charge", null, 1, 1000m, 0m, false, null)],
            createdBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.RecordPaymentAsync(invoice.Id, invoice.Items.Single().Id, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _paymentRepository.Received(1).AddAsync(Arg.Is<Payment>(p => p.AdvanceId == null && p.ReferenceNumber == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WithValidLineItem_WritesAPaymentActivityLogEntry()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var itemId = invoice.Items.Single().Id;
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        await _sut.RecordPaymentAsync(invoice.Id, itemId, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r =>
                r.Action == ActivityLogActions.Payment
                && r.Module == ActivityLogModules.Billing
                && r.EntityType == "Invoice"
                && r.EntityId == invoice.Id.ToString()),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WhenInvoiceDoesNotExist_DoesNotWriteAnActivityLogEntry()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Invoice?)null);

        await _sut.RecordPaymentAsync(Guid.NewGuid(), Guid.NewGuid(), new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        await _activityLog.DidNotReceive().LogAsync(Arg.Any<ActivityLogRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WithValidLineItem_ClearsTheConsultant()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, "cardiology", "dr-revathi", null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var itemId = invoice.Items.Single().Id;
        invoice.Items.Single().ConsultantId.Should().Be("dr-revathi");
        invoice.Items.Single().BilledConsultantId.Should().Be("dr-revathi");
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.RecordPaymentAsync(invoice.Id, itemId, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().ConsultantId.Should().BeNull();
        invoice.Items.Single().ConsultantId.Should().BeNull();
        // BilledConsultantId is a separate, reporting-only field that must survive payment —
        // unlike ConsultantId (ADR-048), it's never cleared by MarkPaid.
        result.Value!.Items.Single().BilledConsultantId.Should().Be("dr-revathi");
        invoice.Items.Single().BilledConsultantId.Should().Be("dr-revathi");
    }

    [Fact]
    public async Task RecordPaymentAsync_WhenInvoiceDoesNotExist_ReturnsNotFoundFailure()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Invoice?)null);

        var result = await _sut.RecordPaymentAsync(Guid.NewGuid(), Guid.NewGuid(), new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.NotFound);
    }

    [Fact]
    public async Task RecordPaymentAsync_WhenLineItemAlreadyPaid_ReturnsConflictFailure()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var itemId = invoice.Items.Single().Id;
        invoice.MarkItemPaid(itemId, updatedBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.RecordPaymentAsync(invoice.Id, itemId, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.LineItemAlreadyPaid);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WhenInvoiceIsVoided_ReturnsInvoiceVoidedFailure()
    {
        var invoice = Invoice.Create(
            "INV-2026-000001",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var itemId = invoice.Items.Single().Id;
        invoice.Void("Billed in error", voidedBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.RecordPaymentAsync(invoice.Id, itemId, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.InvoiceVoided);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    public static TheoryData<DateTimeOffset?, DateTimeOffset?> InvalidCollectionRanges()
    {
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(5.5));
        return new TheoryData<DateTimeOffset?, DateTimeOffset?>
        {
            { null, start.AddDays(1) },
            { start, null },
            { start, start },
            { start, start.AddMinutes(-1) },
            { start, start.AddDays(367) },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidCollectionRanges))]
    public async Task GetCollectionsAsync_RejectsAMissingBackwardsOrOverlongRange(DateTimeOffset? from, DateTimeOffset? to)
    {
        var result = await _sut.GetCollectionsAsync(new CollectionListQuery { From = from, To = to }, null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.InvalidDateRange);
        await _repository.DidNotReceiveWithAnyArgs().GetPaymentsTakenAsync(default, default, default);
    }

    [Fact]
    public async Task GetCollectionsAsync_ReturnsEachPaymentWithItsLineAndEncounterType_OverTheUtcInstantsAsked()
    {
        var consultantId = Guid.NewGuid().ToString();
        var invoice = Invoice.Create(
            "INV-2026-000020",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [
                new InvoiceLineItemSpec(BillingType.Consultation, "ortho", consultantId, null, null, 1, 400m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Laboratory, "lab", consultantId, "cbc", null, 1, 250m, 0m, false, null),
            ],
            createdBy: null);
        var consultationLine = invoice.Items.Single(i => i.BillingType == BillingType.Consultation);
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        var cash = Payment.Create(invoice.Id, consultationLine.Id, 400m, PaymentMethod.Cash, null, null);
        var upi = Payment.Create(invoice.Id, labLine.Id, 250m, PaymentMethod.Upi, "UTR123", null);
        _repository.GetPaymentsTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([(cash, invoice), (upi, invoice)]);
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType> { [invoice.VisitId] = VisitType.OP });
        // A day in IST: 1 Nov 00:00 +05:30 → 2 Nov 00:00 +05:30, i.e. 31 Oct 18:30Z → 1 Nov 18:30Z.
        var from = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(5.5));

        var result = await _sut.GetCollectionsAsync(new CollectionListQuery { From = from, To = from.AddDays(1) }, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.Received(1).GetPaymentsTakenAsync(
            new DateTime(2026, 10, 31, 18, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 1, 18, 30, 0, DateTimeKind.Utc),
            Arg.Any<CancellationToken>());
        result.Value!.Select(r => (r.Amount, r.Method, r.LineItem.BillingType, r.EncounterType)).Should().Equal(
            (400m, PaymentMethod.Cash, BillingType.Consultation, VisitType.OP),
            (250m, PaymentMethod.Upi, BillingType.Laboratory, VisitType.OP));
        result.Value![1].ReferenceNumber.Should().Be("UTR123");
        result.Value![0].InvoiceNumber.Should().Be("INV-2026-000020");
        result.Value![0].LineItem.Id.Should().Be(consultationLine.Id);
        result.Value!.Should().OnlyContain(r => r.Source == CollectionSource.Counter);
    }

    [Fact]
    public async Task GetCollectionsAsync_ListsEachIpAdvanceOnTheDayItWasTaken_AndMarksTheBillLinesItLaterPaid()
    {
        var invoice = Invoice.Create(
            "INV-2026-001183",
            _patientId,
            _patientId,
            "Selvi Ramasamy",
            "41221",
            [
                new InvoiceLineItemSpec(BillingType.InpatientCharge, null, null, "NursingCharge: Nursing care", null, 1, 600m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.InpatientCharge, null, null, "BedCharge: Bed charge", null, 1, 1000m, 0m, false, null),
            ],
            createdBy: null);
        var advanceId = Guid.NewGuid();
        var fromAdvance = Payment.Create(invoice.Id, invoice.Items.First().Id, 600m, PaymentMethod.Cash, "IP advance 13/12/2026", null, advanceId);
        var atCounter = Payment.Create(invoice.Id, invoice.Items.Last().Id, 1000m, PaymentMethod.Upi, null, null);
        _repository.GetPaymentsTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([(fromAdvance, invoice), (atCounter, invoice)]);
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType> { [invoice.VisitId] = VisitType.IP });
        var takenAt = DateTime.UtcNow.AddDays(-2);
        _ipAdvances.GetTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([
            new IpAdvanceReceipt
            {
                AdvanceId = advanceId,
                TakenAt = takenAt,
                Amount = 600m,
                Method = PaymentMethod.Cash,
                ReferenceNumber = "Paid by husband",
                PatientId = _patientId,
                PatientName = "Selvi Ramasamy",
                PatientUhid = "41221",
                AdmissionNumber = "ADM-2026-2",
            },
        ]);
        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(5.5));

        var result = await _sut.GetCollectionsAsync(new CollectionListQuery { From = from, To = from.AddDays(31) }, null, CancellationToken.None);

        await _ipAdvances.Received(1).GetTakenAsync(
            new DateTime(2026, 11, 30, 18, 30, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 31, 18, 30, 0, DateTimeKind.Utc),
            Arg.Any<CancellationToken>());
        // Oldest first: the advance on the day it was taken, then the bill's two payments.
        result.Value!.Select(r => (r.Source, r.Amount, r.Method)).Should().Equal(
            (CollectionSource.IpAdvance, 600m, PaymentMethod.Cash),
            (CollectionSource.FromIpAdvance, 600m, PaymentMethod.Cash),
            (CollectionSource.Counter, 1000m, PaymentMethod.Upi));
        var advance = result.Value![0];
        advance.PaidAt.Should().Be(takenAt);
        advance.PaymentId.Should().Be(advanceId);
        advance.InvoiceId.Should().BeEmpty();
        advance.InvoiceNumber.Should().Be("ADM-2026-2");
        advance.PatientName.Should().Be("Selvi Ramasamy");
        advance.ReferenceNumber.Should().Be("Paid by husband");
        advance.EncounterType.Should().Be(VisitType.IP);
        advance.LineItem.Should().BeEquivalentTo(new { BillingType = BillingType.InpatientCharge, ServiceId = "IP advance", Total = 600m, PaymentStatus = PaymentStatus.Paid });
    }

    [Fact]
    public async Task GetCollectionsAsync_ForAConsultantsOwnLogin_KeepsOnlyTheirLines()
    {
        var mine = Guid.NewGuid();
        var someoneElse = Guid.NewGuid();
        var invoice = Invoice.Create(
            "INV-2026-000021",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [
                new InvoiceLineItemSpec(BillingType.Consultation, "ortho", mine.ToString(), null, null, 1, 400m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Consultation, "ent", someoneElse.ToString(), null, null, 1, 300m, 0m, false, null),
            ],
            createdBy: null);
        var payments = invoice.Items.Select(line => (Payment.Create(invoice.Id, line.Id, line.Total, PaymentMethod.Cash, null, null), invoice)).ToList();
        _repository.GetPaymentsTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(payments);
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType>());
        var from = DateTimeOffset.UtcNow.AddDays(-1);

        var result = await _sut.GetCollectionsAsync(new CollectionListQuery { From = from, To = from.AddDays(1) }, mine, CancellationToken.None);

        result.Value!.Should().ContainSingle().Which.Amount.Should().Be(400m);
        result.Value![0].EncounterType.Should().BeNull();
        // An IP advance names no consultant (ADR-257).
        await _ipAdvances.DidNotReceive().GetTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPagedAsync_TagsEachBillWithItsVisitsEncounterTypeInOneLookup()
    {
        Invoice Bill(string number, Guid visitId) => Invoice.Create(
            number,
            _patientId,
            visitId,
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, "cardiology", "dr-revathi", null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        var opVisitId = Guid.NewGuid();
        var emergencyVisitId = Guid.NewGuid();
        var missingVisitId = Guid.NewGuid();
        var opBill = Bill("INV-2026-000010", opVisitId);
        var secondOpBill = Bill("INV-2026-000011", opVisitId);
        var emergencyBill = Bill("INV-2026-000012", emergencyVisitId);
        var orphanBill = Bill("INV-2026-000013", missingVisitId);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { opBill, secondOpBill, emergencyBill, orphanBill }, 4));
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType> { [opVisitId] = VisitType.OP, [emergencyVisitId] = VisitType.Emergency });

        var page = await _sut.GetPagedAsync(new InvoiceListQuery(), CancellationToken.None);

        page.Items.Select(i => i.EncounterType).Should().Equal(VisitType.OP, VisitType.OP, VisitType.Emergency, null);
        await _patientVisitService.Received(1).GetVisitTypesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3 && ids.Contains(opVisitId) && ids.Contains(emergencyVisitId) && ids.Contains(missingVisitId)),
            Arg.Any<CancellationToken>());
        await _patientVisitService.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default, default);
    }

    // ADR-200: the OP Report shows each consultation line's OPD token.
    private static OpdTokenResponse Token(Guid consultantId, OpdTokenQueue queue, int number) => new()
    {
        ConsultationId = Guid.NewGuid(),
        ConsultantId = consultantId,
        TokenDate = new DateOnly(2026, 12, 6),
        TokenQueue = queue,
        TokenNumber = number,
        TokenLabel = OpdTokenLabel.Format(queue, number),
    };

    [Fact]
    public async Task GetPagedAsync_GivesEachConsultationLineItsDoctorsTokenInOneLookup()
    {
        var drKarthikeyan = Guid.NewGuid();
        var drLakshmanan = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var opBill = Invoice.Create(
            "INV-2026-137",
            _patientId,
            visitId,
            "Petchiammal Muthu",
            "41030",
            [
                new InvoiceLineItemSpec(BillingType.Consultation, "ortho", drKarthikeyan.ToString(), null, null, 1, 250m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Consultation, "gen-med", drLakshmanan.ToString(), null, null, 1, 250m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Laboratory, "lab", drKarthikeyan.ToString(), "cbc", null, 1, 250m, 0m, false, null),
            ],
            createdBy: null);
        // A walk-in bill with no registered visit carries the patient's id as its visit.
        var walkInBill = Invoice.Create(
            "INV-2026-138",
            _patientId,
            _patientId,
            "Petchiammal Muthu",
            "41030",
            [new InvoiceLineItemSpec(BillingType.Consultation, "ortho", drKarthikeyan.ToString(), null, null, 1, 250m, 0m, false, null)],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { opBill, walkInBill }, 2));
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType>());
        // Only Dr. Karthikeyan's line is paid, so only it has a token.
        _patientVisitService.GetOpdTokensAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<OpdTokenResponse>> { [visitId] = [Token(drKarthikeyan, OpdTokenQueue.Regular, 3)] });

        var page = await _sut.GetPagedAsync(new InvoiceListQuery(), CancellationToken.None);

        page.Items[0].Items.Select(i => (i.TokenLabel, i.TokenQueue)).Should().Equal(
            ("R-3", OpdTokenQueue.Regular),
            (null, null),
            (null, null));
        page.Items[1].Items.Single().TokenLabel.Should().BeNull();
        await _patientVisitService.Received(1).GetOpdTokensAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(visitId)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetPagedAsync_WhenTheTokenLookupFails_StillListsTheBills()
    {
        var bill = Invoice.Create(
            "INV-2026-139",
            _patientId,
            Guid.NewGuid(),
            "Vanitha Selvakumar",
            "41032",
            [new InvoiceLineItemSpec(BillingType.Consultation, "gen-med", Guid.NewGuid().ToString(), null, null, 1, 250m, 0m, false, null)],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>()).Returns((new List<Invoice> { bill }, 1));
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType>());
        _patientVisitService.GetOpdTokensAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("database unavailable"));

        var page = await _sut.GetPagedAsync(new InvoiceListQuery(), CancellationToken.None);

        page.Items.Should().ContainSingle().Which.Items.Single().TokenLabel.Should().BeNull();
    }

    [Fact]
    public async Task GetByIdAsync_GivesTheConsultationLineItsToken()
    {
        var drKarthikeyan = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var bill = Invoice.Create(
            "INV-2026-138",
            _patientId,
            visitId,
            "Isakki Raja",
            "41031",
            [new InvoiceLineItemSpec(BillingType.Consultation, "ortho", drKarthikeyan.ToString(), null, null, 1, 400m, 0m, false, null)],
            createdBy: null);
        _repository.GetByIdAsync(bill.Id, Arg.Any<CancellationToken>()).Returns(bill);
        _patientVisitService.GetOpdTokensAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<OpdTokenResponse>> { [visitId] = [Token(drKarthikeyan, OpdTokenQueue.Priority, 1)] });

        var result = await _sut.GetByIdAsync(bill.Id, CancellationToken.None);

        result.Value!.Items.Single().Should().Match<InvoiceLineItemResponse>(i => i.TokenLabel == "P-1" && i.TokenQueue == OpdTokenQueue.Priority);
    }

    // ADR-134: the bill keeps its visit's encounter type so Accounts can list OP and IP apart.
    [Fact]
    public async Task CreateAsync_SavesTheVisitsEncounterTypeOnTheBill()
    {
        Invoice? saved = null;
        await _repository.AddAsync(Arg.Do<Invoice>(i => saved = i), Arg.Any<CancellationToken>());

        var result = await _sut.CreateAsync(ValidRequest(), actorId: null, CancellationToken.None);

        result.Value!.EncounterType.Should().Be(VisitType.OP);
        saved!.EncounterType.Should().Be(VisitType.OP);
    }

    [Fact]
    public async Task CreateAsync_ForAnIpdFinalBillWithNoVisit_SavesItAsIp()
    {
        var request = ValidRequest() with
        {
            VisitId = _patientId,
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.InpatientCharge, ServiceId = "BedCharge: General ward", Quantity = 1, UnitPrice = 1500m }],
        };

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.EncounterType.Should().Be(VisitType.IP);
    }

    [Fact]
    public async Task CreateAsync_ForACounterBillWithNoVisit_SavesItAsOp()
    {
        // ADR-203: a patient billed with no visit on record (say an old patient brought over by
        // UHID) is an OP bill. Saved with none, OP Report and Collection Summary left it out.
        Invoice? saved = null;
        await _repository.AddAsync(Arg.Do<Invoice>(i => saved = i), Arg.Any<CancellationToken>());

        var result = await _sut.CreateAsync(ValidRequest() with { VisitId = _patientId }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.EncounterType.Should().Be(VisitType.OP);
        saved!.EncounterType.Should().Be(VisitType.OP);
    }

    [Fact]
    public async Task GetPagedAsync_UsesTheSavedEncounterTypeAndLooksUpOnlyBillsSavedWithoutOne()
    {
        var savedVisitId = Guid.NewGuid();
        var legacyVisitId = Guid.NewGuid();
        var savedBill = Invoice.Create(
            "INV-2026-000030", _patientId, savedVisitId, "Aravind Nadar", "NH20260001",
            [new InvoiceLineItemSpec(BillingType.InpatientCharge, null, null, "BedCharge", null, 1, 1500m, 0m, false, null)],
            createdBy: null,
            VisitType.IP);
        var legacyBill = Invoice.Create(
            "INV-2026-000031", _patientId, legacyVisitId, "Aravind Nadar", "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, "cardiology", "dr-revathi", null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { savedBill, legacyBill }, 2));
        _patientVisitService.GetVisitTypesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, VisitType> { [legacyVisitId] = VisitType.OP });

        var page = await _sut.GetPagedAsync(new InvoiceListQuery(), CancellationToken.None);

        page.Items.Select(i => i.EncounterType).Should().Equal(VisitType.IP, VisitType.OP);
        await _patientVisitService.Received(1).GetVisitTypesAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(legacyVisitId)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetRecentAsync_WithACategory_AsksTheRepositoryForThatCategoryOnly()
    {
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice>(), 0));

        await _sut.GetRecentAsync(10, AccountCategory.Ip, CancellationToken.None);

        await _repository.Received(1).GetPagedAsync(
            Arg.Is<InvoiceListQuery>(q => q.Category == AccountCategory.Ip && q.PageSize == 10 && q.Sort == "-createdAt"),
            Arg.Any<CancellationToken>());
    }

    // ADR-148: a consultant's own login lists only bills with their lines, and each bill's
    // discount and net amount are those of their lines alone.
    [Fact]
    public async Task GetRecentAsync_ForAConsultant_AsksForTheirBillsOnly_AndShowsTheirLinesAmountsOnly()
    {
        var invoice = Invoice.Create(
            "INV-2026-000004",
            _patientId,
            Guid.NewGuid(),
            "Esakkimuthu Mariappan",
            "P-2026-040004",
            [
                new InvoiceLineItemSpec(BillingType.Consultation, "ortho", "dr-karthikeyan", null, null, 1, 250m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Radiology, null, "dr-karthikeyan", null, null, 1, 300m, 0m, false, null),
                new InvoiceLineItemSpec(BillingType.Consultation, "genmed", "dr-lakshmanan", null, null, 1, 700m, 0m, false, null),
            ],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { invoice }, 1));
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Failure("PATIENTS.NOT_FOUND", "gone"));
        _patientVisitService.GetByIdAsync(_patientId, invoice.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Failure("PATIENTS.VISIT_NOT_FOUND", "gone"));

        var result = await _sut.GetRecentAsync(10, null, "dr-karthikeyan", CancellationToken.None);

        await _repository.Received(1).GetPagedAsync(
            Arg.Is<InvoiceListQuery>(q => q.ConsultantId == "dr-karthikeyan"),
            Arg.Any<CancellationToken>());
        result.Value!.Single().NetAmount.Should().Be(550m);
    }

    [Fact]
    public async Task GetDashboardSummaryAsync_ForAConsultant_CountsOnlyTheirLines()
    {
        _repository.GetLineTotalsSinceAsync(Arg.Any<DateTime>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new List<(DateTime, BillingType, decimal)>());

        await _sut.GetDashboardSummaryAsync(6, "dr-meena", CancellationToken.None);

        await _repository.Received(1).GetLineTotalsSinceAsync(Arg.Any<DateTime>(), "dr-meena", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetRecentAsync_ComposesPatientAndVisitContextIncludingMultipleConsultants()
    {
        var invoice = Invoice.Create(
            "INV-2026-000002",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, "cardiology", "dr-revathi", null, null, 1, 720m, 0m, false, null)],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { invoice }, 1));

        var departmentId = Guid.NewGuid();
        var cardiologistId = Guid.NewGuid();
        var referringId = Guid.NewGuid();
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { Age = 42, Gender = Gender.Male, PrimaryPhone = "9876543210" }));
        _patientVisitService.GetByIdAsync(_patientId, invoice.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse
            {
                VisitId = invoice.VisitId,
                PatientId = _patientId,
                VisitType = VisitType.OP,
                Consultations =
                [
                    new VisitConsultationResponse { DepartmentId = departmentId, ConsultantId = cardiologistId },
                    new VisitConsultationResponse { DepartmentId = departmentId, ConsultantId = referringId },
                ],
            }));

        var result = await _sut.GetRecentAsync(10, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value!.Single();
        row.Age.Should().Be(42);
        row.Gender.Should().Be(Gender.Male);
        row.ContactNumber.Should().Be("9876543210");
        row.RegistrationType.Should().Be(VisitType.OP);
        row.Consultants.Should().HaveCount(2);
        row.Consultants.Should().Contain(c => c.ConsultantId == cardiologistId && c.DepartmentId == departmentId);
        row.Consultants.Should().Contain(c => c.ConsultantId == referringId && c.DepartmentId == departmentId);
    }

    [Fact]
    public async Task GetRecentAsync_WhenVisitCannotBeResolved_FallsBackToInvoiceCreatedAtAndEmptyConsultants()
    {
        // Mirrors CreateInvoiceRequest.VisitId's own documented fallback: some invoices carry
        // a VisitId that never had a real PatientVisit behind it (e.g. OPD Billing Entry for a
        // returning patient before the Visit concept existed) — the feed must degrade
        // gracefully instead of failing the whole row.
        var invoice = Invoice.Create(
            "INV-2026-000003",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 500m, 0m, false, null)],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { invoice }, 1));

        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { Age = 30, Gender = Gender.Female, PrimaryPhone = "9000000000" }));
        _patientVisitService.GetByIdAsync(_patientId, invoice.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Failure("VISIT.NOT_FOUND", "not found"));

        var result = await _sut.GetRecentAsync(10, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value!.Single();
        row.RegistrationType.Should().BeNull();
        row.Consultants.Should().BeEmpty();
        row.AppointmentDateTime.Should().Be(invoice.CreatedAt);
        row.Age.Should().Be(30);
    }

    [Fact]
    public async Task GetRecentAsync_ReturnsTheBillsApprovedDiscountAlongsideItsNetAmount()
    {
        var invoice = Invoice.Create(
            "INV-2026-000004",
            _patientId,
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 120m, true, "superadmin")],
            createdBy: null);
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice> { invoice }, 1));
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse()));
        _patientVisitService.GetByIdAsync(_patientId, invoice.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Failure("VISIT.NOT_FOUND", "not found"));

        var result = await _sut.GetRecentAsync(10, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value!.Single();
        row.TotalDiscount.Should().Be(120m);
        row.NetAmount.Should().Be(600m);
    }

    [Fact]
    public async Task GetRecentAsync_ClampsAnOutOfRangeCountToTheAllowedMaximum()
    {
        _repository.GetPagedAsync(Arg.Any<InvoiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns((new List<Invoice>(), 0));

        await _sut.GetRecentAsync(500, null, CancellationToken.None);

        await _repository.Received(1).GetPagedAsync(Arg.Is<InvoiceListQuery>(q => q.PageSize == 50), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithOnlyARadiologyLine_RaisesNoLabOrder()
    {
        // ADR-216: a scan is worked on the Radiology page from the bill line, not by the lab.
        var serviceId = Guid.NewGuid();
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Radiology, ConsultantId = "dr-revathi", ServiceId = serviceId.ToString(), Quantity = 1, UnitPrice = 1500m },
            ],
        };
        _patientVisitService.GetByIdAsync(_patientId, request.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitType = VisitType.OP }));
        _labOrderService.CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<LabOrderResponse>.Success(new LabOrderResponse()));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _labOrderService.DidNotReceive().CreateFromInvoiceAsync(
            Arg.Any<CreateLabOrderFromInvoiceRequest>(),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    // ADR-144: a bedside scan's add-on can be raised at the counter, never below the hospital's
    // share in Masters (bedside price 500 less the doctor's 200 = 300); the rest is the consultant's.
    private CreateInvoiceRequest BedsideScanRequest(Guid serviceId, decimal? bedsideAmount, decimal unitPrice)
    {
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest
                {
                    BillingType = BillingType.Radiology,
                    ConsultantId = "dr-revathi",
                    ServiceId = serviceId.ToString(),
                    IsBedside = true,
                    BedsideAmount = bedsideAmount,
                    Quantity = 1,
                    UnitPrice = unitPrice,
                },
            ],
        };
        _patientVisitService.GetByIdAsync(_patientId, request.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitType = VisitType.OP }));
        _labOrderService.CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<LabOrderResponse>.Success(new LabOrderResponse()));
        return request;
    }

    private void GivenBedsideScan(Guid serviceId, decimal? bedsidePrice, decimal? bedsideDoctorCharge)
        => _diagnosticServiceService.GetByIdAsync(serviceId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse
            {
                Id = serviceId,
                Name = "ANC - Growth Scan",
                Price = 1000m,
                BedsidePrice = bedsidePrice,
                BedsideDoctorCharge = bedsideDoctorCharge,
            }));

    [Theory]
    [InlineData(500, 200)]
    [InlineData(600, 300)]
    [InlineData(300, 0)]
    public async Task CreateAsync_BedsideScan_GivesTheConsultantWhatIsAboveTheHospitalsShare(decimal bedsideAmount, decimal expectedDoctorCharge)
    {
        var serviceId = Guid.NewGuid();
        GivenBedsideScan(serviceId, bedsidePrice: 500m, bedsideDoctorCharge: 200m);

        var result = await _sut.CreateAsync(BedsideScanRequest(serviceId, bedsideAmount, 1000m + bedsideAmount), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.BedsideAmount.Should().Be(bedsideAmount);
        line.BedsideDoctorCharge.Should().Be(expectedDoctorCharge);
        line.UnitPrice.Should().Be(1000m + bedsideAmount);
    }

    [Fact]
    public async Task CreateAsync_BedsideScanBelowTheHospitalsShare_IsRefused()
    {
        var serviceId = Guid.NewGuid();
        GivenBedsideScan(serviceId, bedsidePrice: 500m, bedsideDoctorCharge: 200m);

        var result = await _sut.CreateAsync(BedsideScanRequest(serviceId, 299m, 1299m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.BedsideAmountTooLow);
        result.Error.Should().Contain("ANC - Growth Scan").And.Contain("300");
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_BedsideScanWithNoAmount_BillsTheMastersBedsidePrice()
    {
        var serviceId = Guid.NewGuid();
        GivenBedsideScan(serviceId, bedsidePrice: 500m, bedsideDoctorCharge: 200m);

        var result = await _sut.CreateAsync(BedsideScanRequest(serviceId, bedsideAmount: null, 1500m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.BedsideAmount.Should().Be(500m);
        line.BedsideDoctorCharge.Should().Be(200m);
    }

    // ADR-161: Pleural Tapping (price 2000, running cost 300) takes a doctor's charge at billing,
    // added on top of its price; Dressing - Minor doesn't.
    private CreateInvoiceRequest ProcedureRequest(Guid serviceId, decimal? doctorCharge, decimal unitPrice)
    {
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest
                {
                    BillingType = BillingType.Procedure,
                    ConsultantId = "dr-karthikeyan",
                    ServiceId = serviceId.ToString(),
                    DoctorCharge = doctorCharge,
                    Quantity = 1,
                    UnitPrice = unitPrice,
                },
            ],
        };
        _patientVisitService.GetByIdAsync(_patientId, request.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitType = VisitType.OP }));
        return request;
    }

    private void GivenProcedure(Guid serviceId, string name, decimal costPrice, bool doctorChargeAtBilling, decimal doctorShare = 0m)
        => _diagnosticTestService.GetByIdAsync(serviceId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticTestResponse>.Success(new DiagnosticTestResponse
            {
                Id = serviceId,
                Name = name,
                ServiceType = DiagnosticTestServiceType.Procedure,
                Price = 2000m,
                CostPrice = costPrice,
                DoctorChargeAtBilling = doctorChargeAtBilling,
                DoctorCharge = doctorShare,
            }));

    [Theory]
    [InlineData(1000)]
    [InlineData(0)]
    public async Task CreateAsync_ProcedureWithADoctorsCharge_KeepsItAsTheDoctorsShareOnTopOfTheRunningCost(decimal doctorCharge)
    {
        var serviceId = Guid.NewGuid();
        GivenProcedure(serviceId, "Pleural Tapping", costPrice: 300m, doctorChargeAtBilling: true);

        var result = await _sut.CreateAsync(ProcedureRequest(serviceId, doctorCharge, 2000m + doctorCharge), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.DoctorCharge.Should().Be(doctorCharge);
        line.UnitPrice.Should().Be(2000m + doctorCharge);
        line.UnitCost.Should().Be(300m + doctorCharge);
        line.UnitDoctorShare.Should().Be(doctorCharge);
    }

    [Fact]
    public async Task CreateAsync_ProcedureThatTakesADoctorsChargeWithoutOne_IsRefused()
    {
        var serviceId = Guid.NewGuid();
        GivenProcedure(serviceId, "Pleural Tapping", costPrice: 300m, doctorChargeAtBilling: true);

        var result = await _sut.CreateAsync(ProcedureRequest(serviceId, doctorCharge: null, 2000m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DoctorChargeRequired);
        result.Error.Should().Contain("Pleural Tapping");
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_DoctorsChargeOnAProcedureThatDoesNotTakeOne_IsRefused()
    {
        var serviceId = Guid.NewGuid();
        GivenProcedure(serviceId, "Dressing - Minor", costPrice: 150m, doctorChargeAtBilling: false);

        var result = await _sut.CreateAsync(ProcedureRequest(serviceId, doctorCharge: 500m, 2500m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DoctorChargeNotTaken);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    // ADR-169: the procedure's doctor's share (Masters) is kept as the line's doctor's share.
    [Theory]
    [InlineData(100, 50)]
    [InlineData(0, 150)]
    public async Task CreateAsync_ProcedureWithoutADoctorsCharge_KeepsItsDoctorsShareAndRunningCost(decimal doctorShare, decimal runningCost)
    {
        var serviceId = Guid.NewGuid();
        GivenProcedure(serviceId, "Dressing - Minor", costPrice: runningCost, doctorChargeAtBilling: false, doctorShare: doctorShare);

        var result = await _sut.CreateAsync(ProcedureRequest(serviceId, doctorCharge: null, 200m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.DoctorCharge.Should().BeNull();
        line.UnitCost.Should().Be(doctorShare + runningCost);
        line.UnitDoctorShare.Should().Be(doctorShare);
    }

    // ADR-162: an "Others - Specify" item is saved with its name and the cost entered with it, and
    // an "Others" scan raises no lab order (it has no Price List service to attach results to).
    [Fact]
    public async Task CreateAsync_OthersProcedure_KeepsItsNameAndTheEnteredCost()
    {
        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest
            {
                BillingType = BillingType.Procedure,
                ConsultantId = "dr-karthikeyan",
                CustomServiceName = "Wound wash with dressing",
                RunningCost = 400m,
                DoctorCharge = 1500m,
                Quantity = 1,
                UnitPrice = 2000m,
            }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.CustomServiceName.Should().Be("Wound wash with dressing");
        line.ServiceId.Should().BeNull();
        (line.UnitCost, line.UnitDoctorShare, line.DoctorCharge).Should().Be((1900m, 1500m, 1500m));
        await _diagnosticTestService.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OthersScan_KeepsTheDoctorsShareAndRaisesNoLabOrder()
    {
        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest
            {
                BillingType = BillingType.Radiology,
                ConsultantId = "dr-karthikeyan",
                CustomServiceName = "Doppler - Knee",
                RunningCost = 300m,
                DoctorCharge = 800m,
                Quantity = 1,
                UnitPrice = 2500m,
            }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        (line.UnitCost, line.UnitDoctorShare, line.DoctorCharge).Should().Be((1100m, 800m, 800m));
        await _labOrderService.DidNotReceive().CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_BedsideForAScanNotDoneAtTheBedside_IsRefused()
    {
        var serviceId = Guid.NewGuid();
        GivenBedsideScan(serviceId, bedsidePrice: null, bedsideDoctorCharge: null);

        var result = await _sut.CreateAsync(BedsideScanRequest(serviceId, 500m, 1500m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.BedsideNotOffered);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_PaidInSameRequest_StillCarriesTheBilledConsultantOntoTheLabOrder()
    {
        // ConsultantId is cleared as soon as a line is paid (ADR-048), so a fully-paid invoice
        // reaches the lab-order hook with ConsultantId == null — the lab order must fall back to
        // BilledConsultantId or the OPD Investigations List shows no consultant.
        var serviceId = Guid.NewGuid();
        var consultantId = Guid.NewGuid();
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = consultantId.ToString(), ServiceId = serviceId.ToString(), Quantity = 1, UnitPrice = 300m },
            ],
            Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 300m }],
        };
        _patientVisitService.GetByIdAsync(_patientId, request.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitType = VisitType.OP }));
        _labOrderService.CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<LabOrderResponse>.Success(new LabOrderResponse()));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _labOrderService.Received(1).CreateFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.Lines.Count == 1 && r.Lines[0].ConsultantId == consultantId),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithBothLaboratoryAndRadiologyLines_RaisesALabOrderForTheLaboratoryLineOnly()
    {
        var labServiceId = Guid.NewGuid();
        var radiologyServiceId = Guid.NewGuid();
        var request = ValidRequest() with
        {
            Items =
            [
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ConsultantId = "dr-revathi", ServiceId = labServiceId.ToString(), Quantity = 1, UnitPrice = 300m },
                new CreateInvoiceLineItemRequest { BillingType = BillingType.Radiology, ConsultantId = "dr-revathi", ServiceId = radiologyServiceId.ToString(), Quantity = 1, UnitPrice = 1500m },
            ],
        };
        _patientVisitService.GetByIdAsync(_patientId, request.VisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitType = VisitType.OP }));
        _labOrderService.CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<LabOrderResponse>.Success(new LabOrderResponse()));

        var result = await _sut.CreateAsync(request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _labOrderService.Received(1).CreateFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.Lines.Count == 1 && r.Lines[0].ServiceId == labServiceId),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetProcedureLineItemsAsync_MapsRepositoryRowsIntoProcedureListItems()
    {
        var invoiceId = Guid.NewGuid();
        var lineItemId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var row = new ProcedureLineItemRow(
            invoiceId,
            lineItemId,
            patientId,
            "Aravind Nadar",
            "NH20260001",
            "svc-dressing",
            "dr-revathi",
            "cardiology",
            new DateTime(2026, 9, 11, 10, 0, 0, DateTimeKind.Utc),
            PaymentStatus.Paid,
            500m);
        var query = new ProcedureListQuery { Page = 1, PageSize = 20 };
        _repository.GetProcedureLineItemsPagedAsync(query, Arg.Any<CancellationToken>())
            .Returns((new List<ProcedureLineItemRow> { row }, 1));

        var result = await _sut.GetProcedureLineItemsAsync(query, CancellationToken.None);

        result.TotalCount.Should().Be(1);
        var item = result.Items.Should().ContainSingle().Subject;
        item.InvoiceId.Should().Be(invoiceId);
        item.InvoiceLineItemId.Should().Be(lineItemId);
        item.PatientId.Should().Be(patientId);
        item.PatientName.Should().Be("Aravind Nadar");
        // None of these parse as a Guid — a genuinely free-text legacy row, so the id is
        // returned unchanged and the resolved name just mirrors it (there's no Masters
        // record to look up).
        item.ServiceId.Should().Be("svc-dressing");
        item.ServiceName.Should().Be("svc-dressing");
        item.ConsultantId.Should().Be("dr-revathi");
        item.ConsultantName.Should().Be("dr-revathi");
        item.DepartmentId.Should().Be("cardiology");
        item.DepartmentName.Should().Be("cardiology");
        item.PaymentStatus.Should().Be(PaymentStatus.Paid);
        item.Total.Should().Be(500m);
    }

    [Fact]
    public async Task GetProcedureLineItemsAsync_WhenIdsAreGuids_ResolvesNamesWithoutChangingTheIds()
    {
        var serviceId = Guid.NewGuid();
        var consultantId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();
        var row = new ProcedureLineItemRow(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Aravind Nadar",
            "NH20260001",
            serviceId.ToString(),
            consultantId.ToString(),
            departmentId.ToString(),
            new DateTime(2026, 9, 11, 10, 0, 0, DateTimeKind.Utc),
            PaymentStatus.Paid,
            500m);
        var query = new ProcedureListQuery { Page = 1, PageSize = 20 };
        _repository.GetProcedureLineItemsPagedAsync(query, Arg.Any<CancellationToken>())
            .Returns((new List<ProcedureLineItemRow> { row }, 1));
        _diagnosticTestService.GetByIdAsync(serviceId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticTestResponse>.Success(new DiagnosticTestResponse { Id = serviceId, Name = "Wound Dressing" }));
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = consultantId, Name = "Dr. Revathi" }));
        _departmentService.GetByIdAsync(departmentId, Arg.Any<CancellationToken>())
            .Returns(Result<DepartmentResponse>.Success(new DepartmentResponse { Id = departmentId, Name = "Cardiology" }));

        var result = await _sut.GetProcedureLineItemsAsync(query, CancellationToken.None);

        var item = result.Items.Should().ContainSingle().Subject;
        // The ids come back exactly as stored — the frontend still needs the real id (e.g. for
        // filtering) even though it renders the *Name field instead.
        item.ServiceId.Should().Be(serviceId.ToString());
        item.ServiceName.Should().Be("Wound Dressing");
        item.ConsultantId.Should().Be(consultantId.ToString());
        item.ConsultantName.Should().Be("Dr. Revathi");
        item.DepartmentId.Should().Be(departmentId.ToString());
        item.DepartmentName.Should().Be("Cardiology");
    }

    // DASH-01: the Executive Dashboard shows real billed revenue instead of mock numbers.
    [Fact]
    public async Task GetDashboardSummaryAsync_SumsRevenuePerMonthAndThisMonthByBillingType()
    {
        var now = DateTime.UtcNow;
        var thisMonth = MonthlySeries.StartUtc(1, now).AddMinutes(1);
        var threeMonthsAgo = now.AddMonths(-3);
        _repository.GetLineTotalsSinceAsync(Arg.Any<DateTime>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new List<(DateTime, BillingType, decimal)>
            {
                (thisMonth, BillingType.Consultation, 250m),
                (thisMonth, BillingType.Laboratory, 50m),
                (thisMonth, BillingType.Laboratory, 70m),
                (threeMonthsAgo, BillingType.Radiology, 900m),
            });

        var summary = await _sut.GetDashboardSummaryAsync(6, CancellationToken.None);

        summary.MonthlyRevenue.Should().HaveCount(6);
        summary.MonthlyRevenue.Last().Value.Should().Be(370m);
        summary.MonthlyRevenue.Sum(m => m.Value).Should().Be(1270m);
        summary.CurrentMonthByType.Should().BeEquivalentTo(
            new[]
            {
                new RevenueByBillingTypeResponse { BillingType = BillingType.Consultation, Amount = 250m },
                new RevenueByBillingTypeResponse { BillingType = BillingType.Laboratory, Amount = 120m },
            });
    }

    // ── ADR-109: bill discounts ─────────────────────────────────────────────────────────────

    private static readonly BillingActor Receptionist = new(Guid.NewGuid(), "reception1", IsSuperAdmin: false);
    private static readonly BillingActor SuperAdmin = new(Guid.NewGuid(), "superadmin", IsSuperAdmin: true);

    /// <summary>A ₹720 consultation and a ₹300 lab test, ₹100 off the consultation only.</summary>
    private CreateInvoiceRequest DiscountedRequest() => ValidRequest() with
    {
        Items =
        [
            new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, Quantity = 1, UnitPrice = 720m, Discount = 100m },
            new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ServiceId = "cbc", Quantity = 1, UnitPrice = 300m },
        ],
        DiscountType = InvoiceDiscountType.Amount,
        DiscountValue = 100m,
        DiscountReason = "Staff family",
    };

    private Invoice GivenSavedInvoice(params InvoiceLineItemSpec[] items)
    {
        var invoice = Invoice.Create("INV-2026-000050", _patientId, Guid.NewGuid(), "Aravind Nadar", "NH20260001",
            items.Length > 0 ? items : [new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null)], createdBy: null);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        return invoice;
    }

    [Fact]
    public async Task CreateAsync_WithAReceptionistsDiscount_SavesTheBillAtFullPriceWithAPendingRequest()
    {
        InvoiceDiscountRequest? saved = null;
        await _discountRequestRepository.AddAsync(Arg.Do<InvoiceDiscountRequest>(r => saved = r), Arg.Any<CancellationToken>());

        var result = await _sut.CreateAsync(DiscountedRequest(), Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(1020m, "nothing is discounted until a Super Admin approves");
        result.Value.TotalDiscount.Should().Be(0m);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Pending);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Pending);
        saved.Should().NotBeNull();
        saved!.Status.Should().Be(InvoiceDiscountRequestStatus.Pending);
        saved.TotalDiscount.Should().Be(100m);
        saved.Reason.Should().Be("Staff family");
        saved.RequestedByName.Should().Be("reception1");
        saved.Lines.Should().ContainSingle().Which.LineItemId.Should().Be(result.Value.Items[0].Id);
    }

    [Fact]
    public async Task CreateAsync_WithAReceptionistsDiscountAndAPayment_IsRefused()
    {
        var request = DiscountedRequest() with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 920m }] };

        var result = await _sut.CreateAsync(request, Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountApprovalPending);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithASuperAdminsDiscount_AppliesItAndTakesTheDiscountedPayment()
    {
        InvoiceDiscountRequest? saved = null;
        await _discountRequestRepository.AddAsync(Arg.Do<InvoiceDiscountRequest>(r => saved = r), Arg.Any<CancellationToken>());
        var request = DiscountedRequest() with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 920m }] };

        var result = await _sut.CreateAsync(request, SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(920m);
        result.Value.TotalDiscount.Should().Be(100m);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Approved);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        var consultation = result.Value.Items[0];
        consultation.Discount.Should().Be(100m);
        consultation.Total.Should().Be(620m);
        consultation.DiscountApproved.Should().BeTrue();
        consultation.DiscountApprovedBy.Should().Be("superadmin");
        saved!.Status.Should().Be(InvoiceDiscountRequestStatus.Approved);
        saved.DecidedByName.Should().Be("superadmin");
    }

    // ── ADR-136: Settings → Billing Approvals ───────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_WhenDiscountApprovalIsOff_AppliesAReceptionistsDiscountAndTakesThePayment()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { DiscountsNeedApproval = false });
        InvoiceDiscountRequest? saved = null;
        await _discountRequestRepository.AddAsync(Arg.Do<InvoiceDiscountRequest>(r => saved = r), Arg.Any<CancellationToken>());
        var request = DiscountedRequest() with { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 920m }] };

        var result = await _sut.CreateAsync(request, Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(920m);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Approved);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        result.Value.Items[0].DiscountApprovedBy.Should().Be("reception1", "the approval is recorded against whoever added the discount");
        saved!.Status.Should().Be(InvoiceDiscountRequestStatus.Approved);
        saved.DecidedByName.Should().Be("reception1");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_WhenDiscountsAreSwitchedOff_RefusesADiscountedBill(bool superAdmin)
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { DiscountsDisabled = true });

        var result = await _sut.CreateAsync(DiscountedRequest(), superAdmin ? SuperAdmin : Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountsDisabled);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenDiscountsAreSwitchedOff_StillSavesABillWithoutADiscount()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { DiscountsDisabled = true });

        var result = await _sut.CreateAsync(ValidRequest(), Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_FromAServerSideCallerWithADiscount_TreatsItAsARequestNotAnApproval()
    {
        var result = await _sut.CreateAsync(DiscountedRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.TotalDiscount.Should().Be(0m);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Pending);
    }

    [Theory]
    [InlineData(BillingType.Pharmacy)]
    [InlineData(BillingType.InpatientCharge)]
    public async Task CreateAsync_WithADiscountOnANonOpLine_IsRefused(BillingType billingType)
    {
        var request = DiscountedRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = billingType, Quantity = 1, UnitPrice = 500m, Discount = 50m }],
        };

        var result = await _sut.CreateAsync(request, SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountNotEligible);
    }

    [Fact]
    public async Task CreateAsync_WithoutADiscount_RaisesNoRequest()
    {
        var result = await _sut.CreateAsync(ValidRequest(), Receptionist, CancellationToken.None);

        result.Value!.DiscountStatus.Should().BeNull();
        await _discountRequestRepository.DidNotReceive().AddAsync(Arg.Any<InvoiceDiscountRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WhileADiscountIsPending_IsRefused()
    {
        var invoice = GivenSavedInvoice();
        invoice.MarkDiscountPending(null);

        var result = await _sut.RecordPaymentAsync(invoice.Id, invoice.Items.Single().Id, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountApprovalPending);
        invoice.PaymentStatus.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task PayAsync_AfterAnApprovedDiscount_CollectsTheDiscountedAmountAcrossEveryUnpaidLine()
    {
        var invoice = GivenSavedInvoice(
            new InvoiceLineItemSpec(BillingType.Consultation, null, null, null, null, 1, 720m, 0m, false, null),
            new InvoiceLineItemSpec(BillingType.Laboratory, null, null, "cbc", null, 1, 300m, 0m, false, null));
        invoice.ApplyDiscount([(invoice.Items.First().Id, 100m)], "superadmin", null);
        var request = new PayInvoiceRequest
        {
            Payments =
            [
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Upi, Amount = 500m, ReferenceNumber = "UPI-1" },
                new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 420m },
            ],
        };

        var result = await _sut.PayAsync(invoice.Id, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.Received().AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Upi), Arg.Any<CancellationToken>());
        await _paymentRepository.Received().AddAsync(Arg.Is<Payment>(p => p.Method == PaymentMethod.Cash), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PayAsync_WhenTheRowsDontCoverTheAmountDue_IsRefused()
    {
        var invoice = GivenSavedInvoice();

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 700m }] }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PayAsync_OnAFullyDiscountedBill_SettlesItWithNoPaymentRows()
    {
        var invoice = GivenSavedInvoice();
        invoice.ApplyDiscount([(invoice.Items.Single().Id, 720m)], "superadmin", null);

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PayAsync_WithNoRowsWhileSomethingIsOwed_IsRefused()
    {
        var invoice = GivenSavedInvoice();

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
    }

    [Fact]
    public async Task PayAsync_WhileADiscountIsPending_IsRefused()
    {
        var invoice = GivenSavedInvoice();
        invoice.MarkDiscountPending(null);

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountApprovalPending);
    }

    [Fact]
    public async Task PayAsync_OnAPaidBill_IsRefused()
    {
        var invoice = GivenSavedInvoice();
        invoice.MarkItemPaid(invoice.Items.Single().Id, null);

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.NothingToPay);
    }

    [Fact]
    public async Task PayAsync_OnTheConsultationLine_IssuesTheVisitsOpNumber()
    {
        var invoice = GivenSavedInvoice();
        GivenOpNumberIssued(invoice.VisitId, "OP-2026-000045");

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] }, actorId: null, CancellationToken.None);

        result.Value!.OpNumber.Should().Be("OP-2026-000045");
    }

    [Fact]
    public async Task VoidAsync_WhileADiscountIsPending_CancelsTheRequest()
    {
        var invoice = GivenSavedInvoice();
        var discountRequest = InvoiceDiscountRequest.Create(invoice, [(invoice.Items.Single(), 100m)], InvoiceDiscountType.Amount, 100m, "Staff family", "reception1", null);
        invoice.MarkDiscountPending(null);
        _discountRequestRepository.GetByInvoiceIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([discountRequest]);

        var result = await _sut.VoidAsync(invoice.Id, new VoidInvoiceRequest { Reason = "Patient left" }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Cancelled);
        discountRequest.Status.Should().Be(InvoiceDiscountRequestStatus.Cancelled);
    }

    // A bill that comes to ₹0 at the counter (a free consultation, a Super Admin's 100% discount)
    // is sent with an empty Payments list: nothing to collect, so it's saved paid.
    private CreateInvoiceRequest FreeConsultationRequest() => ValidRequest() with
    {
        Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, DepartmentId = "obg", ConsultantId = "dr-madhavi", Quantity = 1, UnitPrice = 0m }],
        Payments = [],
    };

    [Fact]
    public async Task CreateAsync_WithAZeroRupeeBillAndNoPaymentRows_SavesItPaidWithNoPaymentRecord()
    {
        var result = await _sut.CreateAsync(FreeConsultationRequest(), Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(0m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAnAmountOwedAndNoPaymentRows_IsRefusedAndSavesNothing()
    {
        var result = await _sut.CreateAsync(ValidRequest() with { Payments = [] }, Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaymentAmountMismatch);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAZeroRupeeBillAndNoPaymentsAtAll_StaysPending()
    {
        // Null, as the IPD final bill and pharmacy dispense send it: save unpaid, as before.
        var result = await _sut.CreateAsync(FreeConsultationRequest() with { Payments = null }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task CreateAsync_WithASuperAdminsFullDiscountAndNoPaymentRows_SavesItPaid()
    {
        var request = ValidRequest() with
        {
            Items = [new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, Quantity = 1, UnitPrice = 720m, Discount = 720m }],
            DiscountType = InvoiceDiscountType.Percent,
            DiscountValue = 100m,
            DiscountReason = "Staff family",
            Payments = [],
        };

        var result = await _sut.CreateAsync(request, SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(0m);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Approved);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithAReceptionistsDiscountAndNoPaymentRows_SavesItUnpaidForApproval()
    {
        var result = await _sut.CreateAsync(DiscountedRequest() with { Payments = [] }, Receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Pending);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Pending);
    }

    // ADR-117: a bill can only be made on one of the patient's own visits.
    [Fact]
    public async Task CreateAsync_OnAVisitThatIsNotThePatients_IsRefusedAndSavesNothing()
    {
        var otherVisitId = Guid.NewGuid();
        _patientVisitService.GetByIdAsync(_patientId, otherVisitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Failure("PATIENTS.VISIT_NOT_FOUND", "not found"));

        var result = await _sut.CreateAsync(ValidRequest() with { VisitId = otherVisitId }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.InvalidVisit);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Invoice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithNoRegisteredVisit_DoesNotLookUpAVisit()
    {
        // VisitId = PatientId is the documented "no visit" fallback (IPD final bill, pharmacy).
        var result = await _sut.CreateAsync(ValidRequest() with { VisitId = _patientId }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // ADR-118: money taken while a revert waits was dropped from every report once the revert was
    // approved, with no refund shown for it — so no payment is taken until it's decided.
    [Fact]
    public async Task PayAsync_WhileARevertIsWaitingForApproval_IsRefusedAndTakesNoPayment()
    {
        var invoice = GivenSavedInvoice();
        _revertRequestRepository.HasPendingAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.PayAsync(invoice.Id, new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 720m }] }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertPending);
        invoice.PaymentStatus.Should().Be(PaymentStatus.Pending);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordPaymentAsync_WhileARevertIsWaitingForApproval_IsRefusedAndTakesNoPayment()
    {
        var invoice = GivenSavedInvoice();
        _revertRequestRepository.HasPendingAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.RecordPaymentAsync(invoice.Id, invoice.Items.Single().Id, new RecordPaymentRequest { Method = PaymentMethod.Cash }, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertPending);
        await _paymentRepository.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ADR-153: each line keeps its cost from billing time, so a later Masters edit can't rewrite
    // the reports of days already billed.

    private CreateInvoiceRequest SingleLineRequest(CreateInvoiceLineItemRequest line)
    {
        _labOrderService.CreateFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<LabOrderResponse>.Success(new LabOrderResponse()));
        return ValidRequest() with { Items = [line] };
    }

    private Guid GivenConsultantCharging(Guid consultationTypeId, decimal? share)
    {
        var consultantId = Guid.NewGuid();
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse
            {
                Id = consultantId,
                Name = "Dr. S. Meena",
                ConsultationTypeCharges = [new ConsultationTypeChargeDto(consultationTypeId, share)],
            }));
        return consultantId;
    }

    [Theory]
    [InlineData(400)]
    [InlineData(0)]
    public async Task CreateAsync_ConsultationLine_KeepsTheConsultantsShareFromMasters(decimal share)
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 500m);
        var consultantId = GivenConsultantCharging(typeId, share);

        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, ConsultantId = consultantId.ToString(), ServiceId = typeId.ToString(), Quantity = 1, UnitPrice = 500m }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.UnitCost.Should().Be(share);
        line.UnitDoctorShare.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_ConsultationWhoseShareIsNotSetInMasters_SavesNoCost()
    {
        var typeId = Guid.NewGuid();
        GivenConsultationType(typeId, 500m);
        var consultantId = GivenConsultantCharging(typeId, share: null);

        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Consultation, ConsultantId = consultantId.ToString(), ServiceId = typeId.ToString(), Quantity = 1, UnitPrice = 500m }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().UnitCost.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_BedsideScan_KeepsTheDoctorsShareAndTheRunningCost()
    {
        var serviceId = Guid.NewGuid();
        _diagnosticServiceService.GetByIdAsync(serviceId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse
            {
                Id = serviceId,
                Name = "ANC - Growth Scan",
                Price = 1000m,
                DoctorCharge = 300m,
                CostPrice = 150m,
                BedsidePrice = 500m,
                BedsideDoctorCharge = 200m,
            }));

        // ₹600 at the bedside: the hospital's share is ₹300, so the consultant's part is ₹300.
        var result = await _sut.CreateAsync(BedsideScanRequest(serviceId, 600m, 1600m), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var line = result.Value!.Items.Single();
        line.UnitDoctorShare.Should().Be(600m);
        line.UnitCost.Should().Be(750m);
    }

    [Fact]
    public async Task CreateAsync_LabPackageWithoutItsOwnRunningCost_KeepsItsTestsTotal()
    {
        var packageId = Guid.NewGuid();
        var cbcId = Guid.NewGuid();
        var esrId = Guid.NewGuid();
        _diagnosticPackageService.GetByIdAsync(packageId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticPackageResponse>.Success(new DiagnosticPackageResponse
            {
                Id = packageId,
                Name = "Fever Profile",
                CostPrice = 0m,
                Items = [new DiagnosticPackageItemResponse { ServiceId = cbcId }, new DiagnosticPackageItemResponse { ServiceId = esrId }],
            }));
        _diagnosticServiceService.GetByIdAsync(cbcId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = cbcId, Name = "CBC", CostPrice = 90m }));
        _diagnosticServiceService.GetByIdAsync(esrId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = esrId, Name = "ESR", CostPrice = 30m }));

        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, PackageId = packageId, Quantity = 1, UnitPrice = 600m }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().UnitCost.Should().Be(120m);
    }

    [Fact]
    public async Task CreateAsync_WhenAMastersLookupFails_StillSavesTheBillWithoutACost()
    {
        var testId = Guid.NewGuid();
        _diagnosticTestService.GetByIdAsync(testId, Arg.Any<CancellationToken>())
            .Returns<Task<Result<DiagnosticTestResponse>>>(_ => throw new InvalidOperationException("Masters is down"));

        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Procedure, ServiceId = testId.ToString(), Quantity = 1, UnitPrice = 350m }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().UnitCost.Should().BeNull();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ADR-286: a lab line keeps the hospital's fixed percentage and the lab that gets the rest.
    [Fact]
    public async Task CreateAsync_LabTestAndPackage_KeepTheirFixedShareAndOutsideLab()
    {
        var qLab = Guid.NewGuid();
        var testId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        _diagnosticServiceService.GetByIdAsync(testId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = testId, Name = "Urine Culture", IsOutsourced = true, ProviderId = qLab, HospitalSharePercent = 40m }));
        _diagnosticPackageService.GetByIdAsync(packageId, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticPackageResponse>.Success(new DiagnosticPackageResponse { Id = packageId, Name = "Fever Profile", HospitalSharePercent = 60m }));

        var test = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ServiceId = testId.ToString(), Quantity = 1, UnitPrice = 750m }),
            actorId: null,
            CancellationToken.None);
        var package = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, PackageId = packageId, Quantity = 1, UnitPrice = 1200m }),
            actorId: null,
            CancellationToken.None);

        test.Value!.Items.Select(i => (i.HospitalSharePercent, i.OutsideLabId)).Should().Equal((40m, qLab));
        package.Value!.Items.Select(i => (i.HospitalSharePercent, i.OutsideLabId)).Should().Equal((60m, null));
    }

    [Fact]
    public async Task CreateAsync_WhenTheLabShareLookupFails_StillSavesTheBillWithoutOne()
    {
        var testId = Guid.NewGuid();
        _diagnosticServiceService.GetByIdAsync(testId, Arg.Any<CancellationToken>())
            .Returns<Task<Result<DiagnosticServiceResponse>>>(_ => throw new InvalidOperationException("Masters is down"));

        var result = await _sut.CreateAsync(
            SingleLineRequest(new CreateInvoiceLineItemRequest { BillingType = BillingType.Laboratory, ServiceId = testId.ToString(), Quantity = 1, UnitPrice = 300m }),
            actorId: null,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single().HospitalSharePercent.Should().BeNull();
    }

    private void GivenStaffName(Guid userId, string name) =>
        _userNames.GetNamesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(userId)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, string> { [userId] = name });

    private Invoice GivenSavedBill(Guid? createdBy)
    {
        var invoice = Invoice.Create(
            "INV-2026-1396",
            _patientId,
            _visitId,
            "Selvi Arumugam",
            "41027",
            [new InvoiceLineItemSpec(BillingType.Injection, null, null, null, null, 1, 150m, 0m, false, null)],
            createdBy);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        return invoice;
    }

    // ADR-264: the print named whoever was logged in, so a reprint by the Admin showed the Admin.
    [Fact]
    public async Task GetByIdAsync_NamesWhoMadeTheBill()
    {
        var makerId = Guid.NewGuid();
        GivenStaffName(makerId, "Ponmalar Sudalai");
        var invoice = GivenSavedBill(makerId);

        var result = await _sut.GetByIdAsync(invoice.Id, CancellationToken.None);

        result.Value!.BilledByName.Should().Be("Ponmalar Sudalai");
    }

    [Fact]
    public async Task CreateAsync_NamesTheStaffMemberBilling()
    {
        var makerId = Guid.NewGuid();
        GivenStaffName(makerId, "Ponmalar Sudalai");

        var result = await _sut.CreateAsync(ValidRequest(), makerId, CancellationToken.None);

        result.Value!.BilledByName.Should().Be("Ponmalar Sudalai");
    }

    [Fact]
    public async Task PayAsync_BySomeoneElse_StillNamesWhoMadeTheBill()
    {
        var makerId = Guid.NewGuid();
        var payerId = Guid.NewGuid();
        GivenStaffName(makerId, "Ponmalar Sudalai");
        GivenStaffName(payerId, "Esakki Muthu");
        var invoice = GivenSavedBill(makerId);

        var result = await _sut.PayAsync(
            invoice.Id,
            new PayInvoiceRequest { Payments = [new CreateInvoicePaymentRequest { Method = PaymentMethod.Cash, Amount = 150m }] },
            payerId,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.BilledByName.Should().Be("Ponmalar Sudalai");
    }

    [Fact]
    public async Task GetByIdAsync_ForABillWithNoRecordedMaker_GivesNoName()
    {
        var invoice = GivenSavedBill(createdBy: null);

        var result = await _sut.GetByIdAsync(invoice.Id, CancellationToken.None);

        result.Value!.BilledByName.Should().BeNull();
        await _userNames.DidNotReceiveWithAnyArgs().GetNamesAsync(default!, default);
    }

    [Fact]
    public async Task CreateAsync_WhenTheNameLookupFails_StillSavesTheBill()
    {
        _userNames.GetNamesAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("Identity is down"));

        var result = await _sut.CreateAsync(ValidRequest(), Guid.NewGuid(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.BilledByName.Should().BeNull();
    }
}
