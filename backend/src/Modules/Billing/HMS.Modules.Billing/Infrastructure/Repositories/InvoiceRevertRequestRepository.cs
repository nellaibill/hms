using HMS.Modules.Billing.Application.Abstractions;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;

namespace HMS.Modules.Billing.Infrastructure.Repositories;

internal class InvoiceRevertRequestRepository : IInvoiceRevertRequestRepository
{
    private readonly BillingDbContext _dbContext;

    public InvoiceRevertRequestRepository(BillingDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(InvoiceRevertRequest request, CancellationToken cancellationToken)
        => await _dbContext.InvoiceRevertRequests.AddAsync(request, cancellationToken);

    public Task<InvoiceRevertRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
        => _dbContext.InvoiceRevertRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> HasPendingAsync(Guid invoiceId, CancellationToken cancellationToken)
        => _dbContext.InvoiceRevertRequests.AnyAsync(r => r.InvoiceId == invoiceId && r.Status == InvoiceRevertRequestStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<InvoiceRevertRequest>> GetByInvoiceIdAsync(Guid invoiceId, CancellationToken cancellationToken)
        => await _dbContext.InvoiceRevertRequests
            .Where(r => r.InvoiceId == invoiceId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<InvoiceRevertRequest> Items, int TotalCount)> GetPagedAsync(InvoiceRevertRequestListQuery query, CancellationToken cancellationToken)
    {
        var requests = _dbContext.InvoiceRevertRequests.AsNoTracking();

        if (query.Status is { } status)
        {
            requests = requests.Where(r => r.Status == status);
        }

        if (query.HistoryFrom is { } historyFrom)
        {
            var fromUtc = historyFrom.UtcDateTime;
            requests = requests.Where(r => r.Status == InvoiceRevertRequestStatus.Pending || r.CreatedAt >= fromUtc || r.DecidedAt >= fromUtc);
        }

        requests = query.Status == InvoiceRevertRequestStatus.Pending
            ? requests.OrderBy(r => r.CreatedAt)
            : requests.OrderByDescending(r => r.CreatedAt);

        var totalCount = await requests.CountAsync(cancellationToken);
        var items = await requests
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken)
        => _dbContext.InvoiceRevertRequests.CountAsync(r => r.Status == InvoiceRevertRequestStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<(InvoiceRevertRequest Request, Invoice? Invoice)>> GetApprovedBetweenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var requests = await _dbContext.InvoiceRevertRequests
            .AsNoTracking()
            .Where(r => r.Status == InvoiceRevertRequestStatus.Approved && r.DecidedAt >= fromUtc && r.DecidedAt < toUtc)
            .OrderBy(r => r.DecidedAt)
            .ToListAsync(cancellationToken);
        if (requests.Count == 0) return [];

        var invoiceIds = requests.Select(r => r.InvoiceId).Distinct().ToList();
        var invoices = await _dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Items)
            .Where(i => invoiceIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        return requests.Select(r => (r, invoices.GetValueOrDefault(r.InvoiceId))).ToList();
    }

    public async Task<IReadOnlyList<string>> GetRecentReasonsAsync(int take, CancellationToken cancellationToken)
        => await _dbContext.InvoiceRevertRequests
            .AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .Take(take)
            .Select(r => r.Reason)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _dbContext.SaveChangesAsync(cancellationToken);
}
