using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Masters.Application;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// Billing's side of <see cref="ILabBillLookup"/> (ADR-219): tells the lab whether a lab
/// order's bill is paid, and which lab tests are on it, reading only the bill's Laboratory lines.
/// The lab list and the lab order page reach it through the Laboratory module, with the lab's
/// own diagnostics.view; the bill itself stays behind finance-billing.view.
/// </summary>
internal class LabBillLookup : ILabBillLookup
{
    private readonly IInvoiceRepository _repository;
    private readonly IDiagnosticServiceService _diagnosticServiceService;
    private readonly IDiagnosticPackageService _diagnosticPackageService;
    private readonly IConsultantService _consultantService;

    public LabBillLookup(
        IInvoiceRepository repository,
        IDiagnosticServiceService diagnosticServiceService,
        IDiagnosticPackageService diagnosticPackageService,
        IConsultantService consultantService)
    {
        _repository = repository;
        _diagnosticServiceService = diagnosticServiceService;
        _diagnosticPackageService = diagnosticPackageService;
        _consultantService = consultantService;
    }

    public async Task<IReadOnlyDictionary<Guid, LabPaymentStatus>> GetPaymentStatusesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        var invoices = await _repository.GetByIdsAsync(invoiceIds, cancellationToken);
        return invoices.ToDictionary(invoice => invoice.Id, PaymentStatusOf);
    }

    public async Task<LabOrderBillResponse?> GetBillAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(invoiceId, cancellationToken);
        if (invoice is null) return null;

        var labLines = LabLines(invoice);
        var lines = new List<LabOrderBillLineResponse>(labLines.Count);
        var consultantNames = new Dictionary<string, string?>();
        foreach (var line in labLines)
        {
            // BilledConsultantId: payment clears ConsultantId (ADR-048) but keeps who it was billed to.
            string? consultantName = null;
            if ((line.BilledConsultantId ?? line.ConsultantId) is { } consultantId && !consultantNames.TryGetValue(consultantId, out consultantName))
            {
                consultantName = Guid.TryParse(consultantId, out var id) ? (await _consultantService.GetByIdAsync(id, cancellationToken)).Value?.Name : null;
                consultantNames[consultantId] = consultantName;
            }

            lines.Add(new LabOrderBillLineResponse
            {
                Id = line.Id,
                Name = await LineNameAsync(line, cancellationToken),
                IsPackage = line.PackageId.HasValue,
                ConsultantName = consultantName,
                Quantity = line.Quantity,
                Price = line.Quantity * line.UnitPrice,
                Discount = line.Discount,
                Amount = line.Total,
                IsPaid = line.PaymentStatus == PaymentStatus.Paid,
            });
        }

        return new LabOrderBillResponse
        {
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.InvoiceNumber,
            BilledAt = invoice.CreatedAt,
            PaymentStatus = PaymentStatusOf(invoice),
            Lines = lines,
            LabTotal = labLines.Sum(line => line.Total),
            PaidTotal = labLines.Where(line => line.PaymentStatus == PaymentStatus.Paid).Sum(line => line.Total),
        };
    }

    /// <summary>
    /// Where the bill stands for the lab: Cancelled once voided or reverted; otherwise by its
    /// Laboratory lines (all lines, should it have none left): every one paid is Paid, some is
    /// PartlyPaid, none is NotPaid, or OnHold while a discount waits for a Super Admin (the bill
    /// can't take a payment until then). The Radiology list's statuses, plus PartlyPaid.
    /// </summary>
    internal static LabPaymentStatus PaymentStatusOf(Invoice invoice)
    {
        if (invoice.IsVoided) return LabPaymentStatus.Cancelled;

        var lines = LabLines(invoice);
        if (lines.Count == 0) lines = invoice.Items.ToList();

        var paid = lines.Count(line => line.PaymentStatus == PaymentStatus.Paid);
        if (lines.Count > 0 && paid == lines.Count) return LabPaymentStatus.Paid;
        if (paid > 0) return LabPaymentStatus.PartlyPaid;
        return invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending ? LabPaymentStatus.OnHold : LabPaymentStatus.NotPaid;
    }

    private static List<InvoiceLineItem> LabLines(Invoice invoice)
        => invoice.Items.Where(line => line.BillingType == BillingType.Laboratory).ToList();

    private async Task<string> LineNameAsync(InvoiceLineItem line, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(line.CustomServiceName)) return line.CustomServiceName.Trim();

        if (line.PackageId is { } packageId)
        {
            var package = await _diagnosticPackageService.GetByIdAsync(packageId, cancellationToken);
            return package.Value?.Name ?? "Package";
        }

        if (Guid.TryParse(line.ServiceId, out var serviceId))
        {
            var service = await _diagnosticServiceService.GetByIdAsync(serviceId, cancellationToken);
            if (service.Value?.Name is { } name) return name;
        }

        return line.ServiceId ?? "Lab test";
    }
}
