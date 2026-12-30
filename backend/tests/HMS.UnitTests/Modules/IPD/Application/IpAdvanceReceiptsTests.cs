using FluentAssertions;
using HMS.Modules.IPD.Application;
using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.IPD.Domain;
using HMS.Modules.Patients.Application;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;
using AdvanceMethod = HMS.Modules.IPD.Contracts.PaymentMethod;
using BillingPaymentMethod = HMS.Modules.Billing.Contracts.PaymentMethod;

namespace HMS.UnitTests.Modules.IPD.Application;

/// <summary>ADR-257: the IP advances Billing's collections list shows on the day each was taken.</summary>
public class IpAdvanceReceiptsTests
{
    private readonly IAdmissionAdvanceRepository _advanceRepository = Substitute.For<IAdmissionAdvanceRepository>();
    private readonly IPatientService _patientService = Substitute.For<IPatientService>();
    private readonly IpAdvanceReceipts _sut;

    public IpAdvanceReceiptsTests()
    {
        _sut = new IpAdvanceReceipts(_advanceRepository, _patientService);
    }

    [Fact]
    public async Task GetTakenAsync_ListsEachAdvanceByItsOwnModeWithItsAdmissionAndPatient()
    {
        var selvi = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        var cash = AdmissionAdvance.Create(Guid.NewGuid(), 2000m, AdvanceMethod.Cash, null, "Paid by husband", null);
        var upi = AdmissionAdvance.Create(Guid.NewGuid(), 500m, AdvanceMethod.Upi, "UPI-4471", null, null);
        var from = new DateTime(2026, 12, 12, 18, 30, 0, DateTimeKind.Utc);
        var to = from.AddDays(1);
        _advanceRepository.GetTakenAsync(from, to, Arg.Any<CancellationToken>()).Returns([(cash, "ADM-2026-2", selvi), (upi, "ADM-2026-3", unknown)]);
        _patientService.GetByIdAsync(selvi, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Success(new PatientResponse { Id = selvi, FirstName = "Selvi", LastName = "Ramasamy", Uhid = "41221" }));
        _patientService.GetByIdAsync(unknown, Arg.Any<CancellationToken>())
            .Returns(Result<PatientResponse>.Failure("NOT_FOUND", "Patient not found."));

        var receipts = await _sut.GetTakenAsync(from, to, CancellationToken.None);

        receipts.Select(r => (r.AdvanceId, r.Amount, r.Method, r.ReferenceNumber, r.AdmissionNumber, r.PatientName, r.PatientUhid)).Should().Equal(
            (cash.Id, 2000m, BillingPaymentMethod.Cash, (string?)null, "ADM-2026-2", "Selvi Ramasamy", "41221"),
            (upi.Id, 500m, BillingPaymentMethod.Upi, "UPI-4471", "ADM-2026-3", "", ""));
        receipts[0].TakenAt.Should().Be(cash.CreatedAt);
        receipts[1].PatientId.Should().Be(unknown);
    }

    [Fact]
    public async Task GetTakenAsync_WithNoAdvances_LooksUpNoPatients()
    {
        _advanceRepository.GetTakenAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([]);

        var receipts = await _sut.GetTakenAsync(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, CancellationToken.None);

        receipts.Should().BeEmpty();
        await _patientService.DidNotReceive().GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
