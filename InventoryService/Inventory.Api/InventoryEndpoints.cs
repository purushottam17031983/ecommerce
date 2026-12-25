using Inventory.Application.Products;
using Inventory.Application.Reservations;

namespace Inventory.Api;

/// <summary>HTTP adapter: turns requests into use case calls. No business logic here.</summary>
public static class InventoryEndpoints
{
    public sealed record CreateProductRequest(string Id, string Name, int InitialQuantity);
    public sealed record RestockRequest(int Quantity);
    public sealed record SimulateOrderPlacedRequest(Guid OrderId, IReadOnlyList<ReservationLineDto> Lines);

    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/products").WithTags("Products");

        group.MapGet("/", async (GetProductsHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAllAsync(ct)))
            .WithName("ListProducts");

        group.MapGet("/{id}", async (string id, GetProductsHandler handler, CancellationToken ct) =>
            {
                var product = await handler.HandleAsync(id, ct);
                return product is null ? Results.NotFound() : Results.Ok(product);
            })
            .WithName("GetProduct");

        group.MapPost("/", async (CreateProductRequest request, CreateProductHandler handler, CancellationToken ct) =>
            {
                var product = await handler.HandleAsync(new CreateProductCommand(request.Id, request.Name, request.InitialQuantity), ct);
                return Results.CreatedAtRoute("GetProduct", new { id = product.Id }, product);
            })
            .WithName("CreateProduct");

        group.MapPost("/{id}/restock", async (string id, RestockRequest request, RestockProductHandler handler, CancellationToken ct) =>
            {
                var product = await handler.HandleAsync(new RestockProductCommand(id, request.Quantity), ct);
                return product is null ? Results.NotFound() : Results.Ok(product);
            })
            .WithName("RestockProduct");

        return app;
    }

    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        // Reservations are created by the OrderPlaced consumer, not by HTTP, so this part is read-only.
        app.MapGet("/reservations/by-order/{orderId:guid}", async (Guid orderId, GetReservationHandler handler, CancellationToken ct) =>
            {
                var reservation = await handler.HandleByOrderAsync(orderId, ct);
                return reservation is null ? Results.NotFound() : Results.Ok(reservation);
            })
            .WithTags("Reservations")
            .WithName("GetReservationByOrder");

        return app;
    }

    /// <summary>
    /// Development only: runs the same use case the OrderPlaced consumer runs,
    /// so you can try the service without Azure Service Bus.
    /// </summary>
    public static IEndpointRouteBuilder MapDevelopmentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/dev/simulate-order-placed", async (SimulateOrderPlacedRequest request, ReserveStockHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new ReserveStockCommand(request.OrderId, request.Lines ?? []), ct);
                return Results.Ok(new { reservationId = result.ReservationId, status = result.Status.ToString(), reason = result.FailureReason });
            })
            .WithTags("Development")
            .WithName("SimulateOrderPlaced");

        return app;
    }
}
