using Payment.Application.Payments;

namespace Payment.Api;

/// <summary>HTTP adapter: turns requests into use case calls. No business logic here.</summary>
public static class PaymentEndpoints
{
    public sealed record SimulateOrderPlacedRequest(Guid OrderId, string CustomerId, decimal Total);

    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        // Payments are created by the OrderPlaced consumer, not by HTTP, so the API is read-only.
        var group = app.MapGroup("/payments").WithTags("Payments");

        group.MapGet("/{id:guid}", async (Guid id, GetPaymentHandler handler, CancellationToken ct) =>
            {
                var payment = await handler.HandleAsync(id, ct);
                return payment is null ? Results.NotFound() : Results.Ok(payment);
            })
            .WithName("GetPayment");

        group.MapGet("/by-order/{orderId:guid}", async (Guid orderId, GetPaymentHandler handler, CancellationToken ct) =>
            {
                var payment = await handler.HandleByOrderAsync(orderId, ct);
                return payment is null ? Results.NotFound() : Results.Ok(payment);
            })
            .WithName("GetPaymentByOrder");

        return app;
    }

    /// <summary>
    /// Development only: runs the same use case the OrderPlaced consumer runs,
    /// so you can try the service without Azure Service Bus.
    /// </summary>
    public static IEndpointRouteBuilder MapDevelopmentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/dev/simulate-order-placed", async (SimulateOrderPlacedRequest request, ProcessPaymentHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new ProcessPaymentCommand(request.OrderId, request.CustomerId, request.Total), ct);
                return Results.Ok(new { paymentId = result.PaymentId, status = result.Status.ToString() });
            })
            .WithTags("Development")
            .WithName("SimulateOrderPlaced");

        return app;
    }
}
