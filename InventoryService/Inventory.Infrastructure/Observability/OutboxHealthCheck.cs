using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Inventory.Infrastructure.Outbox;
using Inventory.Infrastructure.Persistence;

namespace Inventory.Infrastructure.Observability;

/// <summary>
/// Reports the outbox as part of GET /health/ready:
/// - Healthy: nothing is stuck.
/// - Degraded: some messages ran out of attempts (see GET /admin/outbox), or many are waiting (Service Bus slow or down).
/// It never reports Unhealthy: the service can still take requests; the events are safe in the outbox table.
/// </summary>
public sealed class OutboxHealthCheck : IHealthCheck
{
    public const int PendingWarningThreshold = 100;

    private readonly InventoryDbContext _db;
    private readonly int _maxAttempts;

    public OutboxHealthCheck(InventoryDbContext db, IOptions<OutboxOptions> options)
    {
        _db = db;
        _maxAttempts = options.Value.MaxAttempts;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var unsent = _db.Set<OutboxMessage>().AsNoTracking().Where(m => m.ProcessedOnUtc == null);
        var failed = await unsent.CountAsync(m => m.Attempts >= _maxAttempts, cancellationToken);
        var pending = await unsent.CountAsync(m => m.Attempts < _maxAttempts, cancellationToken);

        var data = new Dictionary<string, object> { ["pending"] = pending, ["failed"] = failed };

        if (failed > 0)
            return HealthCheckResult.Degraded($"{failed} outbox message(s) gave up; see GET /admin/outbox", data: data);
        if (pending > PendingWarningThreshold)
            return HealthCheckResult.Degraded($"{pending} outbox messages are waiting to be sent", data: data);
        return HealthCheckResult.Healthy($"{pending} pending", data);
    }
}
