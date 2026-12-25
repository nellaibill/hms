using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Identity.Contracts;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-210: the Radiology page lists billed scans, by category, consultant and search.</summary>
public class InvoiceServiceRadiologyListTests
{
    private readonly IInvoiceRepository _repository = Substitute.For<IInvoiceRepository>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IDiagnosticServiceService _diagnosticServiceService = Substitute.For<IDiagnosticServiceService>();
    private readonly IDiagnosticPackageService _diagnosticPackageService = Substitute.For<IDiagnosticPackageService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly IDepartmentService _departmentService = Substitute.For<IDepartmentService>();
    private readonly InvoiceService _sut;

    private static readonly Guid UltrasoundId = Guid.NewGuid();
    private static readonly Guid XrayId = Guid.NewGuid();
    private static readonly DiagnosticServiceResponse UsgAbdomen = Scan("USG Abdomen & Pelvis", UltrasoundId);
    private static readonly DiagnosticServiceResponse UsgThyroid = Scan("USG Thyroid", UltrasoundId);
    private static readonly DiagnosticServiceResponse XrayKnee = Scan("X-Ray Knee", XrayId);

    private RadiologyLineFilter? _filter;
    private readonly FakeClock _clock = new() { UtcNow = new DateTimeOffset(2026, 12, 7, 5, 15, 0, TimeSpan.Zero) };

    public InvoiceServiceRadiologyListTests()
    {
        _sut = new InvoiceService(
            _repository,
            Substitute.For<IPaymentRepository>(),
            Substitute.For<IInvoiceDiscountRequestRepository>(),
            Substitute.For<IInvoiceRevertRequestRepository>(),
            Substitute.For<IInvoiceNumberGenerator>(),
            _patientService,
            Substitute.For<IPatientVisitService>(),
            Substitute.For<ILabOrderService>(),
            Substitute.For<IDiagnosticTestService>(),
            _diagnosticServiceService,
            _diagnosticPackageService,
            _consultantService,
            _departmentService,
            Substitute.For<IConsultationTypeService>(),
            Substitute.For<IActivityLogService>(),
            Substitute.For<IBillingSettingsService>(),
            Substitute.For<IUserNameLookup>(),
            Substitute.For<ILogger<InvoiceService>>(),
            _clock);

        _diagnosticServiceService.GetPagedAsync(Arg.Any<DiagnosticServiceListQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<DiagnosticServiceResponse>([UsgAbdomen, UsgThyroid, XrayKnee], 1, 100, 3));
        ReturnRows();
    }

    private static DiagnosticServiceResponse Scan(string name, Guid categoryId) =>
        new() { Id = Guid.NewGuid(), Name = name, CategoryId = categoryId, ServiceType = DiagnosticTestServiceType.Radiology };

    private static RadiologyLineItemRow Row(
        Guid patientId,
        string? serviceId,
        string? consultantId = null,
        PaymentStatus paymentStatus = PaymentStatus.Pending,
        bool isVoided = false,
        InvoiceDiscountRequestStatus? discountStatus = null,
        string? customServiceName = null,
        Guid? packageId = null,
        string? rateOptionName = null,
        bool isBedside = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "OP/2026/12", patientId, "Vanitha Selvakumar", "P-2026-41032", serviceId, packageId, customServiceName,
            rateOptionName, isBedside, consultantId, null, new DateTime(2026, 12, 7, 4, 30, 0, DateTimeKind.Utc), paymentStatus, isVoided, discountStatus);

    private void ReturnRows(params RadiologyLineItemRow[] rows) =>
        _repository.GetRadiologyLineItemsPagedAsync(Arg.Do<RadiologyLineFilter>(f => _filter = f), Arg.Any<CancellationToken>())
            .Returns((rows, rows.Length));

    [Fact]
    public async Task GetRadiologyLineItemsAsync_ForACategory_AsksForThatCategorysScansOnly()
    {
        await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery { CategoryId = UltrasoundId }, CancellationToken.None);

