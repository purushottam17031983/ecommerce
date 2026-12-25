using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Inventory.Infrastructure.Persistence;

namespace Inventory.Infrastructure.Observability;

public static class InfrastructureHealthChecks
{
    /// <summary>Tag for checks that decide whether the service is ready (GET /health/ready). /health/live runs none.</summary>
    public const string ReadyTag = "ready";

    /// <summary>Checks that need to know Infrastructure details (the DbContext, the outbox table).</summary>
    public static IServiceCollection AddInfrastructureHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            // Opens a connection and runs a tiny query against the SQLite database.
            .AddDbContextCheck<InventoryDbContext>("database", HealthStatus.Unhealthy, new[] { ReadyTag })
            .AddCheck<OutboxHealthCheck>("outbox", HealthStatus.Degraded, new[] { ReadyTag });
        return services;
    }
}
