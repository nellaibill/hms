using System.Globalization;
using HMS.Modules.Billing.Application;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.IPD.Domain;
using HMS.Modules.Patients.Application;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using AdvanceMethod = HMS.Modules.IPD.Contracts.PaymentMethod;
using BillingPaymentMethod = HMS.Modules.Billing.Contracts.PaymentMethod;

namespace HMS.Modules.IPD.Application;

/// <summary>
/// Public (not internal): IPDBillingController — which ASP.NET Core requires to be a public
/// class with a public constructor for controller discovery/DI activation — takes this as a
/// constructor dependency; a public constructor cannot have an internal parameter type
/// (CS0051). Converts a discharged admission's AdmissionCharge ledger into a real
/// HMS.Modules.Billing Invoice via IInvoiceService.CreateAsync — the actual payment-collection
/// point IPD has never had. See ADR-066. The admission's advances then pay the bill's lines, so
/// only the balance is left to collect — ADR-257.
/// </summary>
public interface IIPDBillingService
{
    Task<Result<GenerateFinalBillResponse>> GenerateFinalBillAsync(Guid admissionId, Guid? actorId, CancellationToken cancellationToken);
}

internal class IPDBillingService : IIPDBillingService
{
    /// <summary>InvoiceLineItem.ServiceId's column length (HMS.Modules.Billing).</summary>
    private const int MaxServiceIdLength = 100;

    /// <summary>Payment.ReferenceNumber's column length (HMS.Modules.Billing).</summary>
    private const int MaxReferenceLength = 100;

    private readonly IAdmissionRepository _admissionRepository;
    private readonly IAdmissionChargeService _admissionChargeService;
    private readonly IAdmissionAdvanceRepository _advanceRepository;
    private readonly IInvoiceService _invoiceService;
    private readonly IPatientService _patientService;
    private readonly ILogger<IPDBillingService> _logger;

    public IPDBillingService(
        IAdmissionRepository admissionRepository,
        IAdmissionChargeService admissionChargeService,
        IAdmissionAdvanceRepository advanceRepository,
        IInvoiceService invoiceService,
        IPatientService patientService,
        ILogger<IPDBillingService> logger)
    {
        _admissionRepository = admissionRepository;
        _admissionChargeService = admissionChargeService;
        _advanceRepository = advanceRepository;
        _invoiceService = invoiceService;
        _patientService = patientService;
        _logger = logger;
    }

