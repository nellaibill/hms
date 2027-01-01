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
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-193: editing a saved bill.</summary>
public class InvoiceServiceEditTests
{
    private readonly IInvoiceRepository _repository = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceRevertRequestRepository _revertRequestRepository = Substitute.For<IInvoiceRevertRequestRepository>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IPatientVisitService _patientVisitService = Substitute.For<IPatientVisitService>();
    private readonly ILabOrderService _labOrderService = Substitute.For<ILabOrderService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IDiagnosticServiceService _diagnosticServices = Substitute.For<IDiagnosticServiceService>();
    private readonly IInvoiceDiscountRequestRepository _discountRequests = Substitute.For<IInvoiceDiscountRequestRepository>();
    private readonly IBillingSettingsService _billingSettings = Substitute.For<IBillingSettingsService>();
    private readonly IUserNameLookup _userNames = Substitute.For<IUserNameLookup>();
    private readonly List<Payment> _recordedPayments = [];
    private readonly List<InvoiceDiscountRequest> _recordedDiscounts = [];
    private readonly FakeClock _clock = new();
    private readonly InvoiceService _sut;

    private readonly Guid _patientId = Guid.NewGuid();
    private readonly Guid _visitId = Guid.NewGuid();
    private readonly BillingActor _receptionist = new(Guid.NewGuid(), "reception1", IsSuperAdmin: false);

