using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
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
using AdmissionType = HMS.Modules.IPD.Contracts.AdmissionType;
using PaymentMethod = HMS.Modules.IPD.Contracts.PaymentMethod;

namespace HMS.UnitTests.Modules.IPD.Application;

public class AdmissionAdvanceServiceTests
{
    private readonly IAdmissionAdvanceRepository _repository = Substitute.For<IAdmissionAdvanceRepository>();
    private readonly IAdmissionRepository _admissionRepository = Substitute.For<IAdmissionRepository>();
    private readonly IPatientVisitService _patientVisitService = Substitute.For<IPatientVisitService>();
    private readonly IActivityLogService _activityLog = Substitute.For<IActivityLogService>();
    private readonly AdmissionAdvanceService _sut;
    private readonly Guid _admissionId = Guid.NewGuid();
    private readonly Admission _admission;

    public AdmissionAdvanceServiceTests()
    {
        _sut = new AdmissionAdvanceService(_repository, _admissionRepository, _patientVisitService, _activityLog, NullLogger<AdmissionAdvanceService>.Instance);

        _admission = Admission.Create("ADM-2026-000001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, AdmissionType.Elective, "Observation", null);
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(_admission);
    }

    private static CreateAdmissionAdvanceRequest AdvanceRequest() => new() { Amount = 5000m, Method = PaymentMethod.Cash };

    // ADR-104: the first advance on an admission linked to a visit issues the visit's IP No.
    [Fact]
    public async Task CreateAsync_OnAnAdmissionLinkedToAVisit_IssuesTheVisitsIpNumberAndReturnsIt()
    {
        var visitId = Guid.NewGuid();
        _admission.LinkVisit(visitId);
        _patientVisitService.AssignIpNumberAsync(_admission.PatientId, visitId, IpNumberTrigger.AdvancePaid, Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result<PatientVisitResponse>.Success(new PatientVisitResponse { VisitId = visitId, VisitType = VisitType.IP, VisitNumber = "IP-2026-000008" }));

        var result = await _sut.CreateAsync(_admissionId, AdvanceRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.IpNumber.Should().Be("IP-2026-000008");
        await _patientVisitService.Received(1).AssignIpNumberAsync(_admission.PatientId, visitId, IpNumberTrigger.AdvancePaid, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_OnAnAdmissionWithNoVisit_IssuesNoIpNumber()
    {
        var result = await _sut.CreateAsync(_admissionId, AdvanceRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.IpNumber.Should().BeNull();
        await _patientVisitService.DidNotReceiveWithAnyArgs().AssignIpNumberAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task CreateAsync_WhenIssuingTheIpNumberThrows_StillSavesTheAdvance()
    {
        _admission.LinkVisit(Guid.NewGuid());
        _patientVisitService.AssignIpNumberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IpNumberTrigger>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<PatientVisitResponse>>>(_ => throw new InvalidOperationException("Patients module unavailable"));

        var result = await _sut.CreateAsync(_admissionId, AdvanceRequest(), actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.IpNumber.Should().BeNull();
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithValidRequest_PostsAdvanceAndReturnsSuccess()
    {
        var request = new CreateAdmissionAdvanceRequest { Amount = 5000m, Method = PaymentMethod.Cash, Remarks = "Advance at admission" };

        var result = await _sut.CreateAsync(_admissionId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Amount.Should().Be(5000m);
        result.Value.Method.Should().Be(PaymentMethod.Cash);
        await _repository.Received(1).AddAsync(Arg.Any<AdmissionAdvance>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WhenAdmissionDoesNotExist_ReturnsNotFoundFailure()
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns((Admission?)null);
        var request = new CreateAdmissionAdvanceRequest { Amount = 1000m, Method = PaymentMethod.Upi };

        var result = await _sut.CreateAsync(_admissionId, request, actorId: null, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.NotFound);
        await _repository.DidNotReceive().AddAsync(Arg.Any<AdmissionAdvance>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetByAdmissionIdAsync_ReturnsMappedAdvances()
    {
        var advance = AdmissionAdvance.Create(_admissionId, 3000m, PaymentMethod.Card, "TXN123", null, null);
        _repository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(new List<AdmissionAdvance> { advance });

        var result = await _sut.GetByAdmissionIdAsync(_admissionId, canEdit: false, canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle(a => a.Amount == 3000m && a.Method == PaymentMethod.Card && a.ReferenceNumber == "TXN123");
    }

    // ADR-290: who sees Edit, and what an edit does.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task GetByAdmissionIdAsync_OffersTodaysAdvanceForEditingUntilTheFinalBill(bool canEdit, bool isFinalBillMade, bool expected)
    {
        ExistingAdvance();
        if (isFinalBillMade) _admission.SetFinalInvoiceId(Guid.NewGuid(), null);

        var result = await _sut.GetByAdmissionIdAsync(_admissionId, canEdit, canEditAnyDay: false, CancellationToken.None);

        result.Value!.Single().CanEdit.Should().Be(expected);
    }

    [Fact]
    public async Task UpdateAsync_CorrectsTheAdvanceKeepsItsDayAndLogsWhatChanged()
    {
        var advance = ExistingAdvance();
        var takenAt = advance.CreatedAt;
        var actorId = Guid.NewGuid();
        ActivityLogRequest? logged = null;
        await _activityLog.LogAsync(Arg.Do<ActivityLogRequest>(r => logged = r), Arg.Any<CancellationToken>());

        var result = await _sut.UpdateAsync(
            _admissionId, advance.Id, new CreateAdmissionAdvanceRequest { Amount = 500m, Method = PaymentMethod.Upi, ReferenceNumber = " UPI-77 ", Remarks = "First advance" }, actorId, canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new { Id = advance.Id, Amount = 500m, Method = PaymentMethod.Upi, ReferenceNumber = "UPI-77", Remarks = "First advance", CreatedAt = takenAt, CanEdit = true });
        advance.UpdatedBy.Should().Be(actorId);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        logged!.Description.Should().StartWith("Edited the IP advance of ").And.EndWith(" on ADM-2026-000001: amount ₹5,000.00 → ₹500.00; method Cash → Upi; reference none → UPI-77");
        logged.EntityReference.Should().Be("ADM-2026-000001");
        logged.UserId.Should().Be(actorId);
    }

    [Fact]
    public async Task UpdateAsync_WithNothingChanged_LogsNothing()
    {
        var advance = ExistingAdvance();

        var result = await _sut.UpdateAsync(
            _admissionId, advance.Id, new CreateAdmissionAdvanceRequest { Amount = 5000m, Method = PaymentMethod.Cash, Remarks = "First advance" }, actorId: null, canEditAnyDay: false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _activityLog.DidNotReceiveWithAnyArgs().LogAsync(default!, default);
    }

    [Fact]
    public async Task UpdateAsync_OnceTheFinalBillIsMade_IsRefusedForEveryone()
    {
        var advance = ExistingAdvance();
        _admission.SetFinalInvoiceId(Guid.NewGuid(), null);

        var result = await _sut.UpdateAsync(_admissionId, advance.Id, new CreateAdmissionAdvanceRequest { Amount = 500m }, actorId: null, canEditAnyDay: true, CancellationToken.None);

        result.ErrorCode.Should().Be(IPDErrorCodes.AdvanceLocked);
        advance.Amount.Should().Be(5000m);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ForAnAdvanceOfAnotherAdmission_ReturnsNotFound()
    {
        ExistingAdvance();

        var result = await _sut.UpdateAsync(_admissionId, Guid.NewGuid(), new CreateAdmissionAdvanceRequest { Amount = 500m }, actorId: null, canEditAnyDay: true, CancellationToken.None);

        result.ErrorCode.Should().Be(IPDErrorCodes.NotFound);
    }

    private AdmissionAdvance ExistingAdvance()
    {
        var advance = AdmissionAdvance.Create(_admissionId, 5000m, PaymentMethod.Cash, null, "First advance", null);
        _repository.GetByAdmissionIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns(new List<AdmissionAdvance> { advance });
        return advance;
    }

    [Fact]
    public async Task GetByAdmissionIdAsync_WhenAdmissionDoesNotExist_ReturnsNotFoundFailure()
    {
        _admissionRepository.GetByIdAsync(_admissionId, Arg.Any<CancellationToken>()).Returns((Admission?)null);

        var result = await _sut.GetByAdmissionIdAsync(_admissionId, canEdit: true, canEditAnyDay: true, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be(IPDErrorCodes.NotFound);
    }
}
