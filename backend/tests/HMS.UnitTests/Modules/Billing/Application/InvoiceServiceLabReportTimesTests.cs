using FluentAssertions;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Identity.Contracts;
using HMS.Modules.Laboratory.Application;
using HMS.Modules.Masters.Application;
using HMS.Modules.Patients.Application;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-270: the Lab OP Report's Report Generation Time column — each bill's lab report
/// time, asked of the Laboratory module.</summary>
public class InvoiceServiceLabReportTimesTests
{
    private readonly ILabOrderService _labOrders = Substitute.For<ILabOrderService>();
    private readonly InvoiceService _sut;

    public InvoiceServiceLabReportTimesTests()
    {
        _sut = new InvoiceService(
            Substitute.For<IInvoiceRepository>(),
            Substitute.For<IPaymentRepository>(),
            Substitute.For<IInvoiceDiscountRequestRepository>(),
            Substitute.For<IInvoiceRevertRequestRepository>(),
            Substitute.For<IInvoiceNumberGenerator>(),
            Substitute.For<IPatientService>(),
            Substitute.For<IPatientVisitService>(),
            _labOrders,
            Substitute.For<IDiagnosticTestService>(),
            Substitute.For<IDiagnosticServiceService>(),
            Substitute.For<IDiagnosticPackageService>(),
            Substitute.For<IConsultantService>(),
            Substitute.For<IDepartmentService>(),
            Substitute.For<IConsultationTypeService>(),
            Substitute.For<IActivityLogService>(),
            Substitute.For<IBillingSettingsService>(),
            Substitute.For<IUserNameLookup>(),
            Substitute.For<ILogger<InvoiceService>>(),
            TimeProvider.System);
    }

    [Fact]
    public async Task GetLabReportTimesAsync_ReturnsEachBillsTimeFromTheLab()
    {
        var withResults = Guid.NewGuid();
        var withoutResults = Guid.NewGuid();
        var savedAt = new DateTime(2026, 12, 23, 6, 42, 0, DateTimeKind.Utc);
        _labOrders.GetResultsSavedAtAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, DateTime> { [withResults] = savedAt });

        var times = await _sut.GetLabReportTimesAsync([withResults, withoutResults], CancellationToken.None);

        times.Should().ContainSingle().Which.Should().BeEquivalentTo(new { InvoiceId = withResults, ReportGeneratedAt = savedAt });
        await _labOrders.Received(1).GetResultsSavedAtAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(withResults) && ids.Contains(withoutResults)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLabReportTimesAsync_WithNoBills_DoesNotAskTheLab()
    {
        var times = await _sut.GetLabReportTimesAsync([], CancellationToken.None);

        times.Should().BeEmpty();
        await _labOrders.DidNotReceive().GetResultsSavedAtAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLabReportTimesAsync_WhenTheLabCannotBeAsked_ReturnsNone()
    {
        _labOrders.GetResultsSavedAtAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Laboratory is down"));

        var times = await _sut.GetLabReportTimesAsync([Guid.NewGuid()], CancellationToken.None);

        times.Should().BeEmpty();
    }
}