    public InvoiceServiceEditTests()
    {
        _sut = new InvoiceService(
            _repository,
            _payments,
            _discountRequests,
            _revertRequestRepository,
            Substitute.For<IInvoiceNumberGenerator>(),
            _patientService,
            _patientVisitService,
            _labOrderService,
            Substitute.For<IDiagnosticTestService>(),
            _diagnosticServices,
            Substitute.For<IDiagnosticPackageService>(),
            _consultantService,
            Substitute.For<IDepartmentService>(),
            Substitute.For<IConsultationTypeService>(),
            _activityLog,
            _billingSettings,
            _userNames,
            Substitute.For<ILogger<InvoiceService>>(),
            _clock);

        GivenVisit(_patientId, _visitId);
        _labOrderService.GetStartedInvoiceLinesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<Guid>());
        _labOrderService.SyncFromInvoiceAsync(Arg.Any<CreateLabOrderFromInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _payments.When(p => p.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>())).Do(call => _recordedPayments.Add(call.Arg<Payment>()));
        _discountRequests.When(r => r.AddAsync(Arg.Any<InvoiceDiscountRequest>(), Arg.Any<CancellationToken>())).Do(call => _recordedDiscounts.Add(call.Arg<InvoiceDiscountRequest>()));
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(BillingApprovalSettings.Default);
        _repository.GetByPatientIdAsync(default, default).ReturnsForAnyArgs(Array.Empty<Invoice>());
    }

    private void GivenVisit(Guid patientId, Guid visitId, VisitType visitType = VisitType.OP)
    {
        _patientService.GetByIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(Result<PatientResponse>.Success(new PatientResponse()));
        _patientVisitService.GetByIdAsync(patientId, visitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = visitId, PatientId = patientId, VisitType = visitType }));
    }

    private static InvoiceLineItemSpec Consultation(string consultantId = "dr-karthikeyan", decimal price = 500m, decimal? unitCost = null) =>
        new(BillingType.Consultation, "general-medicine", consultantId, null, null, 1, price, 0m, false, null, UnitCost: unitCost);

    private static InvoiceLineItemSpec Injection(decimal price = 150m) =>
        new(BillingType.Injection, null, "dr-karthikeyan", null, null, 1, price, 0m, false, null);

    private static InvoiceLineItemSpec LabTest(Guid serviceId, decimal price = 300m) =>
        new(BillingType.Laboratory, null, "dr-karthikeyan", serviceId.ToString(), null, 1, price, 0m, false, null);

    /// <summary>A lab test in Masters, so the Activity Log can name it.</summary>
    private Guid GivenLabTestInMasters(string name)
    {
        var id = Guid.NewGuid();
        _diagnosticServices.GetByIdAsync(id, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = id, Name = name }));
        return id;
    }

    private static UpdateInvoiceLineItemRequest NewLabRow(Guid serviceId, decimal price) => new()
    {
        BillingType = BillingType.Laboratory,
        ConsultantId = "dr-karthikeyan",
        ServiceId = serviceId.ToString(),
        Quantity = 1,
        UnitPrice = price,
    };

    /// <summary>A bill made just now for Kavin Murugesan's OP visit.</summary>
    private Invoice GivenBill(bool paid = false, params InvoiceLineItemSpec[] lines)
    {
        var invoice = Invoice.Create("INV-2026-57", _patientId, _visitId, "Kavin Murugesan", "41012", lines.Length > 0 ? lines : [Consultation()], createdBy: null, VisitType.OP);
        if (paid)
        {
            foreach (var line in invoice.Items.ToList())
            {
                invoice.MarkItemPaid(line.Id, null);
            }
        }

        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        return invoice;
    }

    /// <summary>The bill as it is saved — the edit request a form opened on it starts from.</summary>
    private UpdateInvoiceRequest AsSaved(Invoice invoice) => new()
    {
        PatientId = invoice.PatientId,
        VisitId = invoice.VisitId,
        PatientName = invoice.PatientName,
        PatientUhid = invoice.PatientUhid,
        Items = invoice.Items.Select(Row).ToList(),
    };

    private static UpdateInvoiceLineItemRequest Row(InvoiceLineItem line) => new()
    {
        Id = line.Id,
        BillingType = line.BillingType,
        DepartmentId = line.DepartmentId,
        ConsultantId = line.ConsultantId ?? line.BilledConsultantId,
        ServiceId = line.ServiceId,
        PackageId = line.PackageId,
        Quantity = line.Quantity,
        UnitPrice = line.UnitPrice,
    };

    [Fact]
    public async Task UpdateAsync_OnAnUnpaidBill_ChangesTheConsultantAndPriceAndKeepsTheBillNumber()
    {
        var invoice = GivenBill();
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi", UnitPrice = 700m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.InvoiceNumber.Should().Be("INV-2026-57");
        result.Value.NetAmount.Should().Be(700m);
        var line = result.Value.Items.Single();
        line.ConsultantId.Should().Be("dr-ramalakshmi");
        line.BilledConsultantId.Should().Be("dr-ramalakshmi");
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Action == ActivityLogActions.Update && r.Description.Contains("Edited invoice INV-2026-57") && r.Description.Contains("₹700")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAnUnpaidBill_AddsNewLinesAndRemovesLinesLeftOut()
    {
        var invoice = GivenBill(paid: false, Consultation(), Injection());
        var consultation = invoice.Items.Single(i => i.BillingType == BillingType.Consultation);
        var request = AsSaved(invoice) with
        {
            Items =
            [
                Row(consultation),
                new UpdateInvoiceLineItemRequest { BillingType = BillingType.File, Quantity = 1, UnitPrice = 50m },
            ],
        };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Select(i => i.BillingType).Should().BeEquivalentTo([BillingType.Consultation, BillingType.File]);
        result.Value.NetAmount.Should().Be(550m);
        invoice.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task UpdateAsync_LeavesALineThatComesBackUnchangedWithItsCost()
    {
        var invoice = GivenBill(paid: false, Consultation(unitCost: 300m));
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items, new UpdateInvoiceLineItemRequest { BillingType = BillingType.File, Quantity = 1, UnitPrice = 50m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Single(i => i.BillingType == BillingType.Consultation).UnitCost.Should().Be(300m);
    }

    // ADR-286: the fixed lab share follows the same rule as the cost — an untouched test keeps the
    // one it was billed with, and a test added now takes today's from Masters.
    [Fact]
    public async Task UpdateAsync_KeepsAnUntouchedLabTestsShare_AndGivesAnAddedTestTodays()
    {
        var qLab = Guid.NewGuid();
        var cultureId = Guid.NewGuid();
        var thyroidId = Guid.NewGuid();
        foreach (var (id, name, percent) in new[] { (cultureId, "Urine Culture", 35m), (thyroidId, "Thyroid Profile", 30m) })
        {
            _diagnosticServices.GetByIdAsync(id, Arg.Any<CancellationToken>())
                .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = id, Name = name, IsOutsourced = true, ProviderId = qLab, HospitalSharePercent = percent }));
        }

        var invoice = GivenBill(paid: false, LabTest(cultureId, 750m) with { HospitalSharePercent = 40m, OutsideLabId = null });
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items, NewLabRow(thyroidId, 500m)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Select(i => (i.ServiceId, i.HospitalSharePercent, i.OutsideLabId)).Should().BeEquivalentTo(
            new (string?, decimal?, Guid?)[] { (cultureId.ToString(), 40m, null), (thyroidId.ToString(), 30m, qLab) });
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_ChangesOnlyTheConsultantAndTheBillStaysPaid()
    {
        var invoice = GivenBill(paid: true);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaymentStatus.Should().Be(PaymentStatus.Paid);
        result.Value.NetAmount.Should().Be(500m);
        var line = result.Value.Items.Single();
        line.BilledConsultantId.Should().Be("dr-ramalakshmi");
        line.ConsultantId.Should().BeNull("a paid line keeps its current consultant cleared (ADR-048)");
    }

    [Fact]
    public async Task UpdateAsync_ChangingTheConsultationsConsultant_MovesTheVisitToTheNewDoctorsQueue()
    {
        var drKarthikeyan = Guid.NewGuid();
        var drRamalakshmi = Guid.NewGuid();
        var generalMedicine = Guid.NewGuid();
        var invoice = GivenBill(lines: new InvoiceLineItemSpec(BillingType.Consultation, generalMedicine.ToString(), drKarthikeyan.ToString(), null, null, 1, 500m, 0m, false, null));
        _consultantService.GetByIdAsync(drRamalakshmi, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = drRamalakshmi, Name = "Dr. Ramalakshmi" }));
        _consultantService.GetByIdAsync(drKarthikeyan, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = drKarthikeyan, Name = "Dr. Karthikeyan" }));
        _patientVisitService.MoveConsultationAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(Result.Success());
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = drRamalakshmi.ToString() }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.Received(1).MoveConsultationAsync(
            _patientId, _visitId, drKarthikeyan, drRamalakshmi, generalMedicine, _receptionist.UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_KeepingTheConsultant_MovesNothing()
    {
        var drKarthikeyan = Guid.NewGuid();
        var invoice = GivenBill(lines: new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), drKarthikeyan.ToString(), null, null, 1, 500m, 0m, false, null));
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { UnitPrice = 600m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.DidNotReceiveWithAnyArgs().MoveConsultationAsync(default, default, default, default, default, default, default);
    }

    /// <summary>Another live bill on <paramref name="visitId"/> with
    /// <paramref name="consultantId"/>'s consultation (ADR-229).</summary>
    private void GivenOtherConsultationBill(Guid visitId, Guid consultantId)
    {
        var other = Invoice.Create("INV-2026-56", _patientId, visitId, "Kavin Murugesan", "41012",
            [new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), consultantId.ToString(), null, null, 1, 500m, 0m, false, null)],
            createdBy: null, VisitType.OP);
        _repository.GetByPatientIdAsync(_patientId, Arg.Any<CancellationToken>()).Returns([other]);
    }

    [Fact]
    public async Task UpdateAsync_ChangingTheConsultantToOneAlreadyBilledOnTheVisit_RefusesTheEdit()
    {
        var drKarthikeyan = Guid.NewGuid();
        var drRamalakshmi = Guid.NewGuid();
        _consultantService.GetByIdAsync(drRamalakshmi, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = drRamalakshmi, Name = "Dr. Ramalakshmi" }));
        GivenOtherConsultationBill(_visitId, drRamalakshmi);
        var invoice = GivenBill(paid: true, new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), drKarthikeyan.ToString(), null, null, 1, 500m, 0m, false, null));
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = drRamalakshmi.ToString() }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationAlreadyBilled);
        result.Error.Should().Contain("Dr. Ramalakshmi").And.Contain("INV-2026-56");
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_MovingTheBillToAVisitWithTheDoctorBilled_RefusesTheEdit()
    {
        var drKarthikeyan = Guid.NewGuid();
        var otherVisitId = Guid.NewGuid();
        GivenVisit(_patientId, otherVisitId);
        GivenOtherConsultationBill(otherVisitId, drKarthikeyan);
        var invoice = GivenBill(lines: new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), drKarthikeyan.ToString(), null, null, 1, 500m, 0m, false, null));

        var result = await _sut.UpdateAsync(invoice.Id, AsSaved(invoice) with { VisitId = otherVisitId }, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.ConsultationAlreadyBilled);
    }

    // A visit billed twice before ADR-229 (INV-2026-582/583): its bills can still be edited, as
    // long as the edit brings no consultant the visit already has billed.
    [Fact]
    public async Task UpdateAsync_OnABillDoubledBeforeTheRule_StillSavesAnEditThatKeepsTheConsultant()
    {
        var drKarthikeyan = Guid.NewGuid();
        GivenOtherConsultationBill(_visitId, drKarthikeyan);
        var invoice = GivenBill(lines: new InvoiceLineItemSpec(BillingType.Consultation, Guid.NewGuid().ToString(), drKarthikeyan.ToString(), null, null, 1, 500m, 0m, false, null));
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { UnitPrice = 600m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_RefusesAnAmountChange()
    {
        var invoice = GivenBill(paid: true);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { UnitPrice = 300m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.PaidAmountsLocked);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_RefusesRemovingALine()
    {
        var invoice = GivenBill(paid: true, Consultation(), Injection());
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0]] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.PaidAmountsLocked);
    }

    [Fact]
    public async Task UpdateAsync_MovesThePaidBillToAnotherPatientsVisit()
    {
        var invoice = GivenBill(paid: true);
        var otherPatientId = Guid.NewGuid();
        var otherVisitId = Guid.NewGuid();
        GivenVisit(otherPatientId, otherVisitId, VisitType.Emergency);
        var request = AsSaved(invoice) with { PatientId = otherPatientId, VisitId = otherVisitId, PatientName = "mary jebakani", PatientUhid = "41013" };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PatientId.Should().Be(otherPatientId);
        result.Value.VisitId.Should().Be(otherVisitId);
        result.Value.PatientName.Should().Be("Mary Jebakani");
        result.Value.PatientUhid.Should().Be("41013");
        invoice.EncounterType.Should().Be(VisitType.Emergency);
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Description.Contains("moved from Kavin Murugesan (41012) to Mary Jebakani (41013)")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_RefusesMovingToAVisitThatIsNotThePatients()
    {
        var invoice = GivenBill();
        var request = AsSaved(invoice) with { VisitId = Guid.NewGuid() };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.InvalidVisit);
    }

    [Fact]
    public async Task UpdateAsync_RefusesYesterdaysBill()
    {
        var invoice = GivenBill();
        _clock.UtcNow = DateTimeOffset.UtcNow.AddDays(1);

        var result = await _sut.UpdateAsync(invoice.Id, AsSaved(invoice), _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
        result.Error.Should().Contain("Only today's bills");
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAnOlderBill_LetsASuperAdminEdit()
    {
        // ADR-223: a Super Admin can correct a bill from any day; its amounts stay locked once paid.
        var invoice = GivenBill(paid: true);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);

        result.Value!.CanEdit.Should().BeTrue(result.Value.Reason);
        result.Value.AmountsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_OnAnOlderPaidBill_LetsAnAdminChangeTheConsultant()
    {
        // ADR-228: an Admin edits any day's bill like a Super Admin, amounts still locked once paid.
        var invoice = GivenBill(paid: true);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }] };
        var admin = new BillingActor(Guid.NewGuid(), "lakshmanan", IsSuperAdmin: false, EditsAnyDay: true);

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.Items.Single().BilledConsultantId.Should().Be("dr-ramalakshmi");
    }

    [Fact]
    public async Task UpdateAsync_OnAnOlderBill_StillStopsSomeoneWhoIsNeitherAdminNorSuperAdmin()
    {
        var invoice = GivenBill(paid: true);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }] };
        var receptionist = new BillingActor(Guid.NewGuid(), "reception1", IsSuperAdmin: false);

        var result = await _sut.UpdateAsync(invoice.Id, request, receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
        result.Error.Should().Contain("Only today's bills");
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAnOlderBill_StillStopsAReceptionist()
    {
        var invoice = GivenBill(paid: true);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.Reason.Should().Contain("Only today's bills");
    }

    [Fact]
    public async Task UpdateAsync_OnAnOlderPaidBill_LetsASuperAdminChangeTheConsultantAndLogsTheBillsDay()
    {
        var invoice = GivenBill(paid: true);
        var billDay = InvoiceRevertService.HospitalDate(invoice.CreatedAt).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }] };
        var superAdmin = new BillingActor(Guid.NewGuid(), "superadmin", IsSuperAdmin: true);

        var result = await _sut.UpdateAsync(invoice.Id, request, superAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.Items.Single().BilledConsultantId.Should().Be("dr-ramalakshmi");
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Description.Contains($"(bill of {billDay})")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAnOlderPaidBill_KeepsTheAmountsLockedForASuperAdmin()
    {
        var invoice = GivenBill(paid: true);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { UnitPrice = request.Items[0].UnitPrice + 100m }] };
        var superAdmin = new BillingActor(Guid.NewGuid(), "superadmin", IsSuperAdmin: true);

        var result = await _sut.UpdateAsync(invoice.Id, request, superAdmin, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.PaidAmountsLocked);
    }

    [Fact]
    public async Task UpdateAsync_RefusesABillWithACancellationWaiting()
    {
        var invoice = GivenBill();
        _revertRequestRepository.HasPendingAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(true);

        var result = await _sut.UpdateAsync(invoice.Id, AsSaved(invoice), _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
    }

    [Fact]
    public async Task UpdateAsync_RefusesABillWithADiscount()
    {
        var invoice = GivenBill();
        invoice.ApplyDiscount([(invoice.Items.Single().Id, 100m)], "superadmin", null);

        var result = await _sut.UpdateAsync(invoice.Id, AsSaved(invoice), _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
        result.Error.Should().Contain("discount");
    }

    [Fact]
    public async Task UpdateAsync_RefusesALineIdThatIsNotOnTheBill()
    {
        var invoice = GivenBill();
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { Id = Guid.NewGuid() }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.LineItemNotFound);
    }

    [Fact]
    public async Task UpdateAsync_WithNothingChanged_SavesNothing()
    {
        var invoice = GivenBill();

        var result = await _sut.UpdateAsync(invoice.Id, AsSaved(invoice), _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _activityLog.DidNotReceive().LogAsync(Arg.Any<ActivityLogRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_RefusesRemovingALabLineWhoseSampleIsCollected()
    {
        var invoice = GivenBill(paid: false, Consultation(), LabTest(Guid.NewGuid()));
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([labLine.Id]);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(i => i.Id != labLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.LabAlreadyStarted);
    }

    [Fact]
    public async Task UpdateAsync_AnAdminRemovesALabLineWhoseSampleIsCollected_AndItsTestComesOffTheLabList()
    {
        // ADR-262: whoever edits any day's bill can; the lab order is told to drop the started test.
        var admin = new BillingActor(Guid.NewGuid(), "lakshmanan", IsSuperAdmin: false, EditsAnyDay: true);
        var invoice = GivenBill(paid: false, Consultation(), LabTest(Guid.NewGuid()));
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([labLine.Id]);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(i => i.Id != labLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.Items.Should().ContainSingle(i => i.BillingType == BillingType.Consultation);
        await _labOrderService.Received(1).SyncFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.InvoiceId == invoice.Id && r.Lines.Count == 0 && r.RemoveStartedTests),
            admin.UserId,
            Arg.Any<CancellationToken>());
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Description.Contains("sample was already collected taken off the lab's list")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_AnAdminChangingOnlyAConsultant_LeavesStartedTestsOnTheLabList()
    {
        var admin = new BillingActor(Guid.NewGuid(), "lakshmanan", IsSuperAdmin: false, EditsAnyDay: true);
        var invoice = GivenBill(paid: false, LabTest(Guid.NewGuid()), LabTest(Guid.NewGuid()));
        var started = invoice.Items.First();
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([started.Id]);
        var removed = invoice.Items.Last();
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(i => i.Id != removed.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        await _labOrderService.Received(1).SyncFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.Lines.Count == 1 && !r.RemoveStartedTests),
            admin.UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_StillRefusesAnAdminMovingABillWhoseSampleIsCollected()
    {
        var admin = new BillingActor(Guid.NewGuid(), "lakshmanan", IsSuperAdmin: false, EditsAnyDay: true);
        var invoice = GivenBill(paid: false, LabTest(Guid.NewGuid()));
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([invoice.Items.Single().Id]);
        var otherPatientId = Guid.NewGuid();
        GivenVisit(otherPatientId, otherPatientId);
        var request = AsSaved(invoice) with { PatientId = otherPatientId, VisitId = otherPatientId, PatientName = "Mary Jebakani", PatientUhid = "41013" };

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.LabAlreadyStarted);
    }

    [Fact]
    public async Task GetEditStatusAsync_TellsWhoeverEditsAnyDayThatStartedLabLinesCanChange()
    {
        var invoice = GivenBill(paid: false, LabTest(Guid.NewGuid()));
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([invoice.Items.Single().Id]);

        var admin = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);
        var receptionist = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        admin.Value!.StartedLabLinesEditable.Should().BeTrue();
        admin.Value.LabStartedLineIds.Should().ContainSingle();
        receptionist.Value!.StartedLabLinesEditable.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateAsync_MovingABillToAPatientWithNoVisit_SavesItAsOp()
    {
        // ADR-203: a bill with no visit is an OP bill, not one with no encounter type.
        var invoice = Invoice.Create("INV-2026-58", _patientId, _visitId, "Kavin Murugesan", "41012", [Injection()], createdBy: null, VisitType.Emergency);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        var otherPatientId = Guid.NewGuid();
        GivenVisit(otherPatientId, otherPatientId);
        var request = AsSaved(invoice) with { PatientId = otherPatientId, VisitId = otherPatientId, PatientName = "Mary Jebakani", PatientUhid = "41013" };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        invoice.EncounterType.Should().Be(VisitType.OP);
    }

    [Fact]
    public async Task UpdateAsync_RefusesMovingABillWhoseSampleIsCollected()
    {
        var invoice = GivenBill(paid: false, LabTest(Guid.NewGuid()));
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([invoice.Items.Single().Id]);
        var otherPatientId = Guid.NewGuid();
        GivenVisit(otherPatientId, otherPatientId);
        var request = AsSaved(invoice) with { PatientId = otherPatientId, VisitId = otherPatientId, PatientName = "Mary Jebakani", PatientUhid = "41013" };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.LabAlreadyStarted);
    }

    [Fact]
    public async Task UpdateAsync_WithALabLine_UpdatesTheLabOrderFromTheEditedBill()
    {
        var serviceId = Guid.NewGuid();
        var invoice = GivenBill(paid: false, Consultation(), LabTest(serviceId));
        var consultation = invoice.Items.Single(i => i.BillingType == BillingType.Consultation);
        var request = AsSaved(invoice);
        request = request with { Items = [Row(consultation)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _labOrderService.Received(1).SyncFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.InvoiceId == invoice.Id && r.Lines.Count == 0),
            _receptionist.UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAPaidBill_SaysTheAmountsAreLocked()
    {
        var invoice = GivenBill(paid: true);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeTrue();
        result.Value.AmountsLocked.Should().BeTrue();
        result.Value.LockedByCompletedScan.Should().BeFalse();
    }

    private static InvoiceLineItemSpec Scan() =>
        new(BillingType.Radiology, null, "dr-meena", Guid.NewGuid().ToString(), null, 1, 1200m, 0m, false, null);

    /// <summary>A paid bill for a consultation and a scan the scan room has completed (ADR-211).</summary>
    private Invoice GivenBillWithCompletedScan()
    {
        var invoice = GivenBill(paid: true, Consultation(), Scan());
        invoice.Items.Single(i => i.BillingType == BillingType.Radiology).CompleteScan(_clock.UtcNow.UtcDateTime, null);
        return invoice;
    }

    [Fact]
    public async Task GetEditStatusAsync_WhenAScanOnTheBillIsCompleted_StopsAReceptionistAndAsksForThePopup()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.LockedByCompletedScan.Should().BeTrue();
        result.Value.Reason.Should().Contain("already completed the scan").And.Contain("Only an Admin or a Super Admin can edit it");
    }

    [Fact]
    public async Task GetEditStatusAsync_WhenAScanOnTheBillIsCompleted_StillLetsASuperAdminEdit()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);

        result.Value!.CanEdit.Should().BeTrue();
        result.Value.LockedByCompletedScan.Should().BeFalse();
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAnOlderBillWithACompletedScan_GivesTheOlderReasonWithoutThePopup()
    {
        var invoice = GivenBillWithCompletedScan();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.LockedByCompletedScan.Should().BeFalse("the existing rules come first and keep their behaviour");
        result.Value.Reason.Should().Contain("Only today's bills");
    }

    [Fact]
    public async Task UpdateAsync_WhenAScanOnTheBillIsCompleted_RefusesAReceptionist()
    {
        var invoice = GivenBillWithCompletedScan();
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }, request.Items[1]] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
        result.Error.Should().Contain("already completed the scan");
        invoice.Items.First().BilledConsultantId.Should().Be("dr-karthikeyan");
    }

    [Fact]
    public async Task UpdateAsync_WhenAScanOnTheBillIsCompleted_LetsASuperAdminChangeTheConsultant()
    {
        var invoice = GivenBillWithCompletedScan();
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { ConsultantId = "dr-ramalakshmi" }, request.Items[1]] };
        var superAdmin = new BillingActor(Guid.NewGuid(), "superadmin", IsSuperAdmin: true);

        var result = await _sut.UpdateAsync(invoice.Id, request, superAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
    }

    /// <summary>ADR-250: a paid bill for a consultation and a lab test whose results the lab has saved.</summary>
    private Invoice GivenBillWithCompletedLabTest()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid()));
        _labOrderService.GetTestsCompletedAtAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(_clock.UtcNow.UtcDateTime);
        return invoice;
    }

    private static UpdateInvoiceRequest WithConsultationConsultant(UpdateInvoiceRequest request, string consultantId) =>
        request with { Items = [.. request.Items.Select(i => i.BillingType == BillingType.Consultation ? i with { ConsultantId = consultantId } : i)] };

    [Fact]
    public async Task GetEditStatusAsync_WhenTheLabHasCompletedATest_StopsAReceptionistAndAsksForThePopup()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.LockedByCompletedLab.Should().BeTrue();
        result.Value.LockedByCompletedScan.Should().BeFalse();
        result.Value.Reason.Should().Contain("already completed the lab tests").And.Contain("Only an Admin or a Super Admin can edit it");
    }

    [Fact]
    public async Task GetEditStatusAsync_WhenTheLabHasCompletedATest_StillLetsAnAdminOrSuperAdminEdit()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);

        result.Value!.CanEdit.Should().BeTrue();
        result.Value.LockedByCompletedLab.Should().BeFalse();
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAnOlderBillWithACompletedLabTest_GivesTheOlderReasonWithoutThePopup()
    {
        var invoice = GivenBillWithCompletedLabTest();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.LockedByCompletedLab.Should().BeFalse("the existing rules come first and keep their behaviour");
        result.Value.Reason.Should().Contain("Only today's bills");
    }

    [Fact]
    public async Task GetEditStatusAsync_WhenNoLabTestIsCompleted_LeavesTheBillEditable()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid()));

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeTrue();
        result.Value.LockedByCompletedLab.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateAsync_WhenTheLabHasCompletedATest_RefusesAReceptionist()
    {
        var invoice = GivenBillWithCompletedLabTest();
        var request = WithConsultationConsultant(AsSaved(invoice), "dr-ramalakshmi");

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.EditNotAllowed);
        result.Error.Should().Contain("already completed the lab tests");
        invoice.Items.First(i => i.BillingType == BillingType.Consultation).BilledConsultantId.Should().Be("dr-karthikeyan");
    }

    [Fact]
    public async Task UpdateAsync_WhenTheLabHasCompletedATest_LetsAnAdminEditAnOlderBill()
    {
        var invoice = GivenBillWithCompletedLabTest();
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        var request = WithConsultationConsultant(AsSaved(invoice), "dr-ramalakshmi");
        var admin = new BillingActor(Guid.NewGuid(), "admin", IsSuperAdmin: false, EditsAnyDay: true);

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.Items.First(i => i.BillingType == BillingType.Consultation).BilledConsultantId.Should().Be("dr-ramalakshmi");
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAVoidedBill_SaysWhyItCantBeEdited()
    {
        var invoice = GivenBill();
        invoice.Void("Billed twice", null);

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanEdit.Should().BeFalse();
        result.Value.Reason.Should().Contain("voided");
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    // ── ADR-224: a paid bill's lab tests ────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_SwapsALabTestRefundingTheOldOneAndCollectingTheNewOne()
    {
        var hiv = GivenLabTestInMasters("HIV - ELISA");
        var hbsag = GivenLabTestInMasters("HBsAg");
        var invoice = GivenBill(paid: true, Consultation(), LabTest(hiv, 300m));
        var hivLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        var request = AsSaved(invoice);
        request = request with
        {
            Items = [.. request.Items.Select(row => row.Id == hivLine.Id ? row with { ServiceId = hbsag.ToString(), UnitPrice = 200m } : row)],
            SettlementMethod = PaymentMethod.Upi,
            SettlementReference = "UPI-4471",
        };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(700m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        labLine.ServiceId.Should().Be(hbsag.ToString());
        labLine.PaymentStatus.Should().Be(PaymentStatus.Paid);
        invoice.FindLineIncludingRemoved(hivLine.Id)!.IsDeleted.Should().BeTrue("the old test stays on record, soft-deleted");
        _recordedPayments.Select(p => (p.InvoiceLineItemId, p.Amount, p.Method, p.ReferenceNumber)).Should().BeEquivalentTo(
        [
            (labLine.Id, 200m, PaymentMethod.Upi, "UPI-4471"),
            (hivLine.Id, -300m, PaymentMethod.Upi, "UPI-4471"),
        ]);
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r =>
                r.Description.Contains("added lab test HBsAg (₹200.00 collected)")
                && r.Description.Contains("removed lab test HIV - ELISA (₹300.00 refunded)")
                && r.Description.Contains("₹100.00 refunded by Upi")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_ASwappedLabTestKeepsItsPlaceOnTheBill()
    {
        // ADR-247: the new test takes the old one's place, not the end of the bill.
        var crp = GivenLabTestInMasters("CRP");
        var cbc = GivenLabTestInMasters("CBC + ESR");
        var sgpt = GivenLabTestInMasters("S G P T");
        var hba1c = GivenLabTestInMasters("HbA1C");
        var invoice = GivenBill(paid: true, Consultation(), LabTest(crp), LabTest(cbc), LabTest(sgpt));
        var cbcLine = invoice.Items.Single(i => i.ServiceId == cbc.ToString());
        var request = AsSaved(invoice);
        request = request with
        {
            Items = [.. request.Items.Select(row => row.Id == cbcLine.Id ? row with { ServiceId = hba1c.ToString(), UnitPrice = 450m } : row)],
        };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Items.Select(i => i.ServiceId).Should().Equal(null, crp.ToString(), hba1c.ToString(), sgpt.ToString());
    }

    [Fact]
    public async Task UpdateAsync_OnAnUnpaidBill_KeepsTheLinesInTheOrderTheEditListsThem()
    {
        var crp = GivenLabTestInMasters("CRP");
        var sgpt = GivenLabTestInMasters("S G P T");
        var urine = GivenLabTestInMasters("Urine Routine");
        var invoice = GivenBill(paid: false, Consultation(), LabTest(crp), LabTest(sgpt));
        var saved = AsSaved(invoice);
        var request = saved with { Items = [saved.Items[0], saved.Items[1], NewLabRow(urine, 75m), saved.Items[2]] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Items.Select(i => i.ServiceId).Should().Equal(null, crp.ToString(), urine.ToString(), sgpt.ToString());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_AddsALabTestPaidInCashByDefault()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid(), 300m));
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items, NewLabRow(Guid.NewGuid(), 150m)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(950m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.Amount == 150m && p.Method == PaymentMethod.Cash);
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description.Contains("₹150.00 collected by Cash")), Arg.Any<CancellationToken>());
        await _labOrderService.Received(1).SyncFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.Lines.Count == 2),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_RemovesALabTestWithARefund()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid(), 300m), LabTest(Guid.NewGuid(), 100m));
        var removedLine = invoice.Items.Last();
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(row => row.Id != removedLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(800m);
        invoice.Items.Should().HaveCount(2);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.InvoiceLineItemId == removedLine.Id && p.Amount == -100m);
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_RefusesChangingALabTestWhoseSampleIsCollected()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid()));
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([labLine.Id]);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Select(row => row.Id == labLine.Id ? row with { ServiceId = Guid.NewGuid().ToString() } : row)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.LabAlreadyStarted);
        _recordedPayments.Should().BeEmpty();
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_AnAdminRemovesALabTestWhoseSampleIsCollected_WithARefund()
    {
        // ADR-262.
        var admin = new BillingActor(Guid.NewGuid(), "lakshmanan", IsSuperAdmin: false, EditsAnyDay: true);
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid(), 300m), LabTest(Guid.NewGuid(), 100m));
        var removedLine = invoice.Items.Last();
        _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([removedLine.Id]);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(row => row.Id != removedLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, admin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(800m);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.InvoiceLineItemId == removedLine.Id && p.Amount == -100m);
        await _labOrderService.Received(1).SyncFromInvoiceAsync(
            Arg.Is<CreateLabOrderFromInvoiceRequest>(r => r.Lines.Count == 1 && r.RemoveStartedTests),
            admin.UserId,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_StillRefusesAddingALineThatIsNotALabTestOrAFile()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid()));
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items, new UpdateInvoiceLineItemRequest { BillingType = BillingType.Procedure, ServiceId = Guid.NewGuid().ToString(), Quantity = 1, UnitPrice = 50m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.PaidAmountsLocked);
        result.Error.Should().Contain("lab tests and file charges");
        _recordedPayments.Should().BeEmpty();
    }

    // ADR-229: the File forgotten on a paid consultation bill (INV-2026-582/583) is added to that
    // bill and collected on the spot, instead of billing the consultation again.
    [Fact]
    public async Task UpdateAsync_OnAPaidBill_AddsAFileCollectingItsCharge()
    {
        var invoice = GivenBill(paid: true, Consultation());
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items, new UpdateInvoiceLineItemRequest { BillingType = BillingType.File, ServiceId = Guid.NewGuid().ToString(), Quantity = 1, UnitPrice = 100m }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(600m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.Amount == 100m && p.Method == PaymentMethod.Cash);
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description.Contains("added file") && r.Description.Contains("₹100.00 collected")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_RemovesAFileWithARefund()
    {
        var invoice = GivenBill(paid: true, Consultation(),
            new InvoiceLineItemSpec(BillingType.File, null, null, Guid.NewGuid().ToString(), null, 1, 100m, 0m, false, null));
        var fileLine = invoice.Items.Single(i => i.BillingType == BillingType.File);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(row => row.Id != fileLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(500m);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.InvoiceLineItemId == fileLine.Id && p.Amount == -100m);
    }

    [Fact]
    public async Task UpdateAsync_OnAPartPaidBill_KeepsItsLabTestsLocked()
    {
        var invoice = GivenBill(paid: false, Consultation(), LabTest(Guid.NewGuid()));
        invoice.MarkItemPaid(invoice.Items.First().Id, null);
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        var request = AsSaved(invoice);
        request = request with { Items = [.. request.Items.Where(row => row.Id != labLine.Id)] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.PaidAmountsLocked);
    }

    [Fact]
    public async Task GetEditStatusAsync_OnAFullyPaidBill_SaysItsLabTestsCanChange()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid()));

        var result = await _sut.GetEditStatusAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.AmountsLocked.Should().BeTrue();
        result.Value.PaidLabTestsEditable.Should().BeTrue();
    }

    [Fact]
    public async Task GetCollectionsAsync_KeepsThePaymentAndTheRefundOfALabTestTakenOffABill()
    {
        var invoice = GivenBill(paid: true, Consultation(), LabTest(Guid.NewGuid(), 300m));
        var labLine = invoice.Items.Single(i => i.BillingType == BillingType.Laboratory);
        var paid = Payment.Create(invoice.Id, labLine.Id, 300m, PaymentMethod.Cash, null, null);
        var refund = Payment.Create(invoice.Id, labLine.Id, -300m, PaymentMethod.Cash, null, null);
        invoice.RemoveRefundedLine(labLine.Id, null);
        _repository.GetPaymentsTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([(paid, invoice), (refund, invoice)]);

        var result = await _sut.GetCollectionsAsync(
            new CollectionListQuery { From = _clock.UtcNow.AddDays(-1), To = _clock.UtcNow.AddDays(1) },
            scopedConsultantId: null,
            CancellationToken.None);

        result.Value!.Select(p => p.Amount).Should().BeEquivalentTo([300m, -300m]);
    }

    // ---- ADR-238: a discount given in Edit Bill ----

    private static readonly BillingActor SuperAdmin = new(Guid.NewGuid(), "superadmin", IsSuperAdmin: true);

    /// <summary>The bill as saved, with <paramref name="discount"/> on its first line.</summary>
    private UpdateInvoiceRequest WithDiscountOnFirstLine(Invoice invoice, decimal discount, PaymentMethod? method = null)
    {
        var request = AsSaved(invoice);
        return request with
        {
            Items = [request.Items[0] with { Discount = discount }, .. request.Items.Skip(1)],
            DiscountType = InvoiceDiscountType.Amount,
            DiscountValue = discount,
            DiscountReason = "Staff family",
            SettlementMethod = method,
        };
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_ASuperAdminsDiscountIsRefundedAtOnce()
    {
        var invoice = GivenBill(paid: true, Consultation(price: 250m));

        var result = await _sut.UpdateAsync(invoice.Id, WithDiscountOnFirstLine(invoice, 50m, PaymentMethod.Upi), SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(200m);
        result.Value.TotalDiscount.Should().Be(50m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Paid);
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Approved);
        var line = invoice.Items.Single();
        line.Total.Should().Be(200m);
        _recordedPayments.Should().ContainSingle().Which.Should().Match<Payment>(p => p.InvoiceLineItemId == line.Id && p.Amount == -50m && p.Method == PaymentMethod.Upi);
        _recordedDiscounts.Should().ContainSingle().Which.Should().Match<InvoiceDiscountRequest>(r => r.Status == InvoiceDiscountRequestStatus.Approved && r.RefundMethod == PaymentMethod.Upi);
        await _activityLog.Received(1).LogAsync(Arg.Is<ActivityLogRequest>(r => r.Description.Contains("discount of ₹50.00 given (₹50.00 refunded by Upi)")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_OnAPaidBill_AReceptionistsDiscountWaitsForApprovalWithNoRefundYet()
    {
        var invoice = GivenBill(paid: true, Consultation(price: 250m));

        var result = await _sut.UpdateAsync(invoice.Id, WithDiscountOnFirstLine(invoice, 50m), _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(250m, "nothing comes off until it is approved");
        result.Value.DiscountStatus.Should().Be(InvoiceDiscountRequestStatus.Pending);
        _recordedPayments.Should().BeEmpty();
        _recordedDiscounts.Should().ContainSingle().Which.Should().Match<InvoiceDiscountRequest>(r => r.Status == InvoiceDiscountRequestStatus.Pending && r.RefundMethod == PaymentMethod.Cash);
    }

    [Fact]
    public async Task UpdateAsync_OnAnUnpaidBill_ASuperAdminsDiscountComesOffWhatIsOwed()
    {
        var invoice = GivenBill(paid: false, Consultation(price: 500m), Injection(150m));

        var result = await _sut.UpdateAsync(invoice.Id, WithDiscountOnFirstLine(invoice, 100m), SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(550m);
        result.Value.PaymentStatus.Should().Be(PaymentStatus.Pending);
        _recordedPayments.Should().BeEmpty();
        _recordedDiscounts.Should().ContainSingle().Which.RefundMethod.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_DiscountsALabTestAddedInTheSameEdit()
    {
        var invoice = GivenBill(paid: false, Consultation(price: 500m));
        var request = AsSaved(invoice);
        request = request with
        {
            Items = [.. request.Items, NewLabRow(Guid.NewGuid(), 300m) with { Discount = 30m }],
            DiscountType = InvoiceDiscountType.Amount,
            DiscountValue = 30m,
            DiscountReason = "Staff family",
        };

        var result = await _sut.UpdateAsync(invoice.Id, request, SuperAdmin, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.NetAmount.Should().Be(770m);
        invoice.Items.Single(i => i.BillingType == BillingType.Laboratory).Discount.Should().Be(30m);
    }

    [Fact]
    public async Task UpdateAsync_RefusesADiscountWhenDiscountsAreSwitchedOff()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(BillingApprovalSettings.Default with { DiscountsDisabled = true });
        var invoice = GivenBill(paid: true, Consultation(price: 250m));

        var result = await _sut.UpdateAsync(invoice.Id, WithDiscountOnFirstLine(invoice, 50m), SuperAdmin, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountsDisabled);
        _recordedPayments.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_RefusesADiscountAboveTheLinesCharge()
    {
        var invoice = GivenBill(paid: true, Consultation(price: 250m));

        var result = await _sut.UpdateAsync(invoice.Id, WithDiscountOnFirstLine(invoice, 300m), SuperAdmin, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.DiscountNotEligible);
    }

    // ADR-264: editing a bill doesn't make the editor its "Billed by", whether or not anything changed.
    [Theory]
    [InlineData(700)]
    [InlineData(500)]
    public async Task UpdateAsync_BySomeoneElse_StillNamesWhoMadeTheBill(int price)
    {
        var makerId = Guid.NewGuid();
        _userNames.GetNamesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(makerId)), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, string> { [makerId] = "Ponmalar Sudalai" });
        var invoice = Invoice.Create("INV-2026-58", _patientId, _visitId, "Kavin Murugesan", "41012", [Consultation()], makerId, VisitType.OP);
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        var request = AsSaved(invoice);
        request = request with { Items = [request.Items[0] with { UnitPrice = price }] };

        var result = await _sut.UpdateAsync(invoice.Id, request, _receptionist, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.NetAmount.Should().Be(price);
        result.Value.BilledByName.Should().Be("Ponmalar Sudalai");
    }
}
