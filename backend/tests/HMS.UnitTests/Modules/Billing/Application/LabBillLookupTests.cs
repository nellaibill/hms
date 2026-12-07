using FluentAssertions;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Masters.Application;
using HMS.Modules.Masters.Contracts;
using HMS.Shared.Kernel;
using NSubstitute;
using Xunit;

namespace HMS.UnitTests.Modules.Billing.Application;

/// <summary>ADR-219: what the lab sees of a lab order's bill — its payment status, from the
/// Laboratory lines, and those lines with what each costs and whether it is paid.</summary>
public class LabBillLookupTests
{
    private static readonly Guid Thyroid = Guid.NewGuid();
    private static readonly Guid Haemogram = Guid.NewGuid();
    private static readonly Guid FeverProfile = Guid.NewGuid();
    private static readonly Guid DrKarthikeyan = Guid.NewGuid();

    private readonly IInvoiceRepository _repository = Substitute.For<IInvoiceRepository>();
    private readonly IDiagnosticServiceService _diagnosticServiceService = Substitute.For<IDiagnosticServiceService>();
    private readonly IDiagnosticPackageService _diagnosticPackageService = Substitute.For<IDiagnosticPackageService>();
    private readonly IConsultantService _consultantService = Substitute.For<IConsultantService>();
    private readonly LabBillLookup _sut;

    public LabBillLookupTests()
    {
        _sut = new LabBillLookup(_repository, _diagnosticServiceService, _diagnosticPackageService, _consultantService);
        _diagnosticServiceService.GetByIdAsync(Thyroid, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = Thyroid, Name = "Thyroid Profile" }));
        _diagnosticServiceService.GetByIdAsync(Haemogram, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticServiceResponse>.Success(new DiagnosticServiceResponse { Id = Haemogram, Name = "Complete Haemogram" }));
        _diagnosticPackageService.GetByIdAsync(FeverProfile, Arg.Any<CancellationToken>())
            .Returns(Result<DiagnosticPackageResponse>.Success(new DiagnosticPackageResponse { Id = FeverProfile, Name = "Fever Profile" }));
        _consultantService.GetByIdAsync(DrKarthikeyan, Arg.Any<CancellationToken>())
            .Returns(Result<ConsultantResponse>.Success(new ConsultantResponse { Id = DrKarthikeyan, Name = "Dr. Karthikeyan" }));
    }

    private static InvoiceLineItemSpec Lab(Guid serviceId, decimal price, decimal discount = 0m) =>
        new(BillingType.Laboratory, null, DrKarthikeyan.ToString(), serviceId.ToString(), null, 1, price, discount, discount > 0, null);

    private static InvoiceLineItemSpec LabPackage(Guid packageId, decimal price) =>
        new(BillingType.Laboratory, null, DrKarthikeyan.ToString(), null, packageId, 1, price, 0m, false, null);

    private static InvoiceLineItemSpec Consultation(decimal price) =>
        new(BillingType.Consultation, null, DrKarthikeyan.ToString(), null, null, 1, price, 0m, false, null);

    private static Invoice Bill(params InvoiceLineItemSpec[] lines) =>
        Invoice.Create("INV-2026-212", Guid.NewGuid(), Guid.NewGuid(), "Muthulakshmi Ganesan", "P-2026-41077", lines, createdBy: null);

    private static void Pay(Invoice invoice, Func<InvoiceLineItem, bool> which)
    {
        foreach (var line in invoice.Items.Where(which).ToList()) invoice.MarkItemPaid(line.Id, null);
    }

    [Fact]
    public void PaymentStatusOf_EveryLabLinePaid_IsPaid_WhateverTheOtherLines()
    {
        var invoice = Bill(Consultation(300m), Lab(Thyroid, 450m), Lab(Haemogram, 250m));
        Pay(invoice, line => line.BillingType == BillingType.Laboratory);

        LabBillLookup.PaymentStatusOf(invoice).Should().Be(LabPaymentStatus.Paid);
    }

    [Fact]
    public void PaymentStatusOf_SomeLabLinesPaid_IsPartlyPaid()
    {
        var invoice = Bill(Lab(Thyroid, 450m), Lab(Haemogram, 250m));
        Pay(invoice, line => line.ServiceId == Thyroid.ToString());

        LabBillLookup.PaymentStatusOf(invoice).Should().Be(LabPaymentStatus.PartlyPaid);
    }

    [Fact]
    public void PaymentStatusOf_NoLabLinePaid_IsNotPaid_EvenWithTheConsultationPaid()
    {
        var invoice = Bill(Consultation(300m), Lab(Thyroid, 450m));
        Pay(invoice, line => line.BillingType == BillingType.Consultation);

        LabBillLookup.PaymentStatusOf(invoice).Should().Be(LabPaymentStatus.NotPaid);
    }

    [Fact]
    public void PaymentStatusOf_ADiscountWaitingForApproval_IsOnHold()
    {
        var invoice = Bill(Lab(Thyroid, 450m));
        invoice.MarkDiscountPending(null);

        LabBillLookup.PaymentStatusOf(invoice).Should().Be(LabPaymentStatus.OnHold);
    }

    [Fact]
    public void PaymentStatusOf_ACancelledBill_IsCancelled()
    {
        var invoice = Bill(Lab(Thyroid, 450m));
        invoice.Void("Billed in error", voidedBy: null);

        LabBillLookup.PaymentStatusOf(invoice).Should().Be(LabPaymentStatus.Cancelled);
    }

    [Fact]
    public async Task GetPaymentStatusesAsync_GivesEachBillFoundItsStatus()
    {
        var paid = Bill(Lab(Thyroid, 450m));
        Pay(paid, _ => true);
        var unpaid = Bill(Lab(Haemogram, 250m));
        var missing = Guid.NewGuid();
        _repository.GetByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([paid, unpaid]);

        var statuses = await _sut.GetPaymentStatusesAsync([paid.Id, unpaid.Id, missing], CancellationToken.None);

        statuses.Should().BeEquivalentTo(new Dictionary<Guid, LabPaymentStatus>
        {
            [paid.Id] = LabPaymentStatus.Paid,
            [unpaid.Id] = LabPaymentStatus.NotPaid,
        });
    }

    [Fact]
    public async Task GetBillAsync_ListsTheLabLinesOnly_NamedWithWhatEachCostsAndIfItIsPaid()
    {
        var invoice = Bill(Consultation(300m), Lab(Thyroid, 450m, discount: 50m), LabPackage(FeverProfile, 900m));
        Pay(invoice, line => line.BillingType == BillingType.Consultation || line.ServiceId == Thyroid.ToString());
        _repository.GetByIdAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);

        var bill = await _sut.GetBillAsync(invoice.Id, CancellationToken.None);

        bill.Should().NotBeNull();
        bill!.InvoiceNumber.Should().Be("INV-2026-212");
        bill.PaymentStatus.Should().Be(LabPaymentStatus.PartlyPaid);
        bill.Lines.Select(line => (line.Name, line.IsPackage, line.Price, line.Discount, line.Amount, line.IsPaid, line.ConsultantName)).Should().Equal(
            ("Thyroid Profile", false, 450m, 50m, 400m, true, "Dr. Karthikeyan"),
            ("Fever Profile", true, 900m, 0m, 900m, false, "Dr. Karthikeyan"));
        bill.LabTotal.Should().Be(1300m);
        bill.PaidTotal.Should().Be(400m);
    }

    [Fact]
    public async Task GetBillAsync_ABillNotFound_IsNull()
    {
        (await _sut.GetBillAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }
}
