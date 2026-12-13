using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

public class InvoiceRevertServiceTests
{
    private readonly IInvoiceRepository _invoiceRepository = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceRevertRequestRepository _repository = Substitute.For<IInvoiceRevertRequestRepository>();
    private readonly IPatientVisitService _patientVisitService = Substitute.For<IPatientVisitService>();
    private readonly FakeClock _clock = new();
    private readonly IBillingSettingsService _billingSettings = Substitute.For<IBillingSettingsService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly ILabOrderService _labOrderService = Substitute.For<ILabOrderService>();
    private readonly InvoiceRevertService _sut;
    private readonly Guid _actorId = Guid.NewGuid();

    public InvoiceRevertServiceTests()
    {
        _sut = new InvoiceRevertService(_invoiceRepository, _repository, _patientVisitService, _activityLog, _billingSettings, _clock, _labOrderService, NullLogger<InvoiceRevertService>.Instance);
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(BillingApprovalSettings.Default);
        _repository.GetByInvoiceIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private static InvoiceLineItemSpec Spec(BillingType billingType = BillingType.Consultation, decimal unitPrice = 250m) =>
        new(billingType, null, null, null, null, 1, unitPrice, 0m, false, null);

    /// <summary>A paid OP consultation bill on a registered OP visit — the common case.</summary>
    private Invoice GivenInvoice(VisitType visitType = VisitType.OP, bool paid = true, params InvoiceLineItemSpec[] items)
    {
        var patientId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var invoice = Invoice.Create("INV-2026-000100", patientId, visitId, "Aravind Nadar", "NH20260001", items.Length > 0 ? items : [Spec()], createdBy: null);
        if (paid)
        {
            foreach (var item in invoice.Items.ToList())
            {
                invoice.MarkItemPaid(item.Id, null);
            }
        }

        _invoiceRepository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        _patientVisitService.GetByIdAsync(patientId, visitId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = visitId, PatientId = patientId, VisitType = visitType }));
        return invoice;
    }

    private InvoiceRevertRequest GivenPendingRequest(Invoice invoice, string reason = "Patient left before consultation")
    {
        var request = InvoiceRevertRequest.Create(invoice, reason, "reception1", Guid.NewGuid());
        _repository.GetByIdAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);
        return request;
    }

    [Fact]
    public async Task CreateAsync_OnAPaidOpBill_RaisesAPendingRequestWithTheReasonAndPaidAmount()
    {
        var invoice = GivenInvoice();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "  Billed the wrong consultant  " }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Pending);
        result.Value.Reason.Should().Be("Billed the wrong consultant");
        result.Value.PaidAmount.Should().Be(250m);
        result.Value.RequestedBy.Should().Be(_actorId);
        result.Value.RequestedByName.Should().Be("reception1");
        await _repository.Received(1).AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        invoice.IsVoided.Should().BeFalse("the bill only changes once a Super Admin approves");
    }

    [Fact]
    public async Task CreateAsync_WhenRevertApprovalIsOff_RevertsTheBillAtOnceRecordedAgainstTheRequester()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { RevertsNeedApproval = false });
        var invoice = GivenInvoice();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Billed the wrong consultant" }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Approved);
        result.Value.DecidedBy.Should().Be(_actorId);
        result.Value.DecidedByName.Should().Be("reception1");
        result.Value.DecisionNotes.Should().Contain("switched off");
        result.Value.PaidAmount.Should().Be(250m);
        invoice.IsVoided.Should().BeTrue();
        invoice.IsReverted.Should().BeTrue();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenRevertApprovalIsOff_StillOnlyRevertsEligibleBills()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { RevertsNeedApproval = false });
        var invoice = GivenInvoice(VisitType.IP);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong patient" }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_OnABillWithNoRegisteredVisit_IsTreatedAsAnOpBill()
    {
        var patientId = Guid.NewGuid();
        var invoice = Invoice.Create("INV-2026-000101", patientId, patientId, "Test Patient", "NH1", [Spec()], createdBy: null);
        _invoiceRepository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Duplicate bill" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _patientVisitService.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OnAnEmergencyVisitsBill_IsEligible_LikeAnOpBill()
    {
        // ADR-146: OP Accounts covers OP and Emergency bills, so a casualty bill can be reverted.
        var invoice = GivenInvoice(VisitType.Emergency);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong bill" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _repository.Received().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(VisitType.IP)]
    [InlineData(VisitType.DayCare)]
    [InlineData(VisitType.Observation)]
    public async Task CreateAsync_OnAnInpatientSideVisitsBill_IsNotEligible(VisitType visitType)
    {
        var invoice = GivenInvoice(visitType);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong bill" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        await _repository.DidNotReceive().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(BillingType.Pharmacy)]
    [InlineData(BillingType.InpatientCharge)]
    public async Task CreateAsync_OnABillWithPharmacyOrInpatientLines_IsNotEligible(BillingType billingType)
    {
        var invoice = GivenInvoice(VisitType.OP, true, Spec(), Spec(billingType, 400m));

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong bill" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
    }

    [Fact]
    public async Task CreateAsync_WhenARequestIsAlreadyPending_ReturnsAlreadyPending()
    {
        var invoice = GivenInvoice();
        var pending = InvoiceRevertRequest.Create(invoice, "First request", "reception1", null);
        _repository.GetByInvoiceIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([pending]);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Second request" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertAlreadyPending);
    }

    [Fact]
    public async Task CreateAsync_OnAnAlreadyVoidedBill_IsNotEligible()
    {
        var invoice = GivenInvoice(paid: false);
        invoice.Void("Entered twice", null);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong bill" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
    }

    [Fact]
    public async Task GetForInvoiceAsync_OnABillOnHoldForADiscount_SaysToWaitForTheDecision()
    {
        var invoice = GivenInvoice(paid: false);
        invoice.MarkDiscountPending(null);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);
        var create = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Patient left" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeFalse();
        result.Value.IneligibleReason.Should().Contain("discount is still waiting");
        create.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        await _repository.DidNotReceive().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OnceTheBillsDiscountIsDecided_IsEligibleAgain()
    {
        var invoice = GivenInvoice(paid: false);
        invoice.MarkDiscountPending(null);
        invoice.MarkDiscountDecided(InvoiceDiscountRequestStatus.Rejected, null);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Patient left" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task GetForInvoiceAsync_ReportsWhetherARevertCanBeRequested()
    {
        var invoice = GivenInvoice();
        var rejected = InvoiceRevertRequest.Create(invoice, "First try", "reception1", null);
        rejected.Reject(Guid.NewGuid(), "superadmin", "Consultation was given");
        _repository.GetByInvoiceIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns([rejected]);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeTrue("a rejected request doesn't block a new one");
        result.Value.Requests.Should().ContainSingle().Which.DecisionNotes.Should().Be("Consultation was given");
    }

    [Fact]
    public async Task ApproveAsync_RevertsThePaidBillAndRecordsTheApprover()
    {
        var invoice = GivenInvoice();
        var request = GivenPendingRequest(invoice);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest { Notes = "Refund in cash" }, _actorId, "superadmin", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Approved);
        result.Value.DecidedBy.Should().Be(_actorId);
        result.Value.DecidedByName.Should().Be("superadmin");
        result.Value.DecisionNotes.Should().Be("Refund in cash");
        invoice.IsVoided.Should().BeTrue();
        invoice.IsReverted.Should().BeTrue();
        invoice.VoidReason.Should().Be("Patient left before consultation");
        invoice.VoidedBy.Should().Be(_actorId);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ApproveAsync_OnADecidedRequest_ReturnsNotPendingAndLeavesTheBillAlone()
    {
        var invoice = GivenInvoice();
        var request = GivenPendingRequest(invoice);
        request.Reject(null, "superadmin", "No");

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertRequestNotPending);
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task ApproveAsync_WhenTheBillWasVoidedMeanwhile_ReturnsAlreadyVoided()
    {
        var invoice = GivenInvoice(paid: false);
        var request = GivenPendingRequest(invoice);
        invoice.Void("Voided at the counter", null);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.AlreadyVoided);
        request.Status.Should().Be(InvoiceRevertRequestStatus.Pending);
    }

    [Fact]
    public async Task ApproveAsync_WhenADiscountWasRequestedMeanwhile_AsksForTheDiscountToBeDecidedFirst()
    {
        var invoice = GivenInvoice(paid: false);
        var request = GivenPendingRequest(invoice);
        invoice.MarkDiscountPending(null);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        request.Status.Should().Be(InvoiceRevertRequestStatus.Pending);
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task ApproveAsync_WithAnUnknownId_ReturnsNotFound()
    {
        var result = await _sut.ApproveAsync(Guid.NewGuid(), new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertRequestNotFound);
    }

    [Fact]
    public async Task RejectAsync_RecordsTheReasonAndLeavesTheBillUnchanged()
    {
        var invoice = GivenInvoice();
        var request = GivenPendingRequest(invoice);

        var result = await _sut.RejectAsync(request.Id, new RejectInvoiceRevertRequest { Notes = "Consultation was given" }, _actorId, "superadmin", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Rejected);
        result.Value.DecisionNotes.Should().Be("Consultation was given");
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task GetPagedAsync_ClampsThePageSize()
    {
        _repository.GetPagedAsync(Arg.Any<InvoiceRevertRequestListQuery>(), Arg.Any<CancellationToken>()).Returns(([], 0));

        await _sut.GetPagedAsync(new InvoiceRevertRequestListQuery { Page = 0, PageSize = 1000 }, CancellationToken.None);

        await _repository.Received(1).GetPagedAsync(Arg.Is<InvoiceRevertRequestListQuery>(q => q.Page == 1 && q.PageSize == 100), Arg.Any<CancellationToken>());
    }

    /// <summary>A paid OP bill for a consultation and a scan the scan room has completed (ADR-211).</summary>
    private Invoice GivenBillWithCompletedScan()
    {
        var invoice = GivenInvoice(items: [Spec(), Spec(BillingType.Radiology, 1200m)]);
        invoice.Items.Single(i => i.BillingType == BillingType.Radiology).CompleteScan(_clock.UtcNow.UtcDateTime, null);
        return invoice;
    }

    [Fact]
    public async Task GetForInvoiceAsync_WhenAScanOnTheBillIsCompleted_StopsAReceptionistAndAsksForThePopup()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeFalse();
        result.Value.LockedByCompletedScan.Should().BeTrue();
        result.Value.IneligibleReason.Should().Contain("already completed the scan").And.Contain("Only an Admin or a Super Admin can cancel it");
    }

    [Fact]
    public async Task GetForInvoiceAsync_WhenAScanOnTheBillIsCompleted_StillLetsASuperAdminCancel()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);

        result.Value!.CanRequest.Should().BeTrue();
        result.Value.LockedByCompletedScan.Should().BeFalse();
    }

    [Fact]
    public async Task GetForInvoiceAsync_OnAnOlderBillWithACompletedScan_GivesTheOlderReasonWithoutThePopup()
    {
        var invoice = GivenBillWithCompletedScan();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeFalse();
        result.Value.LockedByCompletedScan.Should().BeFalse("the existing rules come first and keep their behaviour");
        result.Value.IneligibleReason.Should().Contain("on the day the bill was made");
    }

    [Fact]
    public async Task GetForInvoiceAsync_WithNoCompletedScan_DoesNotAskForThePopup()
    {
        var invoice = GivenInvoice(items: [Spec(), Spec(BillingType.Radiology, 1200m)]);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeTrue();
        result.Value.LockedByCompletedScan.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WhenAScanOnTheBillIsCompleted_RefusesAReceptionist()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong consultant" }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        result.Error.Should().Contain("already completed the scan");
        await _repository.DidNotReceive().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenAScanIsCompletedAndApprovalIsOff_DoesNotCancelTheBillForAReceptionist()
    {
        _billingSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(new BillingApprovalSettings { RevertsNeedApproval = false });
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong consultant" }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WhenAScanOnTheBillIsCompleted_LetsAnAdminOrSuperAdminCancelIt()
    {
        var invoice = GivenBillWithCompletedScan();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Billed to the wrong patient" }, _actorId, "superadmin", isAdminOrSuperAdmin: true, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Approved, "an Admin's or Super Admin's own cancellation applies at once (ADR-228)");
        invoice.IsReverted.Should().BeTrue();
    }

    /// <summary>ADR-250: a paid OP bill for a consultation and a lab test whose results the lab has saved.</summary>
    private Invoice GivenBillWithCompletedLabTest()
    {
        var invoice = GivenInvoice(items: [Spec(), Spec(BillingType.Laboratory, 300m)]);
        _labOrderService.GetTestsCompletedAtAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(_clock.UtcNow.UtcDateTime);
        return invoice;
    }

    [Fact]
    public async Task GetForInvoiceAsync_WhenTheLabHasCompletedATest_StopsAReceptionistAndAsksForThePopup()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeFalse();
        result.Value.LockedByCompletedLab.Should().BeTrue();
        result.Value.IneligibleReason.Should().Contain("already completed the lab tests").And.Contain("Only an Admin or a Super Admin can cancel it");
    }

    [Fact]
    public async Task GetForInvoiceAsync_WhenTheLabHasCompletedATest_StillLetsAnAdminOrSuperAdminCancel()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);

        result.Value!.CanRequest.Should().BeTrue();
        result.Value.LockedByCompletedLab.Should().BeFalse();
    }

    [Fact]
    public async Task GetForInvoiceAsync_WhenNoLabTestIsCompleted_DoesNotAskForThePopup()
    {
        var invoice = GivenInvoice(items: [Spec(), Spec(BillingType.Laboratory, 300m)]);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().BeTrue();
        result.Value.LockedByCompletedLab.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WhenTheLabHasCompletedATest_RefusesAReceptionist()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong test billed" }, _actorId, "reception1", isAdminOrSuperAdmin: false, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        result.Error.Should().Contain("already completed the lab tests");
        await _repository.DidNotReceive().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_WhenTheLabHasCompletedATest_LetsAnAdminOrSuperAdminCancelIt()
    {
        var invoice = GivenBillWithCompletedLabTest();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Billed to the wrong patient" }, _actorId, "admin", isAdminOrSuperAdmin: true, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.IsReverted.Should().BeTrue();
    }

    // ADR-228: an Admin or a Super Admin cancels the bill themselves — no request waits in the
    // queue, even with cancellation approval switched on.
    [Fact]
    public async Task CreateAsync_ByAnAdminOrSuperAdmin_CancelsTheBillAtOnceRecordedAgainstThem()
    {
        var invoice = GivenInvoice();

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong consultant billed" }, _actorId, "lakshmanan", isAdminOrSuperAdmin: true, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        result.Value!.Status.Should().Be(InvoiceRevertRequestStatus.Approved);
        result.Value.DecidedBy.Should().Be(_actorId);
        result.Value.DecidedByName.Should().Be("lakshmanan");
        result.Value.DecisionNotes.Should().Be(InvoiceRevertService.CancelledByAdminNote);
        result.Value.PaidAmount.Should().Be(250m);
        invoice.IsVoided.Should().BeTrue();
        invoice.IsReverted.Should().BeTrue();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OnABillFromAnEarlierDay_LetsAnAdminOrSuperAdminCancelIt()
    {
        var invoice = GivenInvoice();
        var billDay = HospitalDate(invoice.CreatedAt).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Duplicate bill" }, _actorId, "superadmin", isAdminOrSuperAdmin: true, CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Error);
        invoice.IsReverted.Should().BeTrue();
        await _activityLog.Received(1).LogAsync(
            Arg.Is<ActivityLogRequest>(r => r.Description.Contains($"(bill of {billDay})") && r.Description.Contains("directly")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetForInvoiceAsync_OnABillFromAnEarlierDay_LetsAnAdminOrSuperAdminCancelWithoutApproval()
    {
        var invoice = GivenInvoice();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        var admin = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: true, CancellationToken.None);
        var receptionist = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        admin.Value!.CanRequest.Should().BeTrue(admin.Value.IneligibleReason);
        admin.Value.CancelsWithoutApproval.Should().BeTrue();
        receptionist.Value!.CanRequest.Should().BeFalse();
        receptionist.Value.CancelsWithoutApproval.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_ByAnAdminOrSuperAdmin_StillOnlyCancelsOpBills()
    {
        var invoice = GivenInvoice(VisitType.IP);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong patient" }, _actorId, "superadmin", isAdminOrSuperAdmin: true, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        invoice.IsVoided.Should().BeFalse();
    }

    [Fact]
    public async Task ApproveAsync_AfterTheScanWasCompleted_StillCancelsTheBill()
    {
        var invoice = GivenBillWithCompletedScan();
        var request = GivenPendingRequest(invoice);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest { Notes = "Wrong patient" }, _actorId, "superadmin", CancellationToken.None);

        result.IsSuccess.Should().BeTrue("approving is Super Admin only, and a Super Admin is exempt (ADR-212)");
        invoice.IsReverted.Should().BeTrue();
    }

    /// <summary>"Now" for the service — starts at the real time, so an invoice created in a test
    /// counts as made today unless the test moves the clock.</summary>
    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private static DateOnly HospitalDate(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), MonthlySeries.HospitalTimeZone));

    /// <summary>The UTC instant the hospital-local day after <paramref name="utc"/>'s begins.</summary>
    private static DateTimeOffset NextHospitalMidnightUtc(DateTime utc)
    {
        var nextDay = HospitalDate(utc).AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(nextDay, MonthlySeries.HospitalTimeZone), TimeSpan.Zero);
    }

    [Fact]
    public async Task CreateAsync_OnABillFromAnEarlierDay_IsNotEligible()
    {
        var invoice = GivenInvoice();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        var result = await _sut.CreateAsync(invoice.Id, new CreateInvoiceRevertRequest { Reason = "Wrong consultant" }, _actorId, null, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingErrorCodes.RevertNotEligible);
        result.Error.Should().Contain("on the day the bill was made").And.MatchRegex(@"from \d{2}/\d{2}/\d{4}\.$");
        await _repository.DidNotReceive().AddAsync(Arg.Any<InvoiceRevertRequest>(), Arg.Any<CancellationToken>());
    }

    // "Today" is the hospital's (IST) calendar day, not UTC's: a minute before IST midnight is
    // still the bill's day, a minute after isn't — even though both can be the same UTC date.
    [Theory]
    [InlineData(-1, true)]
    [InlineData(1, false)]
    public async Task GetForInvoiceAsync_JudgesTodayInHospitalTime(int minutesFromNextMidnight, bool canRequest)
    {
        var invoice = GivenInvoice();
        _clock.UtcNow = NextHospitalMidnightUtc(invoice.CreatedAt).AddMinutes(minutesFromNextMidnight);

        var result = await _sut.GetForInvoiceAsync(invoice.Id, isAdminOrSuperAdmin: false, CancellationToken.None);

        result.Value!.CanRequest.Should().Be(canRequest);
    }

    [Fact]
    public async Task ApproveAsync_OnARequestRaisedOnAnEarlierDay_StillReverts()
    {
        var invoice = GivenInvoice();
        var request = GivenPendingRequest(invoice);
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        invoice.IsReverted.Should().BeTrue();
    }

    [Fact]
    public async Task GetReasonSuggestionsAsync_ListsTheHospitalsRevertReasonsMostUsedFirst()
    {
        _repository.GetRecentReasonsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
            ["Wrong consultant billed", "Duplicate bill", "wrong consultant  billed", "Patient changed doctor", "Duplicate bill", "Wrong consultant billed"]);

        var result = await _sut.GetReasonSuggestionsAsync(20, CancellationToken.None);

        result.Select(r => (r.Reason, r.TimesUsed)).Should().Equal(("Wrong consultant billed", 3), ("Duplicate bill", 2));
    }

    // ADR-118: the refund shown on approval is what the bill has collected by then, not what it
    // had when the revert was asked for.
    [Fact]
    public async Task ApproveAsync_AfterAPaymentLandedAlongsideTheRequest_ShowsTheRefundForWhatWasCollected()
    {
        var invoice = GivenInvoice(paid: false);
        var request = GivenPendingRequest(invoice);
        request.PaidAmount.Should().Be(0m);
        invoice.MarkItemPaid(invoice.Items.Single().Id, null);

        var result = await _sut.ApproveAsync(request.Id, new ApproveInvoiceRevertRequest(), _actorId, "superadmin", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.PaidAmount.Should().Be(250m);
        invoice.IsReverted.Should().BeTrue();
    }

    // ── Cancelled Bills report (ADR-188) ────────────────────────────────────────────────

    private static readonly DateTimeOffset ReportFrom = new(2026, 12, 4, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ReportTo = ReportFrom.AddDays(1);

    /// <summary>An approved cancellation of a paid OP bill whose lines go to the given consultants.</summary>
    private static (InvoiceRevertRequest Request, Invoice Invoice) ApprovedCancellation(string? approvalNote = null, params string?[] consultantIds)
    {
        InvoiceLineItemSpec[] lines = consultantIds.Length == 0
            ? [Spec()]
            : consultantIds.Select(id => new InvoiceLineItemSpec(BillingType.Consultation, null, id, null, null, 1, 300m, 0m, false, null)).ToArray();
        var invoice = Invoice.Create("INV-2026-000200", Guid.NewGuid(), Guid.NewGuid(), "Selvi Murugan", "41023", lines, createdBy: null);
        foreach (var item in invoice.Items.ToList())
        {
            invoice.MarkItemPaid(item.Id, null);
        }

        var request = InvoiceRevertRequest.Create(invoice, "Patient went home without seeing the doctor", "reception1", Guid.NewGuid());
        request.Approve(invoice, Guid.NewGuid(), "superadmin", approvalNote);
        invoice.Revert(request.Reason, null);
        return (request, invoice);
    }

    private void GivenApproved(params (InvoiceRevertRequest Request, Invoice? Invoice)[] rows)
        => _repository.GetApprovedBetweenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(rows);

    [Fact]
    public async Task GetCancelledBillsAsync_ReturnsEachApprovedCancellationWithItsBillsDetails()
    {
        var consultantA = Guid.NewGuid().ToString();
        var consultantB = Guid.NewGuid().ToString();
        var (request, invoice) = ApprovedCancellation("Confirmed with the patient", consultantA, consultantB, consultantA);
        GivenApproved((request, invoice));

        var result = await _sut.GetCancelledBillsAsync(new CancelledBillListQuery { From = ReportFrom, To = ReportTo }, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var bill = result.Value!.Should().ContainSingle().Subject;
        bill.RevertRequestId.Should().Be(request.Id);
        bill.InvoiceId.Should().Be(invoice.Id);
        bill.InvoiceNumber.Should().Be("INV-2026-000200");
        bill.BilledAt.Should().Be(invoice.CreatedAt);
        bill.PatientName.Should().Be("Selvi Murugan");
        bill.PatientUhid.Should().Be("41023");
        bill.NetAmount.Should().Be(900m);
        bill.RefundedAmount.Should().Be(900m, "every line had been paid");
        bill.Reason.Should().Be("Patient went home without seeing the doctor");
        bill.RequestedByName.Should().Be("reception1");
        bill.CancelledByName.Should().Be("superadmin");
        bill.CancelledAt.Should().Be(request.DecidedAt!.Value);
        bill.DecisionNotes.Should().Be("Confirmed with the patient");
        bill.AutoApproved.Should().BeFalse();
        bill.ConsultantIds.Should().Equal(consultantA, consultantB);
        bill.BillingTypes.Should().Equal(BillingType.Consultation);
        await _repository.Received(1).GetApprovedBetweenAsync(ReportFrom.UtcDateTime, ReportTo.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCancelledBillsAsync_FlagsABillCancelledWhileApprovalWasSwitchedOff()
    {
        GivenApproved(ApprovedCancellation(InvoiceRevertService.AutoApprovedNote));

        var result = await _sut.GetCancelledBillsAsync(new CancelledBillListQuery { From = ReportFrom, To = ReportTo }, null, CancellationToken.None);

        result.Value!.Single().AutoApproved.Should().BeTrue();
    }

    [Fact]
    public async Task GetCancelledBillsAsync_ForAConsultantsOwnLogin_KeepsOnlyBillsBilledToThem()
    {
        var mine = Guid.NewGuid();
        var someoneElse = Guid.NewGuid().ToString();
        var myBill = ApprovedCancellation(null, mine.ToString().ToUpperInvariant());
        GivenApproved(myBill, ApprovedCancellation(null, someoneElse), ApprovedCancellation());

        var result = await _sut.GetCancelledBillsAsync(new CancelledBillListQuery { From = ReportFrom, To = ReportTo }, mine, CancellationToken.None);

        result.Value!.Should().ContainSingle().Which.RevertRequestId.Should().Be(myBill.Request.Id);
    }

    [Fact]
    public async Task GetCancelledBillsAsync_WhenTheBillIsGone_StillListsTheCancellationFromItsSnapshot()
    {
        var (request, _) = ApprovedCancellation();
        GivenApproved((request, null));

        var result = await _sut.GetCancelledBillsAsync(new CancelledBillListQuery { From = ReportFrom, To = ReportTo }, null, CancellationToken.None);

        var bill = result.Value!.Should().ContainSingle().Subject;
        bill.BilledAt.Should().BeNull();
        bill.InvoiceNumber.Should().Be("INV-2026-000200");
        bill.ConsultantIds.Should().BeEmpty();
        bill.BillingTypes.Should().BeEmpty();
    }

    public static TheoryData<DateTimeOffset?, DateTimeOffset?> InvalidReportRanges => new()
    {
        { null, ReportTo },
        { ReportFrom, null },
        { ReportFrom, ReportFrom },
        { ReportTo, ReportFrom },
        { ReportFrom, ReportFrom.AddDays(367) },
    };

    [Theory]
    [MemberData(nameof(InvalidReportRanges))]
    public async Task GetCancelledBillsAsync_RejectsAMissingBackwardsOrOverAYearRange(DateTimeOffset? from, DateTimeOffset? to)
    {
        var result = await _sut.GetCancelledBillsAsync(new CancelledBillListQuery { From = from, To = to }, null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingErrorCodes.InvalidDateRange);
        await _repository.DidNotReceive().GetApprovedBetweenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }
}
