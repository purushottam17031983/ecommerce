using Inventory.Infrastructure.Outbox;

namespace Inventory.Api;

/// <summary>
/// Look at and repair the outbox (events stored but not yet sent).
/// Mapped only in Development: in production they must sit behind authentication.
/// </summary>
public static class OutboxEndpoints
{
    public static IEndpointRouteBuilder MapOutboxEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/outbox").WithTags("Outbox");

        // How many events wait to be sent, and which ones the dispatcher gave up on (with the last error).
        group.MapGet("/", async (OutboxMonitor monitor, CancellationToken ct) =>
                Results.Ok(await monitor.GetStatusAsync(ct)))
            .WithName("GetOutboxStatus");

        // After fixing the cause (for example a wrong topic name), let the dispatcher try the given-up events again.
        group.MapPost("/retry-failed", async (OutboxMonitor monitor, CancellationToken ct) =>
                Results.Ok(new { reset = await monitor.RetryFailedAsync(ct) }))
            .WithName("RetryFailedOutboxMessages");

        return app;
    }
}