    public async Task<Result<GenerateFinalBillResponse>> GenerateFinalBillAsync(Guid admissionId, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _admissionRepository.GetByIdAsync(admissionId, cancellationToken);
        if (admission is null)
        {
            return Result<GenerateFinalBillResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{admissionId}' was not found.");
        }

        if (admission.Status != AdmissionStatus.Discharged)
        {
            return Result<GenerateFinalBillResponse>.Failure(
                IPDErrorCodes.AdmissionNotDischarged,
                "A final bill can only be generated once the admission has been discharged (charges, such as the final bed-day charge, are only finalized at discharge).");
        }

        if (admission.FinalInvoiceId is not null)
        {
            return Result<GenerateFinalBillResponse>.Failure(
                IPDErrorCodes.FinalBillAlreadyGenerated,
                $"A final bill has already been generated for admission '{admissionId}'.");
        }

        var chargesResult = await _admissionChargeService.GetByAdmissionIdAsync(admissionId, cancellationToken);
        if (!chargesResult.IsSuccess)
        {
            return Result<GenerateFinalBillResponse>.Failure(chargesResult.ErrorCode!, chargesResult.Error!);
        }

        var charges = chargesResult.Value!;
        if (charges.Count == 0)
        {
            return Result<GenerateFinalBillResponse>.Failure(IPDErrorCodes.NoChargesToBill, "This admission has no charges to bill.");
        }

        var patientResult = await _patientService.GetByIdAsync(admission.PatientId, cancellationToken);
        if (!patientResult.IsSuccess)
        {
            return Result<GenerateFinalBillResponse>.Failure(IPDErrorCodes.InvalidPatient, $"Patient '{admission.PatientId}' was not found.");
        }

        var lines = charges
            .Where(charge => charge.ChargeType != ChargeType.PharmacyCharge)
            .Select(charge => (ServiceId: string.IsNullOrWhiteSpace(charge.Remarks) ? charge.ChargeType.ToString() : $"{charge.ChargeType}: {charge.Remarks}", charge.Amount))
            .ToList();

        // Pharmacy charges are billed as their net: a medicine returned to the pharmacy is a
        // negative charge, and an invoice line cannot be negative (its total clamps at zero),
        // so billing each one separately would silently drop every return.
        var pharmacyNet = charges.Where(charge => charge.ChargeType == ChargeType.PharmacyCharge).Sum(charge => charge.Amount);
        if (pharmacyNet > 0)
        {
            lines.Add(("PharmacyCharge: Medicines and consumables (net of returns)", pharmacyNet));
        }

        if (lines.Count == 0)
        {
            return Result<GenerateFinalBillResponse>.Failure(IPDErrorCodes.NoChargesToBill, "This admission has no charges to bill.");
        }

        // ADR-257: the advance pays the bill's lines, so the counter collects only the balance.
        var advances = await _advanceRepository.GetByAdmissionIdAsync(admissionId, cancellationToken);
        var plannedLines = PlanLines(lines, advances);

        var invoiceResult = await _invoiceService.CreateAsync(
            new CreateInvoiceRequest
            {
                PatientId = admission.PatientId,
                // IPD has no Visit concept — this is the codebase's own documented fallback for
                // flows with no real visit (see CreateInvoiceRequest.VisitId's doc comment).
                VisitId = admission.PatientId,
                PatientName = $"{patientResult.Value!.FirstName} {patientResult.Value.LastName}".Trim(),
                PatientUhid = patientResult.Value.Uhid,
                Items = plannedLines
                    .Select(line => new CreateInvoiceLineItemRequest
                    {
                        BillingType = BillingType.InpatientCharge,
                        ServiceId = line.ServiceId,
                        Quantity = 1,
                        UnitPrice = line.Amount,
                    })
                    .ToList(),
            },
            actorId,
            cancellationToken);

        if (!invoiceResult.IsSuccess)
        {
            return Result<GenerateFinalBillResponse>.Failure(invoiceResult.ErrorCode!, invoiceResult.Error!);
        }

        admission.SetFinalInvoiceId(invoiceResult.Value!.Id, actorId);
        await _admissionRepository.SaveChangesAsync(cancellationToken);

        await PayFromAdvancesAsync(invoiceResult.Value, plannedLines, admissionId, actorId, cancellationToken);

        return Result<GenerateFinalBillResponse>.Success(new GenerateFinalBillResponse
        {
            InvoiceId = invoiceResult.Value.Id,
            InvoiceNumber = invoiceResult.Value.InvoiceNumber,
            TotalAmount = invoiceResult.Value.NetAmount,
        });
    }

    /// <summary>One line of the final bill, and the advance that pays it (null: the balance,
    /// collected at the counter).</summary>
    private sealed record PlannedLine(string ServiceId, decimal Amount, AdmissionAdvance? PaidFrom);

    /// <summary>
    /// ADR-257: the advances, oldest first, pay the lines in bill order. A bill line is paid by
    /// exactly one payment mode, so where an advance runs out part-way through a line, the line
    /// is split: the part that advance pays, then the rest (paid by the next advance, or left as
    /// the balance). A line one advance covers whole keeps its name; a split part says how much
    /// of the charge it is. An advance larger than the bill leaves its excess unused (the
    /// Billing tab shows it as a refund due, which this system doesn't process — ADR-067).
    /// </summary>
    private static List<PlannedLine> PlanLines(IReadOnlyList<(string ServiceId, decimal Amount)> lines, IReadOnlyList<AdmissionAdvance> advances)
    {
        var planned = new List<PlannedLine>();
        var advanceIndex = 0;
        var advanceLeft = advances.Count > 0 ? advances[0].Amount : 0m;

        foreach (var (serviceId, amount) in lines)
        {
            var lineLeft = amount;
            while (lineLeft > 0 && advanceIndex < advances.Count)
            {
                var applied = Math.Min(lineLeft, advanceLeft);
                var name = applied == amount ? serviceId : WithNote(serviceId, $"₹{Money(applied)} of ₹{Money(amount)} from advance");
                planned.Add(new PlannedLine(name, applied, advances[advanceIndex]));
                lineLeft -= applied;
                advanceLeft -= applied;

                if (advanceLeft <= 0)
                {
                    advanceIndex++;
                    advanceLeft = advanceIndex < advances.Count ? advances[advanceIndex].Amount : 0m;
                }
            }

            if (lineLeft > 0)
            {
                var name = lineLeft == amount ? serviceId : WithNote(serviceId, $"₹{Money(lineLeft)} of ₹{Money(amount)} balance");
                planned.Add(new PlannedLine(name, lineLeft, null));
            }
        }

        return planned;
    }