        _filter!.CategoryServiceIds.Should().BeEquivalentTo([UsgAbdomen.Id.ToString(), UsgThyroid.Id.ToString()]);
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_ForACategoryWithNoScans_AsksForNoScansRatherThanEvery()
    {
        await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery { CategoryId = Guid.NewGuid() }, CancellationToken.None);

        _filter!.CategoryServiceIds.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_WithNoCategory_ListsEveryScan()
    {
        await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery { ConsultantId = " dr-1 " }, CancellationToken.None);

        _filter!.CategoryServiceIds.Should().BeNull();
        _filter.ConsultantId.Should().Be("dr-1");
        _filter.SearchTerm.Should().BeNull();
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_SearchByScanName_MatchesTheScansHoldingIt()
    {
        await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery { Search = " usg " }, CancellationToken.None);

        _filter!.SearchTerm.Should().Be("usg");
        _filter.SearchServiceIds.Should().BeEquivalentTo([UsgAbdomen.Id.ToString(), UsgThyroid.Id.ToString()]);
        _filter.SearchPatientIds.Should().BeEmpty();
        await _patientService.DidNotReceiveWithAnyArgs().GetPagedAsync(default!, default);
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_SearchByPhone_MatchesThePatientsWithThatNumber()
    {
        var patientId = Guid.NewGuid();
        _patientService.GetPagedAsync(Arg.Is<PatientListQuery>(q => q.Phone == "9443215631"), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<PatientResponse>([new PatientResponse { Id = patientId }], 1, 100, 1));

        await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery { Search = "94432 15631" }, CancellationToken.None);

