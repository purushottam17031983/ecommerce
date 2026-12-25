using Inventory.Infrastructure.Messaging;

namespace Inventory.Api;

/// <summary>
/// Operations endpoints for this service's dead-letter queue.
/// Mapped only in Development: in production they must sit behind authentication (they move messages).
/// </summary>
public static class DeadLetterEndpoints
{
    public static IEndpointRouteBuilder MapDeadLetterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/dead-letters").WithTags("Dead letters");

        group.MapGet("/", async (int? max, IServiceProvider services, CancellationToken ct) =>
            {
                var deadLetters = services.GetService<DeadLetterQueueService>();
                if (deadLetters is null)
                    return NotConfigured();

                return Results.Ok(await deadLetters.PeekAsync(Math.Clamp(max ?? 20, 1, 100), ct));
            })
            .WithName("PeekDeadLetters");

        group.MapPost("/replay", async (int? max, IServiceProvider services, CancellationToken ct) =>
            {
                var deadLetters = services.GetService<DeadLetterQueueService>();
                if (deadLetters is null)
                    return NotConfigured();

                var replayed = await deadLetters.ReplayAsync(Math.Clamp(max ?? 10, 1, 500), ct);
                return Results.Ok(new { replayed });
            })
            .WithName("ReplayDeadLetters");

        return app;
    }

    // Without a Service Bus connection string there is no queue, so there is nothing to show.
    private static IResult NotConfigured() => Results.Problem(
        "ServiceBus:ConnectionString is empty, so this service has no dead-letter queue.",
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
