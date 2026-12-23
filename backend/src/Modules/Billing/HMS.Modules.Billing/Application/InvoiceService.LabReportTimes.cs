using HMS.Modules.Billing.Contracts;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>ADR-270: the Lab OP Report's Report Generation Time column — each bill's lab report
/// time, asked of the Laboratory module for one page of bills at a time.</summary>
internal partial class InvoiceService
{
    public async Task<IReadOnlyList<InvoiceLabReportTimeResponse>> GetLabReportTimesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0)
        {
            return [];
        }

        try
        {
            var savedAt = await _labOrderService.GetResultsSavedAtAsync(invoiceIds, cancellationToken);
            return savedAt
                .Select(entry => new InvoiceLabReportTimeResponse { InvoiceId = entry.Key, ReportGeneratedAt = entry.Value })
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Laboratory: could not read the lab report times of {Count} bills — the report shows none.", invoiceIds.Count);
            return [];
        }
    }
}
