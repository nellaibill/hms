using FluentAssertions;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.IPD.Domain;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using AdvanceMethod = HMS.Modules.IPD.Contracts.PaymentMethod;
using BillingPaymentMethod = HMS.Modules.Billing.Contracts.PaymentMethod;

namespace HMS.UnitTests.Modules.IPD.Application;

public class IPDBillingServiceTests
{
    private readonly IAdmissionRepository _admissionRepository = Substitute.For<IAdmissionRepository>();
    private readonly IAdmissionChargeService _admissionChargeService = Substitute.For<IAdmissionChargeService>();
    private readonly IAdmissionAdvanceRepository _advanceRepository = Substitute.For<IAdmissionAdvanceRepository>();
    private readonly IInvoiceService _invoiceService = Substitute.For<IInvoiceService>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IPDBillingService _sut;
    private readonly Guid _admissionId = Guid.NewGuid();
    private readonly Guid _patientId = Guid.NewGuid();

    public IPDBillingServiceTests()
    {
        _sut = new IPDBillingService(_admissionRepository, _admissionChargeService, _advanceRepository, _invoiceService, _patientService, NullLogger<IPDBillingService>.Instance);

        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { Id = _patientId, FirstName = "Aravind", LastName = "Nadar", Uhid = "NH20260001" }));
        _advanceRepository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns([]);
        _invoiceService.PayLineFromAdvanceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Success(new InvoiceResponse()));
    }

    /// <summary>Discharged, with these charges and advances, and an invoice service that bills
    /// back exactly the lines it was sent, in order — as HMS.Modules.Billing does.</summary>
    private List<InvoiceLineItemResponse> ArrangeBill(decimal[] charges, params AdmissionAdvance[] advances)
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(DischargedAdmission());
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success(
                charges.Select((amount, index) => new AdmissionChargeResponse { ChargeType = ChargeType.BedCharge, Amount = amount, Remarks = $"Bed charge - day {index + 1}" }).ToList()));
        _advanceRepository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(advances);

        var billed = new List<InvoiceLineItemResponse>();
        _invoiceService.CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<CreateInvoiceRequest>();
                billed.AddRange(request.Items.Select(item => new InvoiceLineItemResponse { Id = Guid.NewGuid(), ServiceId = item.ServiceId, UnitPrice = item.UnitPrice, Total = item.UnitPrice }));
                return Result<InvoiceResponse>.Success(new InvoiceResponse { Id = Guid.NewGuid(), InvoiceNumber = "INV-2026-1182", NetAmount = billed.Sum(i => i.Total), Items = billed });
            });
        return billed;
    }

    private AdmissionAdvance Advance(decimal amount, AdvanceMethod method = AdvanceMethod.Cash, string? reference = null)
        => AdmissionAdvance.Create(_admissionId, amount, method, reference, null, null);

    private Admission DischargedAdmission()
    {
        var admission = Admission.Create("ADM-2026-000001", _patientId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddDays(-3), AdmissionType.Elective, "Observation", null);
        admission.Discharge(DateTime.UtcNow, DischargeType.Normal, "Recovered", null, null, null);
        return admission;
    }

    private static Result<InvoiceResponse> SuccessfulInvoice(decimal netAmount = 1000m) =>
        Result<InvoiceResponse>.Success(new InvoiceResponse { Id = Guid.NewGuid(), InvoiceNumber = "INV-2026-000001", NetAmount = netAmount });

    [Fact]
    public async Task GenerateFinalBillAsync_WhenAdmissionDoesNotExist_ReturnsNotFoundFailure()
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns((Admission?)null);

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.NotFound);
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenStillAdmitted_ReturnsAdmissionNotDischargedFailure()
    {
        var admission = Admission.Create("ADM-2026-000001", _patientId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, AdmissionType.Elective, "Observation", null);
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.AdmissionNotDischarged);
        await _invoiceService.DidNotReceive().CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenNoChargesExist_ReturnsNoChargesToBillFailure()
    {
        var admission = DischargedAdmission();
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success([]));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.NoChargesToBill);
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenFinalInvoiceAlreadySet_ReturnsFinalBillAlreadyGeneratedFailure()
    {
        var admission = DischargedAdmission();
        admission.SetFinalInvoiceId(Guid.NewGuid(), null);
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.FinalBillAlreadyGenerated);
        await _admissionChargeService.DidNotReceive().GetByAdmissionIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WithValidCharges_MapsToInpatientChargeLinesAndUsesPatientIdAsVisitId()
    {
        var admission = DischargedAdmission();
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success(
            [
                new AdmissionChargeResponse { ChargeType = ChargeType.BedCharge, Amount = 500m, Remarks = "Bed charge - 2026-09-06 (Highest room tariff)" },
                new AdmissionChargeResponse { ChargeType = ChargeType.LabCharge, Amount = 250m, Remarks = "Lab: CBC" },
                new AdmissionChargeResponse { ChargeType = ChargeType.NursingCharge, Amount = 100m, Remarks = null },
            ]));
        _invoiceService.CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(SuccessfulInvoice(850m));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.TotalAmount.Should().Be(850m);
        await _invoiceService.Received(1).CreateAsync(
            Arg.Is<CreateInvoiceRequest>(r =>
                r.PatientId == _patientId &&
                r.VisitId == _patientId &&
                r.PatientName == "Aravind Nadar" &&
                r.PatientUhid == "NH20260001" &&
                r.Items.Count == 3 &&
                r.Items.All(i => i.BillingType == BillingType.InpatientCharge) &&
                r.Items.Any(i => i.ServiceId == "BedCharge: Bed charge - 2026-09-06 (Highest room tariff)" && i.UnitPrice == 500m) &&
                r.Items.Any(i => i.ServiceId == "LabCharge: Lab: CBC" && i.UnitPrice == 250m) &&
                r.Items.Any(i => i.ServiceId == "NursingCharge" && i.UnitPrice == 100m)),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
        admission.FinalInvoiceId.Should().NotBeNull();
        await _admissionRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_BillsPharmacyChargesAsOneLineNetOfReturns()
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(DischargedAdmission());
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success(
            [
                new AdmissionChargeResponse { ChargeType = ChargeType.BedCharge, Amount = 500m, Remarks = "Bed charge" },
                new AdmissionChargeResponse { ChargeType = ChargeType.PharmacyCharge, Amount = 315m, Remarks = "Pharmacy bill PH-2026-000005" },
                new AdmissionChargeResponse { ChargeType = ChargeType.PharmacyCharge, Amount = -158m, Remarks = "Pharmacy return SR-2026-000002 against PH-2026-000005" },
                new AdmissionChargeResponse { ChargeType = ChargeType.PharmacyCharge, Amount = 84m, Remarks = "Pharmacy bill PH-2026-000009" },
            ]));
        _invoiceService.CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(SuccessfulInvoice(741m));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        // A negative invoice line would be clamped to zero and the return lost, so the three
        // pharmacy charges go on the bill as their net: 315 - 158 + 84.
        await _invoiceService.Received(1).CreateAsync(
            Arg.Is<CreateInvoiceRequest>(r =>
                r.Items.Count == 2 &&
                r.Items.Any(i => i.ServiceId == "BedCharge: Bed charge" && i.UnitPrice == 500m) &&
                r.Items.Any(i => i.ServiceId!.StartsWith("PharmacyCharge:") && i.UnitPrice == 241m) &&
                r.Items.All(i => i.UnitPrice > 0)),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenEveryPharmacyChargeWasReturned_HasNothingToBill()
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(DischargedAdmission());
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success(
            [
                new AdmissionChargeResponse { ChargeType = ChargeType.PharmacyCharge, Amount = 84m, Remarks = "Pharmacy bill PH-2026-000009" },
                new AdmissionChargeResponse { ChargeType = ChargeType.PharmacyCharge, Amount = -84m, Remarks = "Pharmacy return SR-2026-000004 against PH-2026-000009" },
            ]));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.NoChargesToBill);
        await _invoiceService.DidNotReceive().CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenPatientCannotBeResolved_ReturnsInvalidPatientFailure()
    {
        var admission = DischargedAdmission();
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success([new AdmissionChargeResponse { ChargeType = ChargeType.BedCharge, Amount = 500m }]));
        _patientService.GetByIdAsync(_patientId, Arg.Any<CancellationToken>()).Returns(Result<PatientResponse>.Failure("PATIENTS.NOT_FOUND", "not found"));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.InvalidPatient);
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenInvoiceServiceFails_PropagatesFailureAndDoesNotSetFinalInvoiceId()
    {
        var admission = DischargedAdmission();
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(admission);
        _admissionChargeService.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>())
            .Returns(Result<IReadOnlyList<AdmissionChargeResponse>>.Success([new AdmissionChargeResponse { ChargeType = ChargeType.BedCharge, Amount = 500m }]));
        _invoiceService.CreateAsync(Arg.Any<CreateInvoiceRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Failure("BILLING.EMPTY_INVOICE", "no items"));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("BILLING.EMPTY_INVOICE");
        admission.FinalInvoiceId.Should().BeNull();
        await _admissionRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WithNoAdvance_LeavesEveryLineDue()
    {
        var billed = ArrangeBill([500m, 600m]);

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        billed.Select(i => i.Total).Should().Equal(500m, 600m);
        await _invoiceService.DidNotReceive().PayLineFromAdvanceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenTheAdvanceCoversWholeLines_PaysThemByItsModeWithoutSplitting()
    {
        // The reference's date must read dd/MM/yyyy whatever the server's culture ("-" in some).
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("nl-NL");
        try
        {
            await AssertWholeLinesPaidByAdvanceAsync();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    private async Task AssertWholeLinesPaidByAdvanceAsync()
    {
        var advance = Advance(1100m);
        var billed = ArrangeBill([500m, 600m, 1000m], advance);

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.TotalAmount.Should().Be(2100m);
        billed.Select(i => i.ServiceId).Should().Equal("BedCharge: Bed charge - day 1", "BedCharge: Bed charge - day 2", "BedCharge: Bed charge - day 3");
        var takenOn = HospitalTimeZone.Today.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        await _invoiceService.Received(1).PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[0].Id, Arg.Is<AdvancePaymentRequest>(r => r.AdvanceId == advance.Id && r.Method == BillingPaymentMethod.Cash && r.ReferenceNumber == $"IP advance {takenOn}"), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _invoiceService.Received(1).PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[1].Id, Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _invoiceService.DidNotReceive().PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[2].Id, Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenTheAdvanceRunsOutPartWayThroughALine_SplitsThatLine()
    {
        // ₹4,100 of charges, ₹2,000 advance: the third line (₹1,000) gets ₹900 from the advance.
        var billed = ArrangeBill([500m, 600m, 1000m, 1000m, 1000m], Advance(2000m));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        billed.Select(i => i.Total).Should().Equal(500m, 600m, 900m, 100m, 1000m, 1000m);
        billed[2].ServiceId.Should().Be("BedCharge: Bed charge - day 3 (₹900 of ₹1,000 from advance)");
        billed[3].ServiceId.Should().Be("BedCharge: Bed charge - day 3 (₹100 of ₹1,000 balance)");
        foreach (var paidLine in billed.Take(3))
        {
            await _invoiceService.Received(1).PayLineFromAdvanceAsync(Arg.Any<Guid>(), paidLine.Id, Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        }

        await _invoiceService.Received(3).PayLineFromAdvanceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WithAdvancesInTwoModes_PaysEachPartByItsOwnModeAndReference()
    {
        var billed = ArrangeBill([1000m], Advance(600m), Advance(300m, AdvanceMethod.Upi, "UPI-4471"));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        billed.Select(i => i.Total).Should().Equal(600m, 300m, 100m);
        billed[2].ServiceId.Should().EndWith("(₹100 of ₹1,000 balance)");
        await _invoiceService.Received(1).PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[0].Id, Arg.Is<AdvancePaymentRequest>(r => r.Method == BillingPaymentMethod.Cash), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _invoiceService.Received(1).PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[1].Id, Arg.Is<AdvancePaymentRequest>(r => r.Method == BillingPaymentMethod.Upi && r.ReferenceNumber!.EndsWith(" · UPI-4471")), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _invoiceService.DidNotReceive().PayLineFromAdvanceAsync(Arg.Any<Guid>(), billed[2].Id, Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenTheAdvanceExceedsTheBill_PaysEveryLine()
    {
        var billed = ArrangeBill([500m, 300m], Advance(2000m));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        billed.Select(i => i.Total).Should().Equal(500m, 300m);
        await _invoiceService.Received(2).PayLineFromAdvanceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GenerateFinalBillAsync_WhenALineCannotBePaidFromTheAdvance_StillReturnsTheLinkedBill()
    {
        ArrangeBill([500m], Advance(500m));
        _invoiceService.PayLineFromAdvanceAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<AdvancePaymentRequest>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<InvoiceResponse>.Failure("BILLING.INVOICE_VOIDED", "voided"));

        var result = await _sut.GenerateFinalBillAsync(_admissionId, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _admissionRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
