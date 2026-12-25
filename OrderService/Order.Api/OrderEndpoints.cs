using Order.Application.Orders;
using Order.Infrastructure.Observability;
using Serilog;

namespace Order.Api;

/// <summary>HTTP adapter: turns requests into use case calls. No business logic here.</summary>
public static class OrderEndpoints
{
    public sealed record PlaceOrderRequest(string CustomerId, List<OrderLineDto> Lines);

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders");

        group.MapPost("/", async (PlaceOrderRequest request, PlaceOrderHandler handler, IDiagnosticContext diagnostics, CancellationToken ct) =>
            {
                var orderId = await handler.HandleAsync(new PlaceOrderCommand(request.CustomerId, request.Lines), ct);
                diagnostics.Set(LogScopes.OrderId, orderId); // adds OrderId to this request's log line
                return Results.Created($"/orders/{orderId}", new { orderId });
            })
            .WithName("PlaceOrder");

        group.MapGet("/{id:guid}", async (Guid id, GetOrderHandler handler, IDiagnosticContext diagnostics, CancellationToken ct) =>
            {
                diagnostics.Set(LogScopes.OrderId, id);
                var order = await handler.HandleAsync(id, ct);
                return order is null ? Results.NotFound() : Results.Ok(order);
            })
            .WithName("GetOrder");

        return app;
    }
}