        _filter!.SearchPatientIds.Should().Equal(patientId);
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_FillsThePatientScanAndConsultant()
    {
        var patientId = Guid.NewGuid();
        var visitId = Guid.NewGuid();
        var consultantId = Guid.NewGuid();
        _patientService.GetByIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(Result<PatientResponse>.Success(new PatientResponse
        {
            Id = patientId,
            Title = Title.Mrs,
            FirstName = "Vanitha",
            LastName = "Selvakumar",
            Age = 52,
            Gender = Gender.Female,
            PrimaryPhone = "9443215631",
        }));
        _consultantService.GetByIdAsync(consultantId, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = consultantId, Name = "Dr. M. Lakshmanan" }));
        ReturnRows(
            Row(patientId, UsgAbdomen.Id.ToString(), consultantId.ToString(), PaymentStatus.Paid) with { VisitId = visitId },
            Row(patientId, UsgThyroid.Id.ToString(), consultantId.ToString()));

        var result = await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery(), CancellationToken.None);

        result.TotalCount.Should().Be(2);
        var first = result.Items[0];
        first.PatientTitle.Should().Be(Title.Mrs);
        first.PatientFirstName.Should().Be("Vanitha");
        first.PatientAge.Should().Be(52);
        first.PatientGender.Should().Be(Gender.Female);
        first.PatientPhone.Should().Be("9443215631");
        first.ServiceName.Should().Be("USG Abdomen & Pelvis");
        first.CategoryId.Should().Be(UltrasoundId);
        first.ConsultantName.Should().Be("Dr. M. Lakshmanan");
        first.BillingStatus.Should().Be(RadiologyBillingStatus.Paid);
        first.VisitId.Should().Be(visitId);
        result.Items[1].BillingStatus.Should().Be(RadiologyBillingStatus.NotPaid);
        // One patient, one consultant on the page: read once for the page, not once a line (the
        // consultant twice — for their name, and for the department their lines fall back to).
        await _patientService.Received(1).GetByIdAsync(patientId, Arg.Any<CancellationToken>());
        await _consultantService.Received(2).GetByIdAsync(consultantId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetRadiologyLineItemsAsync_WhenThePatientCantBeRead_KeepsTheNameOnTheBill()
    {
        var patientId = Guid.NewGuid();
        _patientService.GetByIdAsync(patientId, Arg.Any<CancellationToken>()).Returns(Result<PatientResponse>.Failure("PATIENTS.NOT_FOUND", "Not found"));
        ReturnRows(Row(patientId, XrayKnee.Id.ToString()));

        var result = await _sut.GetRadiologyLineItemsAsync(new RadiologyListQuery(), CancellationToken.None);

        result.Items.Single().PatientName.Should().Be("Vanitha Selvakumar");
        result.Items.Single().PatientFirstName.Should().BeNull();
        result.Items.Single().PatientAge.Should().BeNull();
    }

    [Theory]
    [InlineData(PaymentStatus.Pending, false, null, RadiologyBillingStatus.NotPaid)]
    [InlineData(PaymentStatus.Paid, false, null, RadiologyBillingStatus.Paid)]
    [InlineData(PaymentStatus.Pending, false, InvoiceDiscountRequestStatus.Pending, RadiologyBillingStatus.OnHold)]
    [InlineData(PaymentStatus.Pending, false, InvoiceDiscountRequestStatus.Rejected, RadiologyBillingStatus.NotPaid)]
    [InlineData(PaymentStatus.Paid, false, InvoiceDiscountRequestStatus.Pending, RadiologyBillingStatus.Paid)]
    [InlineData(PaymentStatus.Paid, true, null, RadiologyBillingStatus.Cancelled)]
    [InlineData(PaymentStatus.Pending, true, InvoiceDiscountRequestStatus.Pending, RadiologyBillingStatus.Cancelled)]
    public void RadiologyBillingStatusOf_SaysWhereTheScansBillStands(PaymentStatus paymentStatus, bool isVoided, InvoiceDiscountRequestStatus? discountStatus, RadiologyBillingStatus expected)
    {
        InvoiceService.RadiologyBillingStatusOf(paymentStatus, isVoided, discountStatus).Should().Be(expected);
    }

    [Fact]
    public void RadiologyScanLabel_NamesTheScanAsTheBillDoes()
    {
        var patientId = Guid.NewGuid();

        InvoiceService.RadiologyScanLabel(Row(patientId, XrayKnee.Id.ToString()), "X-Ray Knee", null).Should().Be("X-Ray Knee");
        InvoiceService.RadiologyScanLabel(Row(patientId, XrayKnee.Id.ToString(), rateOptionName: "AP and LAT", isBedside: true), "X-Ray Knee", null)
            .Should().Be("X-Ray Knee (AP and LAT, bedside)");
        InvoiceService.RadiologyScanLabel(Row(patientId, null, customServiceName: "Doppler Neck"), null, null).Should().Be("Others - Doppler Neck");
        InvoiceService.RadiologyScanLabel(Row(patientId, null, packageId: Guid.NewGuid()), null, "Antenatal Scan Package").Should().Be("Antenatal Scan Package");
    }

    [Theory]
    [InlineData("9443215631", "9443215631")]
    [InlineData("94432 15631", "9443215631")]
    [InlineData("+91 94432-15631", "919443215631")]
    [InlineData("215631", "215631")]
    [InlineData("41032", null)]
    [InlineData("P-2026-41032", null)]
    [InlineData("Vanitha", null)]
    public void PhoneDigits_ReadsOnlyAPhoneNumberAsOne(string term, string? expected)
    {
        InvoiceService.PhoneDigits(term).Should().Be(expected);
    }

    // ADR-211: Complete scan — a paid scan, once, as its label is printed.

    private Invoice GivenScanBill(bool paid = true, BillingType billingType = BillingType.Radiology)
    {
        var invoice = Invoice.Create("INV-2026-134", Guid.NewGuid(), Guid.NewGuid(), "Maha Dharshini", "P-2026-41040",
            [new InvoiceLineItemSpec(billingType, null, null, UsgAbdomen.Id.ToString(), null, 1, 900m, 0m, false, null)], createdBy: null);
        if (paid)
        {
            foreach (var item in invoice.Items.ToList()) invoice.MarkItemPaid(item.Id, null);
        }

        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        _patientService.GetByIdAsync(invoice.PatientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { Id = invoice.PatientId, FirstName = "Maha", LastName = "Dharshini", Age = 26, Gender = Gender.Female }));
        return invoice;
    }

    [Fact]
    public async Task CompleteScanAsync_ForAPaidScan_MarksItDoneNowAndReturnsIt()
    {
        var invoice = GivenScanBill();
        var line = invoice.Items.Single();
        var actorId = Guid.NewGuid();

        var result = await _sut.CompleteScanAsync(invoice.Id, line.Id, actorId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.ScanCompletedAt.Should().Be(new DateTime(2026, 12, 7, 5, 15, 0, DateTimeKind.Utc));
        line.ScanCompletedBy.Should().Be(actorId);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        result.Value!.ScanCompletedAt.Should().Be(line.ScanCompletedAt);
        // ADR-273: the scan's label prints this visit's OP No, token and date.
        result.Value.VisitId.Should().Be(invoice.VisitId).And.NotBeEmpty();
        result.Value.ServiceName.Should().Be("USG Abdomen & Pelvis");
        result.Value.PatientFirstName.Should().Be("Maha");
        result.Value.BillingStatus.Should().Be(RadiologyBillingStatus.Paid);
    }

    [Fact]
    public async Task CompleteScanAsync_ForAnUnpaidScan_Refuses()
    {
        var invoice = GivenScanBill(paid: false);

        var result = await _sut.CompleteScanAsync(invoice.Id, invoice.Items.Single().Id, null, CancellationToken.None);

        result.ErrorCode.Should().Be("BILLING.SCAN_NOT_PAID");
        invoice.Items.Single().ScanCompletedAt.Should().BeNull();
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CompleteScanAsync_OnACancelledBill_Refuses()
    {
        var invoice = GivenScanBill();
        invoice.Revert("Patient left before the scan", null);

        var result = await _sut.CompleteScanAsync(invoice.Id, invoice.Items.Single().Id, null, CancellationToken.None);

        result.ErrorCode.Should().Be("BILLING.INVOICE_VOIDED");
    }

    [Fact]
    public async Task CompleteScanAsync_ASecondTime_RefusesAndKeepsTheFirstTime()
    {
        var invoice = GivenScanBill();
        var line = invoice.Items.Single();
        await _sut.CompleteScanAsync(invoice.Id, line.Id, null, CancellationToken.None);
        _clock.UtcNow = _clock.UtcNow.AddMinutes(20);

        var again = await _sut.CompleteScanAsync(invoice.Id, line.Id, null, CancellationToken.None);

        again.ErrorCode.Should().Be("BILLING.SCAN_ALREADY_COMPLETED");
        again.Error.Should().Contain("07/12/2026 10:45 AM");
        line.ScanCompletedAt.Should().Be(new DateTime(2026, 12, 7, 5, 15, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task CompleteScanAsync_ForALineThatIsntAScan_Refuses()
    {
        var invoice = GivenScanBill(billingType: BillingType.Laboratory);

        var result = await _sut.CompleteScanAsync(invoice.Id, invoice.Items.Single().Id, null, CancellationToken.None);

        result.ErrorCode.Should().Be("BILLING.NOT_A_SCAN");
    }

    [Fact]
    public async Task CompleteScanAsync_ForALineNotOnTheBill_SaysNotFound()
    {
        var invoice = GivenScanBill();

        var result = await _sut.CompleteScanAsync(invoice.Id, Guid.NewGuid(), null, CancellationToken.None);

        result.ErrorCode.Should().Be("BILLING.LINE_ITEM_NOT_FOUND");
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
