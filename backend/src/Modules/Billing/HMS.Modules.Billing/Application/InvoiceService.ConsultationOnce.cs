using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// ADR-229: a consultant's consultation is billed once per visit. A second bill carrying the
/// same doctor's consultation for the same visit — reception re-billing it to add a forgotten
/// File, or a billing screen opened before another desk billed the visit — is refused, on new
/// bills (CreateAsync) and on edits (UpdateAsync) alike. Before this the billing page only
/// warned (ADR-068) and the server took anything, so the patient paid twice and both bills showed
/// the visit's one OPD token.
/// </summary>
internal partial class InvoiceService
{
    /// <summary>
    /// Refuses <paramref name="items"/> when they bill one consultant's consultation twice, or a
    /// consultant whose consultation is already on a live bill (not cancelled or voided — paid or
    /// not, since an unpaid one is collected on that bill) for <paramref name="visitId"/>.
    /// <paramref name="exceptInvoiceId"/> is the bill being edited, which doesn't count against
    /// itself. <paramref name="consultantsToCheck"/> limits the visit check to those consultants —
    /// an edit checks only the ones it brings to the visit, so a bill doubled before this rule can
    /// still be corrected — and null checks every one. A bill with no visit (null, or the
    /// patient's own id) is only checked for doubles within itself.
    /// </summary>
    private async Task<Result> EnsureConsultationsNotBilledAsync(
        Guid patientId,
        Guid? visitId,
        IEnumerable<CreateInvoiceLineItemRequest> items,
        Guid? exceptInvoiceId,
        IReadOnlySet<Guid>? consultantsToCheck,
        CancellationToken cancellationToken)
    {
        var consultants = ConsultationConsultants(items);

        var twice = consultants.GroupBy(id => id).FirstOrDefault(group => group.Count() > 1);
        if (twice is not null)
        {
            var doctor = await DoctorNameAsync(twice.Key, "The same consultant", cancellationToken);
            return Result.Failure(
                BillingErrorCodes.ConsultationAlreadyBilled,
                $"{doctor}'s consultation is on this bill twice. Bill it once.");
        }

        if (visitId is not { } visit || visit == patientId)
        {
            return Result.Success();
        }

        var toCheck = consultants.Where(id => consultantsToCheck is null || consultantsToCheck.Contains(id)).ToHashSet();
        if (toCheck.Count == 0)
        {
            return Result.Success();
        }

        var invoices = await _repository.GetByPatientIdAsync(patientId, cancellationToken);
        foreach (var invoice in invoices.Where(i => i.Id != exceptInvoiceId && !i.IsVoided && i.VisitId == visit).OrderBy(i => i.CreatedAt))
        {
            var line = invoice.Items.FirstOrDefault(l => l.BillingType == BillingType.Consultation && BilledConsultant(l) is { } id && toCheck.Contains(id));
            if (line is null)
            {
                continue;
            }

            var doctor = await DoctorNameAsync(BilledConsultant(line)!.Value, "This consultant", cancellationToken);
            return Result.Failure(
                BillingErrorCodes.ConsultationAlreadyBilled,
                $"{doctor}'s consultation for this visit is already billed on {invoice.InvoiceNumber}, so it can't be billed again. "
                + $"Bill the other charges without it, or correct {invoice.InvoiceNumber} with Edit Bill or Cancel Bill.");
        }

        return Result.Success();
    }

    /// <summary>The consultant's name for the refusal message. Best-effort: a failed Masters
    /// lookup still refuses the bill, naming no one.</summary>
    private async Task<string> DoctorNameAsync(Guid consultantId, string fallback, CancellationToken cancellationToken)
    {
        try
        {
            return await ResolveConsultantNameAsync(consultantId.ToString(), cancellationToken) ?? fallback;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Masters: could not name consultant '{ConsultantId}' for a duplicate consultation refusal.", consultantId);
            return fallback;
        }
    }

    /// <summary>The consultants of <paramref name="items"/>' Consultation lines, once per line;
    /// a line without a readable consultant is left out.</summary>
    private static List<Guid> ConsultationConsultants(IEnumerable<CreateInvoiceLineItemRequest> items)
        => items
            .Where(i => i.BillingType == BillingType.Consultation)
            .Select(i => Guid.TryParse(i.ConsultantId, out var id) ? id : (Guid?)null)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToList();

    /// <summary>The consultant a saved line is billed under. A paid line's ConsultantId is
    /// cleared (InvoiceLineItem.MarkPaid), so BilledConsultantId comes first.</summary>
    private static Guid? BilledConsultant(InvoiceLineItem line)
        => Guid.TryParse(line.BilledConsultantId ?? line.ConsultantId, out var id) ? id : null;
}
