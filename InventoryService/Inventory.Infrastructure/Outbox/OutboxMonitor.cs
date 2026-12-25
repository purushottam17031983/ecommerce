using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Inventory.Infrastructure.Persistence;

namespace Inventory.Infrastructure.Outbox;

public sealed record OutboxStatus(int Pending, int Failed, IReadOnlyList<OutboxMessageView> FailedMessages);

public sealed record OutboxMessageView(Guid Id, string EventType, DateTime OccurredOnUtc, int Attempts, string? LastError, string Content);

/// <summary>Read and repair the outbox. Used by the /admin/outbox endpoints.</summary>
public sealed class OutboxMonitor
{
    private readonly InventoryDbContext _db;
    private readonly int _maxAttempts;

    public OutboxMonitor(InventoryDbContext db, IOptions<OutboxOptions> options)
    {
        _db = db;
        _maxAttempts = options.Value.MaxAttempts;
    }

    public async Task<OutboxStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var unsent = _db.Set<OutboxMessage>().AsNoTracking().Where(m => m.ProcessedOnUtc == null);

        var pending = await unsent.CountAsync(m => m.Attempts < _maxAttempts, cancellationToken);
        var failed = await unsent.Where(m => m.Attempts >= _maxAttempts)
            .OrderBy(m => m.OccurredOnUtc)
            .Take(50)
            .Select(m => new OutboxMessageView(m.Id, m.EventType, m.OccurredOnUtc, m.Attempts, m.LastError, m.Content))
            .ToListAsync(cancellationToken);

        return new OutboxStatus(pending, failed.Count, failed);
    }

    /// <summary>Lets the dispatcher try the given-up messages again (after you fixed the cause).</summary>
    public async Task<int> RetryFailedAsync(CancellationToken cancellationToken)
    {
        var failed = await _db.Set<OutboxMessage>()
            .Where(m => m.ProcessedOnUtc == null && m.Attempts >= _maxAttempts)
            .ToListAsync(cancellationToken);

        foreach (var message in failed)
            message.ResetAttempts();

        await _db.SaveChangesAsync(cancellationToken);
        return failed.Count;
    }
}