    /// <summary>
    /// Records each advance-paid line as paid, by the advance's own mode, with "IP advance
    /// {date}" as its reference and linked to the advance, so collections count that money on
    /// the day the advance was taken, not again today (ADR-257). The bill is already saved and
    /// linked to the admission, so this never fails the final bill: if a line can't be paid, it's
    /// logged and the line stays due at the counter, where the bill page shows it.
    /// </summary>
    private async Task PayFromAdvancesAsync(InvoiceResponse invoice, IReadOnlyList<PlannedLine> plannedLines, Guid admissionId, Guid? actorId, CancellationToken cancellationToken)
    {
        if (plannedLines.All(line => line.PaidFrom is null))
        {
            return;
        }

        var items = invoice.Items;
        if (items.Count != plannedLines.Count)
        {
            _logger.LogWarning(
                "IPD: final bill {InvoiceNumber} for admission '{AdmissionId}' came back with {ItemCount} lines, not the {PlannedCount} sent — the advance was not applied.",
                invoice.InvoiceNumber, admissionId, items.Count, plannedLines.Count);
            return;
        }

        for (var index = 0; index < plannedLines.Count; index++)
        {
            if (plannedLines[index].PaidFrom is not { } advance)
            {
                continue;
            }

            var item = items[index];
            if (item.Total != plannedLines[index].Amount)
            {
                _logger.LogWarning(
                    "IPD: final bill {InvoiceNumber} line {LineNumber} totals {Total}, not the {Planned} the advance was to pay — left due.",
                    invoice.InvoiceNumber, index + 1, item.Total, plannedLines[index].Amount);
                continue;
            }

            try
            {
                var paid = await _invoiceService.PayLineFromAdvanceAsync(
                    invoice.Id,
                    item.Id,
                    new AdvancePaymentRequest { AdvanceId = advance.Id, Method = ToBillingMethod(advance.Method), ReferenceNumber = AdvanceReference(advance) },
                    actorId,
                    cancellationToken);

                if (!paid.IsSuccess)
                {
                    _logger.LogWarning(
                        "IPD: could not pay line {LineNumber} of final bill {InvoiceNumber} from the advance — {ErrorCode}: {Error}",
                        index + 1, invoice.InvoiceNumber, paid.ErrorCode, paid.Error);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "IPD: paying line {LineNumber} of final bill {InvoiceNumber} from the advance threw — the line stays due.", index + 1, invoice.InvoiceNumber);
            }
        }
    }

    internal static BillingPaymentMethod ToBillingMethod(AdvanceMethod method) => method switch
    {
        AdvanceMethod.Cash => BillingPaymentMethod.Cash,
        AdvanceMethod.Card => BillingPaymentMethod.Card,
        AdvanceMethod.Upi => BillingPaymentMethod.Upi,
        AdvanceMethod.BankTransfer => BillingPaymentMethod.BankTransfer,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown advance payment method."),
    };

    /// <summary>"IP advance 13/12/2026", plus the advance's own reference (a UPI or card number)
    /// when it has one — the date it was taken, in India (ADR-147).</summary>
    private static string AdvanceReference(AdmissionAdvance advance)
    {
        // Invariant culture: "/" in a format is the culture's own date separator ("-" on the server).
        var reference = $"IP advance {HospitalTimeZone.DateAt(advance.CreatedAt).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        if (advance.ReferenceNumber is { } own)
        {
            reference += $" · {own}";
        }

        return reference.Length > MaxReferenceLength ? reference[..MaxReferenceLength] : reference;
    }

    /// <summary>A split line's name: the charge's own, shortened if needed so the note fits the
    /// column.</summary>
    private static string WithNote(string serviceId, string note)
    {
        var suffix = $" ({note})";
        var room = MaxServiceIdLength - suffix.Length;
        var name = serviceId.Length > room ? $"{serviceId[..(room - 1)]}…" : serviceId;
        return name + suffix;
    }

    private static string Money(decimal amount) => amount.ToString("#,##0.##", CultureInfo.InvariantCulture);
}
